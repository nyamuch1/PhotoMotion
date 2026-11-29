namespace PhotoMotion.P0;

internal enum DesktopMode { Classic, Raised }

internal readonly record struct DesktopLayer(
    DesktopMode Mode, nint Parent, nint Icons, nint Worker, uint ProcessId)
{
    private const string IconClass = "SHELLDLL_DefView";
    private const string WorkerClass = "WorkerW";

    public static DesktopLayer? Find()
    {
        var (progman, explorer) = GetDesktop();
        if (progman == 0)
            return null;

        int style = Native.GetWindowLong(progman, Native.GwlExStyle);
        if ((style & Native.WsExNoRedirectionBitmap) != 0)
        {
            nint icons = Native.FindWindowEx(progman, 0, IconClass, null);
            nint worker = Native.FindWindowEx(progman, icons, WorkerClass, null);
            if (!IsExplorerWindow(icons, explorer) || !IsExplorerWindow(worker, explorer) ||
                !Native.IsWindowVisible(worker) || !Native.IsBelow(icons, worker))
                return null;

            return new(DesktopMode.Raised, progman, icons, worker, explorer);
        }

        DesktopLayer? layer = null;
        Native.EnumWindows((root, _) =>
        {
            if (!IsExplorerWindow(root, explorer) || !Native.IsWindowVisible(root))
                return true;

            nint icons = Native.FindWindowEx(root, 0, IconClass, null);
            if (!IsExplorerWindow(icons, explorer))
                return true;

            nint worker = Native.FindWindowEx(0, root, WorkerClass, null);
            if (IsExplorerWindow(worker, explorer) && Native.IsWindowVisible(worker) &&
                Native.FindWindowEx(worker, 0, IconClass, null) == 0 &&
                Native.IsBelow(root, worker))
                layer = new(DesktopMode.Classic, worker, icons, worker, explorer);
            return false;
        }, 0);
        return layer;
    }

    public static (nint Window, uint ProcessId) GetDesktop()
    {
        nint progman = Native.FindWindow("Progman", null);
        uint shellPid = Native.ProcessIdOf(Native.GetShellWindow());
        return shellPid != 0 && Native.ProcessIdOf(progman) == shellPid
            ? (progman, shellPid)
            : default;
    }

    public static bool RequestWorker(nint progman)
    {
        // Explorer's private desktop-layer request. A bounded send keeps recovery responsive.
        nint result = Native.SendMessageTimeout(progman, 0x052C, 0x0D, 1,
            Native.SmtoAbortIfHung | Native.SmtoErrorOnExit, 250, out _);
        return result != 0;
    }

    private static bool IsExplorerWindow(nint window, uint pid) =>
        Native.ProcessIdOf(window) == pid;
}
