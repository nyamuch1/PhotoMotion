using System.Drawing.Imaging;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PhotoMotion.P0;

internal static class GalleryThumbnail
{
    public static async Task<BitmapSource?> LoadAsync(string path, System.Drawing.Size limit, CancellationToken token)
    {
        using Bitmap? thumbnail = await PhotoLoader.LoadThumbnail(path, limit, token).ConfigureAwait(false);
        return thumbnail is null ? null : Freeze(thumbnail);
    }

    public static BitmapSource Freeze(Bitmap thumbnail)
    {
        var bounds = new Rectangle(0, 0, thumbnail.Width, thumbnail.Height);
        BitmapData data = thumbnail.LockBits(bounds, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try
        {
            BitmapSource image = BitmapSource.Create(bounds.Width, bounds.Height, 96, 96, PixelFormats.Pbgra32,
                null, data.Scan0, data.Stride * bounds.Height, data.Stride);
            image.Freeze();
            return image;
        }
        finally
        {
            thumbnail.UnlockBits(data);
        }
    }
}
