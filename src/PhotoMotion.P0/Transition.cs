using System.Drawing;

namespace PhotoMotion.P0;

internal enum TransitionKind { CrossFade, Wipe, Push, Slide, CenterReveal, Iris, ZoomFade }

internal readonly record struct TransitionFrame(
    Rectangle Outgoing, Rectangle Incoming, Rectangle IncomingClip, float IncomingOpacity, bool EllipticalClip = false);

internal static class Transition
{
    private static readonly TransitionKind[] Kinds = Enum.GetValues<TransitionKind>();

    public static TransitionKind Choose(TransitionKind? previous, Random random)
    {
        int excluded = previous is TransitionKind kind ? Array.IndexOf(Kinds, kind) : -1;
        int index = random.Next(excluded < 0 ? Kinds.Length : Kinds.Length - 1);
        return Kinds[excluded >= 0 && index >= excluded ? index + 1 : index];
    }

    public static TransitionFrame GetFrame(TransitionKind kind, Rectangle viewport, double progress)
    {
        float amount = Motion.Ease(progress);
        switch (kind)
        {
            case TransitionKind.Wipe:
                int width = (int)Math.Round(viewport.Width * amount);
                return new(viewport, viewport, new Rectangle(viewport.Location, new Size(width, viewport.Height)), 1);

            case TransitionKind.Push:
                int distance = (int)Math.Round(viewport.Height * amount);
                Rectangle outgoing = viewport;
                Rectangle incoming = viewport;
                outgoing.Offset(0, -distance);
                // Both images meet on the same integer pixel boundary.
                incoming.Offset(0, viewport.Height - distance);
                return new(outgoing, incoming, viewport, 1);

            case TransitionKind.Slide:
                Rectangle sliding = viewport;
                sliding.Offset(viewport.Width - (int)Math.Round(viewport.Width * amount), 0);
                return new(viewport, sliding, viewport, 1);

            case TransitionKind.CenterReveal:
                int openWidth = (int)Math.Round(viewport.Width * amount);
                var opening = new Rectangle(viewport.X + (viewport.Width - openWidth) / 2,
                    viewport.Y, openWidth, viewport.Height);
                return new(viewport, viewport, opening, 1);

            case TransitionKind.Iris:
                if (amount == 1)
                    return new(viewport, viewport, viewport, 1);
                // An ellipse with both diameters scaled by sqrt(2) reaches all four corners.
                Size iris = Scale(viewport.Size, Math.Sqrt(2) * amount);
                return new(viewport, viewport, Centered(viewport, iris), 1, EllipticalClip: true);

            case TransitionKind.ZoomFade:
                Size zoom = Scale(viewport.Size, 1 + 0.06 * (1 - amount));
                return new(viewport, Centered(viewport, zoom), viewport, amount);

            default:
                return new(viewport, viewport, viewport, amount);
        }
    }

    private static Size Scale(Size size, double factor) =>
        new((int)Math.Ceiling(size.Width * factor), (int)Math.Ceiling(size.Height * factor));

    private static Rectangle Centered(Rectangle viewport, Size size) =>
        new(viewport.X + (viewport.Width - size.Width) / 2,
            viewport.Y + (viewport.Height - size.Height) / 2, size.Width, size.Height);
}
