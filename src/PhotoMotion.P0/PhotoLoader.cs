using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PhotoMotion.P0;

internal sealed record PhotoFrame(Bitmap Bitmap, bool IsComposed);

internal sealed record Photo(int Index, string Path, Size SourceSize, Dictionary<DisplayTarget, PhotoFrame> Bitmaps, Motion Motion) : IDisposable
{
    public PhotoFrame ForDisplay(DisplayTarget target) => Bitmaps.TryGetValue(target, out PhotoFrame? frame)
        ? frame
        : Bitmaps.Values.First();

    public void RetainDisplayTargets(DisplayTarget[] targets)
    {
        // Keep a fallback for the current frame until the next fitted photo is decoded.
        DisplayTarget? fallback = targets.Any(Bitmaps.ContainsKey) ? null : Bitmaps.Keys.First();
        foreach (DisplayTarget obsolete in Bitmaps.Keys.Where(target => target != fallback && !targets.Contains(target)).ToArray())
        {
            Bitmaps.Remove(obsolete, out PhotoFrame? frame);
            frame?.Bitmap.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (PhotoFrame frame in Bitmaps.Values)
            frame.Bitmap.Dispose();
    }
}

internal static class PhotoLoader
{
    private const long MaxFileBytes = 64L * 1024 * 1024;
    private const long MaxSourcePixels = 64_000_000;
    private static readonly SemaphoreSlim DecodeSlots = new(1);

    public static async Task<Photo?> LoadNext(string[] paths, (int Index, string Path, PanAxis Axis)? previous, DisplayTarget[] targets,
        CancellationToken cancellation, int step = 1)
    {
        await DecodeSlots.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            return FindNext(paths, previous, targets, cancellation, step);
        }
        finally
        {
            DecodeSlots.Release();
        }
    }

    private static Photo? FindNext(string[] paths, (int Index, string Path, PanAxis Axis)? previous, DisplayTarget[] targets,
        CancellationToken cancellation, int step)
    {
        int index = -1;
        if (previous is { } last)
        {
            index = last.Index < paths.Length && SourceScanner.PathComparer.Equals(paths[last.Index], last.Path)
                ? last.Index
                : Array.FindIndex(paths, path => SourceScanner.PathComparer.Equals(path, last.Path));
        }
        int attempts = paths.Length - (index >= 0 ? 1 : 0);
        if (index < 0 && step < 0)
            index = 0;
        for (int i = 0; i < attempts; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            index = step > 0 ? (index + 1) % paths.Length : (index == 0 ? paths.Length - 1 : index - 1);
            try
            {
                return Load(paths[index], index, previous?.Axis, targets, cancellation);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                ArgumentException or ExternalException or OutOfMemoryException or NotSupportedException or
                InvalidOperationException)
            {
                // GDI+ can report malformed input as OutOfMemoryException.
                // Continue with the next candidate.
            }
        }
        return null;
    }

