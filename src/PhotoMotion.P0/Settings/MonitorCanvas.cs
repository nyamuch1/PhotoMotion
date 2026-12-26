using System.Drawing.Imaging;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bitmap = System.Drawing.Bitmap;
using Canvas = System.Windows.Controls.Canvas;
using Graphics = System.Drawing.Graphics;
using MediaColor = System.Windows.Media.Color;
using Rectangle = System.Drawing.Rectangle;
using WpfButton = System.Windows.Controls.Button;
using WpfImage = System.Windows.Controls.Image;
using Brush = System.Windows.Media.Brush;
using WpfText = System.Windows.Controls.TextBlock;

namespace PhotoMotion.P0;

internal sealed class MonitorCanvas : Canvas, IDisposable
{
    private readonly List<Tile> tiles = [];
    private long nextFrame;
    private string? selectedId;
    private bool dirty;
    private Rectangle[] displayBounds = [];

    public event Action<string>? Selected;

    public void SetDisplays(IReadOnlyList<DisplayInfo> displays)
    {
        ClearTiles();
        displayBounds = displays.Select(display => display.Bounds).ToArray();
        if (displays.Count == 0)
        {
            var empty = new WpfText { Text = "未检测到显示器" };
            empty.SetResourceReference(WpfText.ForegroundProperty, "MutedBrush");
            SetLeft(empty, 12);
            SetTop(empty, 12);
            Children.Add(empty);
            return;
        }

        for (int i = 0; i < displays.Count; i++)
        {
            var tile = new Tile(displays[i], i + 1);
            tile.Button.Click += (_, _) => Selected?.Invoke(tile.Display.Id);
            tiles.Add(tile);
            Children.Add(tile.Button);
        }
        dirty = true;
    }

    public void SetSelection(string? id)
    {
        selectedId = id;
        dirty = true;
    }

    public void UpdateFrames(DisplayPlayback playback, bool frameChanged, bool renderFrames = true)
    {
        dirty |= frameChanged;
        if (!renderFrames || !IsVisible || tiles.Count == 0)
            return;

        long now = Environment.TickCount64;
        if (now < nextFrame)
            return;
        nextFrame = now + 100;
        bool refresh = dirty;
        dirty = false;
        foreach (Tile tile in tiles)
        {
            if (tile.UpdateState(playback, StringComparer.OrdinalIgnoreCase.Equals(selectedId, tile.Display.Id))
                && (refresh || !tile.HasPreview || playback.HasAnimatedFrame(tile.Display)))
                dirty |= !tile.Render(playback);
        }
    }

    protected override System.Windows.Size MeasureOverride(System.Windows.Size constraint)
    {
        if (tiles.Count == 0)
            base.MeasureOverride(constraint);

        Rectangle desktop = displayBounds.Length == 0 ? new Rectangle(0, 0, 16, 9) : displayBounds.Aggregate(Rectangle.Union);
        double aspect = desktop.Height / (double)desktop.Width;
        double width = double.IsFinite(constraint.Width) ? constraint.Width : 360;
        double height = 8 + Math.Max(0, width - 8) * aspect;
        return new System.Windows.Size(0, Math.Min(constraint.Height, Math.Max(80, height)));
    }

    protected override System.Windows.Size ArrangeOverride(System.Windows.Size arrangeSize)
    {
        if (tiles.Count == 0)
            return base.ArrangeOverride(arrangeSize);

        Rectangle[] layout = DisplayArrangement.Fit(displayBounds,
            new Rectangle(4, 4, Math.Max(0, (int)arrangeSize.Width - 8), Math.Max(0, (int)arrangeSize.Height - 8)));
        for (int i = 0; i < tiles.Count; i++)
        {
            Rect bounds = new(0, 0, 0, 0);
            if (i < layout.Length)
            {
                Rectangle rect = layout[i];
                int gap = rect.Width > 6 && rect.Height > 6 ? 2 : 0;
                bounds = new Rect(rect.Left + gap, rect.Top + gap, rect.Width - gap * 2, rect.Height - gap * 2);
            }

            WpfButton button = tiles[i].Button;

            // Give each tile its final bounds in this pass, including when the window first opens.
            button.Measure(bounds.Size);
            button.Arrange(bounds);
        }
        dirty = true;
        return arrangeSize;
    }

    private void ClearTiles()
    {
        foreach (Tile tile in tiles)
            tile.Dispose();
        tiles.Clear();
        displayBounds = [];
        Children.Clear();
    }

    public void Dispose() => ClearTiles();

