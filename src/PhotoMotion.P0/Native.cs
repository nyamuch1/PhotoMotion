using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PhotoMotion.P0;

internal static class Native
{
    internal const int GwlExStyle = -20;
    internal const int WsChild = 0x40000000;
    internal const int WsDisabled = 0x08000000;
    internal const int WsExTransparent = 0x00000020;
    internal const int WsExLayered = 0x00080000;
    internal const int WsExNoRedirectionBitmap = 0x00200000;
    internal const int WsExNoActivate = 0x08000000;
    internal const uint LwaAlpha = 0x00000002;
    internal const uint GaParent = 1;
    private const uint GwHwndNext = 2;
    internal const uint SmtoAbortIfHung = 0x0002;
    internal const uint SmtoErrorOnExit = 0x0020;
    internal const uint SwpNoSize = 0x0001;
    internal const uint SwpNoMove = 0x0002;
    internal const uint SwpNoZOrder = 0x0004;
    internal const uint SwpNoActivate = 0x0010;
    internal const uint SwpShowWindow = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;

        public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PaintStruct
    {
        public nint Dc;
        public int Erase;
        public Rect Paint;
        public int Restore, Update;

        // PAINTSTRUCT.rgbReserved is an inline BYTE[32].
        public int Reserved0, Reserved1, Reserved2, Reserved3, Reserved4, Reserved5, Reserved6, Reserved7;
    }

    internal static uint ProcessIdOf(nint window) =>
        window != 0 && GetWindowThreadProcessId(window, out uint pid) != 0 ? pid : 0;

    internal static void SetSettingsCaptionColors(nint window, uint background, uint foreground)
    {
        const int dwmCaptionColor = 35, dwmTextColor = 36;
        if (window != 0 && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            _ = DwmSetWindowAttribute(window, dwmCaptionColor, in background, sizeof(uint));
            _ = DwmSetWindowAttribute(window, dwmTextColor, in foreground, sizeof(uint));
        }
    }

    internal static bool IsFullscreenForeground(IEnumerable<DisplayInfo> displays)
    {
        const int dwmExtendedFrameBounds = 9;
        const int dwmCloaked = 14;
        const int gwlStyle = -16;
        const int wsCaption = 0x00C00000;
        nint foreground = GetForegroundWindow();
        if (foreground == 0 || foreground == GetShellWindow() || ProcessIdOf(foreground) == Environment.ProcessId ||
            !IsWindowVisible(foreground) || IsIconic(foreground) ||
            (IsZoomed(foreground) && (GetWindowLong(foreground, gwlStyle) & wsCaption) != 0))
            return false;

        if (DwmGetWindowAttribute(foreground, dwmCloaked, out uint cloaked, sizeof(uint)) == 0 && cloaked != 0)
            return false;

        if (DwmGetWindowAttribute(foreground, dwmExtendedFrameBounds, out Rect frame,
                (uint)Marshal.SizeOf<Rect>()) != 0 && !GetWindowRect(foreground, out frame))
            return false;
        Rectangle bounds = frame.ToRectangle();
        return displays.Any(display => FullscreenBounds.Covers(bounds, display.Bounds));
    }

    internal static bool IsBelow(nint above, nint below)
    {
        // Bound the walk because other processes can reorder windows mid-enumeration.
        for (int i = 0; i < 4096 && above != 0; i++)
        {
            above = GetWindow(above, GwHwndNext);
            if (above != 0 && above == below)
                return true;
        }
        return false;
    }

    internal static DisplayInfo[] GetMonitors()
    {
        var result = new List<DisplayInfo>();
        bool AddMonitor(nint monitor, nint dc, ref Rect rect, nint data)
        {
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(monitor, ref info))
                return true;
            Rectangle bounds = info.Monitor.ToRectangle();
            if (bounds.Width <= 0 || bounds.Height <= 0 || string.IsNullOrEmpty(info.DeviceName))
                return true;
            int scale = GetScaleFactorForMonitor(monitor, out int percent) == 0 ? percent : 0;
            result.Add(new DisplayInfo(GetMonitorId(info.DeviceName), info.DeviceName, bounds, scale));
            return true;
        }

