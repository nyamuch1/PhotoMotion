using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace PhotoMotion.P0;

internal sealed record PhotoFrame(Bitmap Bitmap, bool IsComposed);

internal sealed record Photo(string Path, Size SourceSize, Dictionary<DisplayTarget, PhotoFrame> Bitmaps, Motion Motion) : IDisposable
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

    public static async Task<Photo?> LoadOne(string path, PanAxis? previousAxis, DisplayTarget[] targets, CancellationToken cancellation)
    {
        await DecodeSlots.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            cancellation.ThrowIfCancellationRequested();
            return TryLoad(path, previousAxis, targets, cancellation);
        }
        finally
        {
            DecodeSlots.Release();
        }
    }

    public static async Task<Bitmap?> LoadThumbnail(string path, Size limit, CancellationToken cancellation)
    {
        await DecodeSlots.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            cancellation.ThrowIfCancellationRequested();
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaxFileBytes)
                return null;

            using Image source = ReadSource(stream, cancellation);
            cancellation.ThrowIfCancellationRequested();
            Size size = PhotoSizing.FitCentered(source.Size, limit, maximumScale: 1).Size;
            var thumbnail = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            try
            {
                using Graphics graphics = Graphics.FromImage(thumbnail);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, new Rectangle(Point.Empty, size));
                return thumbnail;
            }
            catch
            {
                thumbnail.Dispose();
                throw;
            }
        }
        catch (Exception ex) when (IsImageReadError(ex))
        {
            return null;
        }
        finally
        {
            DecodeSlots.Release();
        }
    }

    // GDI+ can report malformed input as OutOfMemoryException.
    private static bool IsImageReadError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or
            ExternalException or OutOfMemoryException or NotSupportedException or InvalidOperationException;

    private static Photo? TryLoad(string path, PanAxis? previousAxis, DisplayTarget[] targets, CancellationToken cancellation)
    {
        try
        {
            return Load(path, previousAxis, targets, cancellation);
        }
        catch (Exception ex) when (IsImageReadError(ex))
        {
            return null;
        }
    }

    private static Photo Load(string path, PanAxis? previousAxis, DisplayTarget[] targets, CancellationToken cancellation)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxFileBytes)
            throw new NotSupportedException("Image file exceeds the prototype size limit.");

        using Image source = ReadSource(stream, cancellation);
        cancellation.ThrowIfCancellationRequested();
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
            return new Photo(path, sourceSize, bitmaps, Motion.Create(previousAxis, Random.Shared));
        }
        catch
        {
            foreach (PhotoFrame frame in bitmaps.Values)
                frame.Bitmap.Dispose();
            throw;
        }
    }

    private static Image ReadSource(Stream stream, CancellationToken cancellation)
    {
        Span<byte> signature = stackalloc byte[12];
        int count = stream.ReadAtLeast(signature, signature.Length, throwOnEndOfStream: false);
        stream.Position = 0;
        cancellation.ThrowIfCancellationRequested();
        if (count == signature.Length && signature[..4].SequenceEqual("RIFF"u8) && signature[8..].SequenceEqual("WEBP"u8))
            return ReadWebp(stream, cancellation);

        using (var header = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false))
        {
            if (!IsSupportedFormat(header.RawFormat) || (long)header.Width * header.Height > MaxSourcePixels)
                throw new NotSupportedException("Image format or dimensions outside supported limits.");
        }

        cancellation.ThrowIfCancellationRequested();
        stream.Position = 0;
        var source = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
        try
        {
            ApplyOrientation(source);
            return source;
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    private static Bitmap ReadWebp(Stream stream, CancellationToken cancellation)
    {
        using SKCodec? codec = SKCodec.Create(stream);
        if (codec is null || codec.EncodedFormat != SKEncodedImageFormat.Webp)
            throw new InvalidDataException("Invalid WebP image.");
        int width = codec.Info.Width;
        int height = codec.Info.Height;
        if (width <= 0 || height <= 0 || (long)width * height > MaxSourcePixels)
            throw new NotSupportedException("WebP dimensions outside supported limits.");

        cancellation.ThrowIfCancellationRequested();
        using SKColorSpace colorSpace = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul, colorSpace);
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        try
        {
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                if (codec.GetPixels(info, data.Scan0, data.Stride, SKCodecOptions.Default) != SKCodecResult.Success)
                    throw new InvalidDataException("Could not decode WebP pixels.");
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            cancellation.ThrowIfCancellationRequested();
            ApplyOrientation(bitmap, (int)codec.EncodedOrigin);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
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
        ApplyOrientation(image, orientation);
    }

    private static void ApplyOrientation(Image image, int orientation)
    {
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
