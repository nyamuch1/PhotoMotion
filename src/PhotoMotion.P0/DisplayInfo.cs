using System.Drawing;

namespace PhotoMotion.P0;

internal readonly record struct DisplayInfo(string Id, string DeviceName, Rectangle Bounds, int ScalePercent);
