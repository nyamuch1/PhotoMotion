using System.Drawing.Drawing2D;

namespace PhotoMotion.P0;

internal sealed class DisplayPreview : RadioButton
{
    private readonly DisplayPlayback playback;
    private readonly bool selectable;

    public DisplayPreview(DisplayPlayback playback, DisplayInfo display, int number, bool selectable)
    {
        this.playback = playback;
        this.selectable = selectable;
        Display = display;
        Text = number.ToString();
        Appearance = Appearance.Button;
        AutoCheck = false;
        TabStop = selectable;
        Cursor = selectable ? Cursors.Hand : Cursors.Default;
        AccessibleRole = selectable ? AccessibleRole.RadioButton : AccessibleRole.Graphic;
        SetStyle(ControlStyles.Selectable, selectable);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public DisplayInfo Display { get; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Rectangle bounds = ClientRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        bool selected = selectable && Checked;
        int border = Math.Min(LogicalToDeviceUnits(selected ? 2 : 1), (Math.Min(bounds.Width, bounds.Height) - 1) / 2);
        Rectangle picture = Rectangle.Inflate(bounds, -border, -border);
        e.Graphics.FillRectangle(selected ? SystemBrushes.Highlight : SystemBrushes.ControlDark, bounds);
        e.Graphics.FillRectangle(SystemBrushes.ControlDarkDark, picture);

        if (playback.VisiblePlayer(Display.Id) is PhotoPlayback player)
        {
            GraphicsState state = e.Graphics.Save();
            try
            {
                e.Graphics.SetClip(picture, CombineMode.Intersect);
                player.Paint(e.Graphics, picture, Display.Bounds.Size, playback.GetAppearance(Display.Id));
            }
            finally
            {
                e.Graphics.Restore(state);
            }
        }
        else
        {
            string message = playback.IsEnabled(Display.Id) ? "暂无画面" : "已关闭";
            TextRenderer.DrawText(e.Graphics, message, Font, picture, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        if (selectable)
        {
            int padding = LogicalToDeviceUnits(4);
            Size text = TextRenderer.MeasureText(e.Graphics, Text, Font);
            var badge = new Rectangle(picture.Left + padding, picture.Top + padding, text.Width + padding, text.Height);
            if (picture.Contains(badge))
            {
                e.Graphics.FillRectangle(selected ? SystemBrushes.Highlight : Brushes.Black, badge);
                TextRenderer.DrawText(e.Graphics, Text, Font, badge, selected ? SystemColors.HighlightText : Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            if (Focused && ShowFocusCues && picture.Width > padding * 2 && picture.Height > padding * 2)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(picture, -padding, -padding));
        }
    }
}
