using System.Drawing;

namespace PhotoMotion.P0;

internal enum WallpaperLayout { Auto = 0, Center = 1, Fit = 2, Fill = 3, Stretch = 4 }

internal readonly record struct DisplayTarget(Size Size, WallpaperLayout Layout)
{
    public WallpaperLayout ResolveLayout(Size source)
    {
        if (Layout != WallpaperLayout.Auto)
            return Layout;
        return PhotoSizing.HasOppositeOrientation(source, Size) ? WallpaperLayout.Fit : WallpaperLayout.Fill;
    }
}

internal readonly record struct DisplayAppearance(bool MotionEnabled, WallpaperLayout StaticLayout)
{
    public static DisplayAppearance Default => new(true, WallpaperLayout.Auto);
    public DisplayTarget GetTarget(Size size) => new(size, MotionEnabled ? WallpaperLayout.Auto : StaticLayout);
}

internal static class PhotoSizing
{
    private const int MaxEdge = 8192;
    private const double MaxImagePixels = 16_000_000;
    private const double MaxSlidePixels = 32_000_000;

    public static bool HasOppositeOrientation(Size source, Size target) =>
        (source.Width > source.Height && target.Width < target.Height) ||
        (source.Width < source.Height && target.Width > target.Height);

    public static Rectangle FitCentered(Size source, Size target, double maximumScale = double.PositiveInfinity)
    {
        double scale = Math.Min(maximumScale, Math.Min((double)target.Width / source.Width, (double)target.Height / source.Height));
        int width = Math.Clamp((int)Math.Round(source.Width * scale), 1, target.Width);
        int height = Math.Clamp((int)Math.Round(source.Height * scale), 1, target.Height);
        return new Rectangle((target.Width - width) / 2, (target.Height - height) / 2, width, height);
    }

    public static RectangleF GetCoverCrop(Size source, Size target)
    {
        double scale = Math.Max((double)target.Width / source.Width, (double)target.Height / source.Height);
        float width = (float)Math.Min(source.Width, target.Width / scale);
        float height = (float)Math.Min(source.Height, target.Height / scale);
        return new RectangleF((source.Width - width) / 2, (source.Height - height) / 2, width, height);
    }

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
