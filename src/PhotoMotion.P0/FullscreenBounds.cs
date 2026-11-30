using System.Drawing;

namespace PhotoMotion.P0;

internal static class FullscreenBounds
{
    public static bool Covers(Rectangle window, Rectangle display)
    {
        // DWM and the monitor can round opposite edges differently at fractional scaling.
        const int tolerance = 2;
        return window.Width > 0 && window.Height > 0 &&
            window.Left <= display.Left + tolerance && window.Top <= display.Top + tolerance &&
            window.Right >= display.Right - tolerance && window.Bottom >= display.Bottom - tolerance;
    }
}
