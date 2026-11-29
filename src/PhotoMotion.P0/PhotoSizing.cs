using System.Drawing;

namespace PhotoMotion.P0;

internal static class PhotoSizing
{
    private const int MaxEdge = 8192;
    private const double MaxImagePixels = 16_000_000;
    private const double MaxSlidePixels = 32_000_000;

    public static Size GetOutputSize(Size source, Size target, int displaySizes)
    {
        double cover = Math.Max((double)target.Width / source.Width, (double)target.Height / source.Height);
        double scale = Math.Min(1, cover * Motion.MaximumZoom);
        double pixelBudget = Math.Min(MaxImagePixels, MaxSlidePixels / displaySizes);
        scale = Math.Min(scale, (double)MaxEdge / Math.Max(source.Width, source.Height));
        scale = Math.Min(scale, Math.Sqrt(pixelBudget / ((double)source.Width * source.Height)));
        return new Size(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
    }
}
