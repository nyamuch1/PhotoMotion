using System.Drawing;

namespace PhotoMotion.P0;

internal static class DisplayArrangement
{
    public static Rectangle[] Fit(Rectangle[] displays, Rectangle area)
    {
        if (displays.Length == 0 || area.Width <= 0 || area.Height <= 0)
            return [];

        Rectangle desktop = displays.Aggregate(Rectangle.Union);
        double scale = Math.Min(area.Width / (double)desktop.Width, area.Height / (double)desktop.Height);
        double originX = area.Left + (area.Width - desktop.Width * scale) / 2;
        double originY = area.Top + (area.Height - desktop.Height * scale) / 2;
        return displays.Select(display =>
        {
            int left = Math.Min(area.Right - 1, (int)Math.Round(originX + (display.Left - desktop.Left) * scale));
            int top = Math.Min(area.Bottom - 1, (int)Math.Round(originY + (display.Top - desktop.Top) * scale));
            int right = (int)Math.Round(originX + (display.Right - desktop.Left) * scale);
            int bottom = (int)Math.Round(originY + (display.Bottom - desktop.Top) * scale);
            return new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
        }).ToArray();
    }
}
