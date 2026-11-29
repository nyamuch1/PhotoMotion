using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PhotoMotion.P0;

internal sealed class ProbeSurface(DisplayInfo display, int monitorNumber, DisplayPlayback? playback) : NativeWindow, IDisposable
{
    private readonly BufferedGraphicsContext? bufferContext = playback is null ? null : new BufferedGraphicsContext();

    public DisplayInfo Display => display;
    public int DisplayNumber => monitorNumber;
    public bool IsVisible => Handle != 0 && Native.IsWindowVisible(Handle);

    public static ProbeSurface Create(DesktopLayer layer, DisplayInfo display, int monitorNumber,
        DisplayPlayback? playback)
    {
        nint parentContext = Native.GetWindowDpiAwarenessContext(layer.Parent);
        if (parentContext == 0)
            throw new InvalidOperationException("Could not read the desktop host DPI context.");

        nint previousContext = Native.SetThreadDpiAwarenessContext(parentContext);
        if (previousContext == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not enter the desktop host DPI context.");

        ProbeSurface? surface = null;
        try
        {
            // NativeWindow captures the current DPI context in its constructor.
            surface = new ProbeSurface(display, monitorNumber, playback);
            surface.Attach(layer);
            return surface;
        }
        catch (Win32Exception ex)
        {
            surface?.Dispose();
            throw new Win32Exception(ex.NativeErrorCode,
                $"{ex.Message} mode={layer.Mode} parent=0x{layer.Parent:X} " +
                $"parent_dpi_context=0x{parentContext:X} thread_dpi_context=0x{previousContext:X} " +
                $"display={monitorNumber}");
        }
        catch
        {
            surface?.Dispose();
            throw;
        }
        finally
        {
            Native.SetThreadDpiAwarenessContext(previousContext);
        }
    }

    private void Attach(DesktopLayer layer)
    {
        var clientBounds = Native.ToClient(layer.Parent, display.Bounds);
        if (!Native.GetClientRect(layer.Parent, out Native.Rect parentBounds) ||
            !parentBounds.ToRectangle().Contains(clientBounds))
            throw new InvalidOperationException("Desktop host does not cover a monitor.");

        bool raised = layer.Mode == DesktopMode.Raised;
        var parameters = new CreateParams
        {
            Caption = playback is null ? "PhotoMotion P0" : "PhotoMotion P1",
            Parent = layer.Parent,
            Style = Native.WsChild | Native.WsDisabled,
            ExStyle = Native.WsExNoActivate |
                (raised ? Native.WsExLayered | Native.WsExTransparent : 0),
            X = clientBounds.X,
            Y = clientBounds.Y,
            Width = clientBounds.Width,
            Height = clientBounds.Height
        };

        try
        {
            CreateHandle(parameters);
        }
        catch (Win32Exception ex)
        {
            throw new Win32Exception(ex.NativeErrorCode, $"CreateWindowEx failed for client bounds {clientBounds}.");
        }

        if (raised && !Native.SetLayeredWindowAttributes(Handle, 0, 255, Native.LwaAlpha))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not set surface alpha.");

        // Only position our window. In raised mode insert it immediately below the icon view.
        Place(layer, 0);
    }

    public void RequestPaint()
    {
        if (Handle != 0)
            Native.InvalidateRect(Handle, 0, false);
    }

    public bool IsPlacedOn(DesktopLayer layer) =>
        Handle != 0 &&
        Native.GetAncestor(Handle, Native.GaParent) == layer.Parent &&
        Native.GetWindowRect(Handle, out Native.Rect bounds) &&
        bounds.ToRectangle() == display.Bounds &&
        (layer.Mode == DesktopMode.Classic ||
            (Native.IsBelow(layer.Icons, Handle) && Native.IsBelow(Handle, layer.Worker)));

    public void Reveal(DesktopLayer layer)
    {
        if (!IsPlacedOn(layer))
            throw new InvalidOperationException("Surface no longer matches the desktop layer.");

        Place(layer, Native.SwpShowWindow | Native.SwpNoZOrder);
        if (!IsVisible)
            throw new InvalidOperationException("Desktop surface is hidden.");
    }

    private void Place(DesktopLayer layer, uint flags)
    {
        nint after = layer.Mode == DesktopMode.Raised ? layer.Icons : 0;
        if (!Native.SetWindowPos(Handle, after, 0, 0, 0, 0,
                flags | Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not position desktop surface.");
    }

    protected override void WndProc(ref Message message)
    {
        switch (message.Msg)
        {
            case 0x0014: // WM_ERASEBKGND. WM_PAINT fills the client area.
                message.Result = 1;
                return;
            case 0x0084: // WM_NCHITTEST
                message.Result = -1; // HTTRANSPARENT, in addition to WS_DISABLED.
                return;
            case 0x000F: // WM_PAINT
                Paint(message.HWnd);
                message.Result = 0;
                return;
            default:
                base.WndProc(ref message);
                return;
        }
    }

    private void Paint(nint window)
    {
        nint dc = Native.BeginPaint(window, out Native.PaintStruct paint);
        try
        {
            if (dc == 0 || !Native.GetClientRect(window, out Native.Rect bounds))
                return;

            Rectangle area = bounds.ToRectangle();
            if (area.Width <= 0 || area.Height <= 0)
                return;

            if (playback is not null && bufferContext is not null)
            {
                var bufferSize = new Size(area.Width + 1, area.Height + 1);
                if (bufferContext.MaximumBuffer != bufferSize)
                    bufferContext.MaximumBuffer = bufferSize;

                if (playback.VisiblePlayer(display.Id) is PhotoPlayback player)
                {
                    using BufferedGraphics buffer = bufferContext.Allocate(dc, area);
                    player.Paint(buffer.Graphics, area, display.Bounds.Size, playback.GetAppearance(display.Id));
                    buffer.Render(dc);
                }
                return;
            }

            using Graphics graphics = Graphics.FromHdc(dc);
            graphics.Clear(monitorNumber % 2 == 0 ? Color.MidnightBlue : Color.DarkSlateGray);
            if (area.Width > 3 && area.Height > 3)
                graphics.DrawRectangle(Pens.LightSkyBlue, 1, 1, area.Width - 3, area.Height - 3);
            graphics.DrawLine(Pens.LightSkyBlue, 0, 0, area.Width, area.Height);
            graphics.DrawLine(Pens.LightSkyBlue, area.Width, 0, 0, area.Height);
            using Font labelFont = SystemFonts.MessageBoxFont ?? new Font(FontFamily.GenericSansSerif, 9);
            TextRenderer.DrawText(graphics,
                $"PhotoMotion P0  |  Display {monitorNumber}\n" +
                $"{display.Bounds.Width} x {display.Bounds.Height}  ({display.Bounds.X}, {display.Bounds.Y})",
                labelFont, area, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        finally
        {
            Native.EndPaint(window, in paint);
        }
    }

    public void Dispose()
    {
        if (Handle != 0)
            DestroyHandle();
        bufferContext?.Dispose();
    }
}