    private static Photo Load(string path, int index, PanAxis? previousAxis, DisplayTarget[] targets, CancellationToken cancellation)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxFileBytes)
            throw new NotSupportedException("Image file exceeds the prototype size limit.");

        using (var header = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false))
        {
            if (!IsSupportedFormat(header.RawFormat) || (long)header.Width * header.Height > MaxSourcePixels)
                throw new NotSupportedException("Image format or dimensions outside prototype limits.");
        }

        cancellation.ThrowIfCancellationRequested();
        stream.Position = 0;
        using var source = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
        cancellation.ThrowIfCancellationRequested();
        ApplyOrientation(source);
        Size sourceSize = source.Size;
        var bitmaps = new Dictionary<DisplayTarget, PhotoFrame>();
        try
        {
            using var attributes = new ImageAttributes();
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            foreach (DisplayTarget target in targets)
            {
                cancellation.ThrowIfCancellationRequested();
                WallpaperLayout layout = target.ResolveLayout(sourceSize);
                bool composed = layout != WallpaperLayout.Fill;
                Size output = PhotoSizing.GetOutputSize(composed ? target.Size : sourceSize, target.Size, targets.Length);
                var bitmap = new Bitmap(output.Width, output.Height, PixelFormat.Format32bppPArgb);
                bitmaps.Add(target, new PhotoFrame(bitmap, composed));
                using Graphics graphics = Graphics.FromImage(bitmap);
                graphics.Clear(Color.DarkSlateGray);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                double nativeScale = Math.Min((double)output.Width / target.Size.Width, (double)output.Height / target.Size.Height);
                Rectangle foreground = layout switch
                {
                    WallpaperLayout.Center => PhotoSizing.FitCentered(sourceSize, output, nativeScale),
                    WallpaperLayout.Fit => PhotoSizing.FitCentered(sourceSize, output),
                    _ => new Rectangle(Point.Empty, output)
                };
                if (foreground.Size != output)
                    DrawBlurredBackground(source, output, graphics, attributes, cancellation);
                graphics.DrawImage(source, foreground,
                    0, 0, sourceSize.Width, sourceSize.Height, GraphicsUnit.Pixel, attributes);
            }
            cancellation.ThrowIfCancellationRequested();
            return new Photo(index, path, sourceSize, bitmaps, Motion.Create(previousAxis, Random.Shared));
        }
        catch
        {
            foreach (PhotoFrame frame in bitmaps.Values)
                frame.Bitmap.Dispose();
            throw;
        }
    }

    private static void DrawBlurredBackground(Image source, Size output, Graphics graphics,
        ImageAttributes attributes, CancellationToken cancellation)
    {
        const int blurEdge = 48;
        Size sample = PhotoSizing.FitCentered(output, new Size(blurEdge, blurEdge)).Size;
        using var thumbnail = new Bitmap(sample.Width, sample.Height, PixelFormat.Format32bppPArgb);
        RectangleF cover = PhotoSizing.GetCoverCrop(source.Size, output);
        using (Graphics thumbnailGraphics = Graphics.FromImage(thumbnail))
        {
            thumbnailGraphics.Clear(Color.DarkSlateGray);
            thumbnailGraphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            thumbnailGraphics.DrawImage(source, new Rectangle(Point.Empty, sample),
                cover.X, cover.Y, cover.Width, cover.Height, GraphicsUnit.Pixel, attributes);
        }

        var pixels = new Color[sample.Width, sample.Height];
        for (int y = 0; y < sample.Height; y++)
        for (int x = 0; x < sample.Width; x++)
            pixels[x, y] = thumbnail.GetPixel(x, y);

        ReadOnlySpan<int> weights = [1, 4, 6, 4, 1];
        for (int y = 0; y < sample.Height; y++)
        {
            cancellation.ThrowIfCancellationRequested();
            for (int x = 0; x < sample.Width; x++)
            {
                int red = 0, green = 0, blue = 0;
                for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    Color pixel = pixels[Math.Clamp(x + dx, 0, sample.Width - 1), Math.Clamp(y + dy, 0, sample.Height - 1)];
                    int weight = weights[dx + 2] * weights[dy + 2];
                    red += pixel.R * weight;
                    green += pixel.G * weight;
                    blue += pixel.B * weight;
                }
                thumbnail.SetPixel(x, y, Color.FromArgb(red / 256, green / 256, blue / 256));
            }
        }
        graphics.DrawImage(thumbnail, new Rectangle(Point.Empty, output),
            0, 0, sample.Width, sample.Height, GraphicsUnit.Pixel, attributes);
    }

    private static bool IsSupportedFormat(ImageFormat format) =>
        format.Equals(ImageFormat.Jpeg) || format.Equals(ImageFormat.Png) || format.Equals(ImageFormat.Bmp);

    private static void ApplyOrientation(Image image)
    {
        const int orientationId = 0x0112;
        if (!image.PropertyIdList.Contains(orientationId))
            return;

        byte[]? value = image.GetPropertyItem(orientationId)?.Value;
        if (value is not { Length: >= 2 })
            return;

        // GDI+ normally supplies little-endian SHORTs. Accept either byte order.
        int orientation = value[1] == 0 ? value[0] : value[0] == 0 ? value[1] : 1;
        RotateFlipType transform = orientation switch
        {
            2 => RotateFlipType.RotateNoneFlipX,
            3 => RotateFlipType.Rotate180FlipNone,
            4 => RotateFlipType.Rotate180FlipX,
            5 => RotateFlipType.Rotate90FlipX,
            6 => RotateFlipType.Rotate90FlipNone,
            7 => RotateFlipType.Rotate270FlipX,
            8 => RotateFlipType.Rotate270FlipNone,
            _ => RotateFlipType.RotateNoneFlipNone
        };
        if (transform != RotateFlipType.RotateNoneFlipNone)
            image.RotateFlip(transform);
    }
}
