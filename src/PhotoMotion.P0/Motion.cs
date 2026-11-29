using System.Drawing;

namespace PhotoMotion.P0;

internal enum PanAxis { Horizontal, Vertical, DownRight, UpRight }

internal readonly record struct Motion(MotionPose Start, MotionPose End, PanAxis Axis)
{
    public const float MinimumZoom = 1.04f;
    public const float MaximumZoom = 1.10f;
    private const float PanLimit = 0.03f;

    private static readonly PanAxis[] Axes = Enum.GetValues<PanAxis>();

    public static Motion Create(PanAxis? previousAxis, Random random)
    {
        int previous = previousAxis is PanAxis axis ? Array.IndexOf(Axes, axis) : -1;
        int index = random.Next(previous < 0 ? Axes.Length : Axes.Length - 1);
        if (previous >= 0 && index >= previous)
            index++;

        PanAxis chosen = Axes[index];
        (float x, float y) = chosen switch
        {
            PanAxis.Horizontal => (1, 0),
            PanAxis.Vertical => (0, 1),
            PanAxis.DownRight => (1, 1),
            _ => (1, -1)
        };

        int direction = random.Next(2) == 0 ? 1 : -1;
        bool zoomIn = random.Next(2) == 0;
        return new Motion(
            new MotionPose(zoomIn ? MinimumZoom : MaximumZoom, -x * direction, -y * direction),
            new MotionPose(zoomIn ? MaximumZoom : MinimumZoom, x * direction, y * direction),
            chosen);
    }

    public RectangleF GetSourceCrop(Size image, Size viewport, double progress)
    {
        float amount = Ease(progress);
        float zoom = Interpolate(Start.Zoom, End.Zoom, amount);
        float scale = Math.Max((float)viewport.Width / image.Width, (float)viewport.Height / image.Height) * zoom;
        float width = Math.Min(image.Width, viewport.Width / scale);
        float height = Math.Min(image.Height, viewport.Height / scale);
        float roomX = (image.Width - width) / 2;
        float roomY = (image.Height - height) / 2;
        float x = roomX + Interpolate(Start.PanX, End.PanX, amount) * Math.Min(roomX, width * PanLimit);
        float y = roomY + Interpolate(Start.PanY, End.PanY, amount) * Math.Min(roomY, height * PanLimit);
        return new RectangleF(x, y, width, height);
    }

    public static float Ease(double progress)
    {
        float t = (float)Math.Clamp(progress, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static float Interpolate(float from, float to, float t) => from + (to - from) * t;
}

internal readonly record struct MotionPose(float Zoom, float PanX, float PanY);
