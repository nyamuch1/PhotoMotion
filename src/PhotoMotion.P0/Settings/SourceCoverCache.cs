using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Media.Imaging;

namespace PhotoMotion.P0;

internal sealed class SourceCoverCache(SourceCatalog catalog)
{
    private const int CacheLimit = 40;
    private readonly Dictionary<int, (BitmapSource Image, long Used)> covers = [];
    private readonly SemaphoreSlim slots = new(1);
    private long use;

    public event Action<int>? CoverChanged;

    public void Invalidate(int id)
    {
        covers.Remove(id);
        CoverChanged?.Invoke(id);
    }

    public async Task<BitmapSource?> LoadAsync(SourceRow source, CancellationToken token)
    {
        if (TryGet(source.Id, out BitmapSource? cached))
            return cached;
        await slots.WaitAsync(token);
        try
        {
            if (TryGet(source.Id, out BitmapSource? ready))
                return ready;

            IReadOnlyList<string>? snapshot = catalog.GetPhotoPaths(source.Id);
            BitmapSource? image = await Task.Run(async () =>
            {
                IReadOnlyList<string> paths = snapshot ?? SourceScanner.Scan(source.Path, token).Paths;
                return await CreateCollageAsync(paths, token).ConfigureAwait(false);
            }, token);

            token.ThrowIfCancellationRequested();
            if (image is not null)
            {
                if (covers.Count >= CacheLimit)
                    covers.Remove(covers.MinBy(entry => entry.Value.Used).Key);
                covers[source.Id] = (image, ++use);
            }
            return image;
        }
        finally
        {
            slots.Release();
        }
    }

    private static async Task<BitmapSource?> CreateCollageAsync(IReadOnlyList<string> paths, CancellationToken token)
    {
        const int cellWidth = 192;
        const int cellHeight = 108;
        using var collage = new Bitmap(cellWidth * 2, cellHeight * 2, PixelFormat.Format32bppPArgb);
        var selection = new HashSet<int>();
        int painted = 0;
        while (painted < 4 && selection.Count < Math.Min(paths.Count, 24))
        {
            token.ThrowIfCancellationRequested();
            int index = Random.Shared.Next(paths.Count);
            if (!selection.Add(index))
                continue;
            using Bitmap? thumbnail = await PhotoLoader.LoadThumbnail(paths[index], new Size(256, 144), token).ConfigureAwait(false);
            if (thumbnail is null)
                continue;

            var cell = new Rectangle(painted % 2 * cellWidth, painted / 2 * cellHeight, cellWidth - 1, cellHeight - 1);
            RectangleF crop = PhotoSizing.GetCoverCrop(thumbnail.Size, cell.Size);
            using Graphics canvas = Graphics.FromImage(collage);
            canvas.InterpolationMode = InterpolationMode.HighQualityBilinear;
            canvas.DrawImage(thumbnail, cell, crop.X, crop.Y, crop.Width, crop.Height, GraphicsUnit.Pixel);
            painted++;
        }

        return painted == 0 ? null : GalleryThumbnail.Freeze(collage);
    }

    private bool TryGet(int id, out BitmapSource? image)
    {
        bool found = covers.TryGetValue(id, out var cover);
        image = cover.Image;
        if (found)
            covers[id] = (cover.Image, ++use);
        return found;
    }
}
