using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PhotoMotion.P0;

internal sealed record Photo(int Index, string Path, Dictionary<Size, Bitmap> Bitmaps, Motion Motion) : IDisposable
{
    public Bitmap ForDisplay(Size size) => Bitmaps.TryGetValue(size, out Bitmap? bitmap)
        ? bitmap
        : Bitmaps.Values.First();

    public void RetainDisplaySizes(Size[] sizes)
    {
        // Keep a fallback for the current frame until the next fitted photo is decoded.
        Size fallback = sizes.Any(Bitmaps.ContainsKey) ? Size.Empty : Bitmaps.Keys.First();
        foreach (Size obsolete in Bitmaps.Keys.Where(size => size != fallback && !sizes.Contains(size)).ToArray())
        {
            Bitmaps.Remove(obsolete, out Bitmap? bitmap);
            bitmap?.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (Bitmap bitmap in Bitmaps.Values)
            bitmap.Dispose();
    }
}

internal static class PhotoLoader
{
    private const long MaxFileBytes = 64L * 1024 * 1024;
    private const long MaxSourcePixels = 64_000_000;
    private static readonly SemaphoreSlim DecodeSlots = new(1);

    public static async Task<Photo?> LoadNext(string[] paths, (int Index, string Path, PanAxis Axis)? previous, Size[] targets,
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

    private static Photo? FindNext(string[] paths, (int Index, string Path, PanAxis Axis)? previous, Size[] targets,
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

    private static Photo Load(string path, int index, PanAxis? previousAxis, Size[] targets, CancellationToken cancellation)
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
        var bitmaps = new Dictionary<Size, Bitmap>();
        try
        {
            using var attributes = new ImageAttributes();
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            foreach (Size target in targets)
            {
                cancellation.ThrowIfCancellationRequested();
                Size output = PhotoSizing.GetOutputSize(source.Size, target, targets.Length);
                var bitmap = new Bitmap(output.Width, output.Height, PixelFormat.Format32bppPArgb);
                bitmaps.Add(target, bitmap);
                using Graphics graphics = Graphics.FromImage(bitmap);
                graphics.Clear(Color.DarkSlateGray);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, new Rectangle(Point.Empty, output),
                    0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
            }
            cancellation.ThrowIfCancellationRequested();
            return new Photo(index, path, bitmaps, Motion.Create(previousAxis, Random.Shared));
        }
        catch
        {
            foreach (Bitmap bitmap in bitmaps.Values)
                bitmap.Dispose();
            throw;
        }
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