        if (!EnumDisplayMonitors(0, 0, AddMonitor, 0))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not enumerate displays.");
        return result.DistinctBy(display => display.Bounds)
            .OrderBy(display => display.Bounds.X).ThenBy(display => display.Bounds.Y)
            .ThenBy(display => display.DeviceName, StringComparer.Ordinal)
            .GroupBy(display => display.Id, StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Skip(1).Any()
                ? group.Select(display => display with { Id = display.DeviceName })
                : group)
            .OrderBy(display => display.Bounds.X).ThenBy(display => display.Bounds.Y).ToArray();
    }

    private static string GetMonitorId(string deviceName)
    {
        const uint interfaceNameFlag = 1;
        const uint monitorActive = 1;
        var child = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
        for (uint index = 0; EnumDisplayDevices(deviceName, index, ref child, interfaceNameFlag); index++)
        {
            if ((child.StateFlags & monitorActive) != 0 && !string.IsNullOrEmpty(child.DeviceId))
                return child.DeviceId;
        }
        return deviceName;
    }

    internal static Rectangle ToClient(nint parent, Rectangle screen)
    {
        var topLeft = new Point { X = screen.Left, Y = screen.Top };
        var bottomRight = new Point { X = screen.Right, Y = screen.Bottom };
        if (!PhysicalToLogicalPointForPerMonitorDPI(parent, ref topLeft) ||
            !PhysicalToLogicalPointForPerMonitorDPI(parent, ref bottomRight))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not convert display bounds to the desktop host DPI.");

        var rect = new Rect { Left = topLeft.X, Top = topLeft.Y, Right = bottomRight.X, Bottom = bottomRight.Y };
        int offset = MapWindowPoints(0, parent, ref rect, 2);
        int error = Marshal.GetLastPInvokeError();
        if (offset == 0 && error != 0)
            throw new Win32Exception(error, "Could not map display bounds to the desktop host.");
        return rect.ToRectangle();
    }

    private delegate bool MonitorCallback(nint monitor, nint dc, ref Rect bounds, nint data);
    internal delegate bool WindowCallback(nint window, nint data);

    [DllImport("user32.dll")]
    internal static extern nint GetShellWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern nint FindWindow(string className, string? title);

    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern nint FindWindowEx(nint parent, nint after, string className, string? title);

    // GWL_EXSTYLE retrieves a 32-bit style on both 32-bit and 64-bit Windows.
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true)]
    internal static extern int GetWindowLong(nint window, int index);

    [DllImport("user32.dll")]
    internal static extern bool EnumWindows(WindowCallback callback, nint data);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint command);

    [DllImport("user32.dll")]
    internal static extern nint GetAncestor(nint window, uint flags);

    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(nint window);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in uint value, uint size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out Rect frame, uint size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out uint value, uint size);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true, SetLastError = true)]
    internal static extern nint SendMessageTimeout(nint window, uint message, nuint wParam, nint lParam,
        uint flags, uint timeout, out nuint result);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice display, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetScaleFactorForMonitor(nint monitor, out int scale);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int MapWindowPoints(nint from, nint to, ref Rect points, uint count);

    [DllImport("user32.dll")]
    internal static extern nint GetWindowDpiAwarenessContext(nint window);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern nint SetThreadDpiAwarenessContext(nint context);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PhysicalToLogicalPointForPerMonitorDPI(nint window, ref Point point);

    [DllImport("user32.dll")]
    internal static extern bool GetClientRect(nint window, out Rect rect);

    [DllImport("user32.dll")]
    internal static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetWindowPos(nint window, nint after, int x, int y,
        int width, int height, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);

    [DllImport("user32.dll")]
    internal static extern nint BeginPaint(nint window, out PaintStruct paint);

    [DllImport("user32.dll")]
    internal static extern bool EndPaint(nint window, in PaintStruct paint);

    [DllImport("user32.dll")]
    internal static extern bool InvalidateRect(nint window, nint rect, bool erase);
}