    private sealed class Tile : IDisposable
    {
        private static readonly Brush DisabledOverlay = FreezeBrush(185, 60, 60, 60);
        private readonly WpfImage image = new() { Stretch = Stretch.Fill };
        private readonly System.Windows.Controls.Border veil = new() { Background = DisabledOverlay, Visibility = Visibility.Collapsed };
        private readonly string description;
        private Bitmap? buffer;
        private WriteableBitmap? pixels;
        private string? previousState;
        private bool? previousSelection;

        public Tile(DisplayInfo display, int number)
        {
            Display = display;
            description = $"屏幕 {number} · {display.Bounds.Width} × {display.Bounds.Height}";
            var panel = new System.Windows.Controls.Grid { ClipToBounds = true };
            panel.Children.Add(image);
            panel.Children.Add(veil);
            Button = new WpfButton
            {
                Content = panel, Padding = new Thickness(1), Margin = new Thickness(0), MinHeight = 0, BorderThickness = new Thickness(2),
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch
            };
            // The arrangement tiles need to fill their bounds, including on very small displays.
            Button.SetResourceReference(WpfButton.StyleProperty, typeof(WpfButton));
            Button.SetResourceReference(WpfButton.BackgroundProperty, "FieldBrush");
        }

        public DisplayInfo Display { get; }
        public WpfButton Button { get; }

        public bool UpdateState(DisplayPlayback playback, bool selected)
        {
            bool enabled = playback.WallpaperEnabled && playback.IsEnabled(Display.Id);
            bool hasFrame = enabled && playback.HasVisibleFrame(Display.Id);
            string state = !playback.WallpaperEnabled ? "壁纸已禁用" : !enabled ? "已关闭" : !hasFrame ? "暂无画面" : playback.IsPaused ? "已暂停" : "播放中";
            if (previousSelection != selected)
            {
                previousSelection = selected;
                Button.SetResourceReference(WpfButton.BorderBrushProperty, selected ? "AccentBrush" : "LineBrush");
            }
            if (previousState != state)
            {
                previousState = state;
                Button.ToolTip = $"{description} · {Display.ScalePercent}% · {state}";
                AutomationProperties.SetName(Button, $"{description} · {state}");
                veil.Visibility = !enabled ? Visibility.Visible : Visibility.Collapsed;
            }
            if (!hasFrame)
                ReleaseImage();
            return hasFrame;
        }

        public bool HasPreview => pixels is not null;

        public bool Render(DisplayPlayback playback)
        {
            if (Button.RenderSize.Width < 8 || Button.RenderSize.Height < 8)
                return true;

            if (buffer is null)
            {
                System.Drawing.Size displaySize = Display.Bounds.Size;
                const int maximumEdge = 256;
                double scale = Math.Min(1, (double)maximumEdge / Math.Max(displaySize.Width, displaySize.Height));
                int width = Math.Max(1, (int)(displaySize.Width * scale));
                int height = Math.Max(1, (int)(displaySize.Height * scale));
                buffer = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                pixels = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
                image.Source = pixels;
            }

            WriteableBitmap output = pixels!;
            if (!output.TryLock(new Duration(TimeSpan.Zero)))
                return false;

            try
            {
                var area = new Rectangle(0, 0, buffer.Width, buffer.Height);
                using (Graphics graphics = Graphics.FromImage(buffer))
                {
                    graphics.Clear(System.Drawing.Color.Black);
                    playback.Paint(graphics, area, Display);
                }

                BitmapData data = buffer.LockBits(area, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                try
                {
                    CopyPixels(data, output, area.Width, area.Height);
                    output.AddDirtyRect(new Int32Rect(0, 0, area.Width, area.Height));
                }
                finally
                {
                    buffer.UnlockBits(data);
                }
                return true;
            }
            finally
            {
                output.Unlock();
            }
        }

        private static unsafe void CopyPixels(BitmapData data, WriteableBitmap output, int width, int height)
        {
            int rowBytes = width * sizeof(uint);
            for (int row = 0; row < height; row++)
            {
                byte* source = (byte*)data.Scan0 + row * data.Stride;
                byte* destination = (byte*)output.BackBuffer + row * output.BackBufferStride;
                Buffer.MemoryCopy(source, destination, output.BackBufferStride, rowBytes);
            }
        }

        private void ReleaseImage()
        {
            if (buffer is null)
                return;
            image.Source = null;
            pixels = null;
            buffer.Dispose();
            buffer = null;
        }

        public void Dispose() => ReleaseImage();

        private static SolidColorBrush FreezeBrush(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
