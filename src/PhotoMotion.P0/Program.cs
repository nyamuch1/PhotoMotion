using System.ComponentModel;

namespace PhotoMotion.P0;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (StartupOptions.Parse(args) is not StartupOptions options)
        {
            ShowMessage("启动参数无效。请从开始菜单打开播放设置。", MessageBoxIcon.Error);
            return 2;
        }

        using var instance = new Mutex(initiallyOwned: true, @"Local\PhotoMotionWallpaper.Settings", out bool firstInstance);
        if (!firstInstance)
        {
            if (!options.StartHidden)
                ShowMessage("PhotoMotion 已在运行，请从系统托盘打开播放设置。");
            return 0;
        }

        if (!Application.SetHighDpiMode(HighDpiMode.PerMonitorV2))
        {
            ShowMessage("无法初始化显示器 DPI 设置。", MessageBoxIcon.Error);
            return 1;
        }
        Application.EnableVisualStyles();
        using Stream? iconStream = typeof(Program).Assembly.GetManifestResourceStream("PhotoMotion.AppIcon");
        using Icon? embeddedIcon = iconStream is null ? null : new Icon(iconStream);
        Icon icon = embeddedIcon ?? SystemIcons.Application;

        using var cancellation = new CancellationTokenSource();
        var store = options.Configure ? new SettingsStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhotoMotion Wallpaper")) : null;
        AppSettings saved = store?.Load() ?? new AppSettings();
        using var catalog = options.SourceMode ? new SourceCatalog(cancellation.Token) : null;
        if (catalog is not null)
        {
            catalog.SetShuffle(saved.Shuffle);
            foreach (SavedSource source in saved.Sources)
                catalog.Add(source.Path, source.Enabled);
            foreach (string path in options.Paths)
                catalog.Add(path);
        }

        using var playback = !options.SourceMode && options.Paths.Length == 0
            ? null
            : new DisplayPlayback(catalog?.Playlist ?? options.Paths,
                store is not null && !options.HasExplicitDuration ? saved.DurationSeconds : options.Duration,
                catalog, cancellation.Token, options.DisplayCommands);
        if (store is not null)
            playback?.RestoreSettings(saved);
        using var session = new ProbeSession(playback);
        using var settings = playback is not null && catalog is not null
            ? new PlaybackSettingsForm(playback, catalog, session.Refresh, () => session.Issue, store, icon)
            : null;
        using var trayMenu = settings is null ? new ContextMenuStrip() : null;
        using var tray = trayMenu is null ? null : new NotifyIcon
        {
            Icon = icon, Text = "PhotoMotion",
            ContextMenuStrip = trayMenu, Visible = true
        };
        trayMenu?.Items.Add("退出 PhotoMotion", null, (_, _) => Application.ExitThread());

        using var timer = new System.Windows.Forms.Timer { Interval = playback is null ? 1000 : 33 };
        long nextRefresh = Environment.TickCount64;
        long nextFullscreenCheck = nextRefresh;
        bool noPhotos = false;
        timer.Tick += (_, _) =>
        {
            long now = Environment.TickCount64;
            if (now >= nextRefresh)
            {
                nextRefresh = now + 1000;
                session.Refresh();
                settings?.RefreshChoices();
            }

            if (playback is null)
                return;

            if (settings is not null && now >= nextFullscreenCheck)
            {
                nextFullscreenCheck = now + 400;
                playback.UpdateFullscreen(playback.PauseOnFullscreen && Native.IsFullscreenForeground(
                    playback.Displays.Where(display => playback.IsEnabled(display.Id))));
                settings.RefreshPlaybackStatus();
            }

            catalog?.Poll();
            bool newFrame = playback.Advance();
            if (!options.SourceMode && playback.NoUsablePhotos)
            {
                noPhotos = true;
                Application.ExitThread();
                return;
            }
            if (newFrame)
                session.Refresh();
            if (newFrame || !playback.IsPaused)
                session.Repaint();
        };

        try
        {
            if (settings is not null)
            {
                session.Refresh();
                settings.RefreshChoices();
                if (options.Paths.Length > 0 || options.HasExplicitDuration)
                    settings.SaveSettings();
                if (!options.StartHidden)
                    settings.Show();
            }
            timer.Start();
            Application.Run();
            if (noPhotos)
                ShowMessage("没有可以播放的照片。", MessageBoxIcon.Warning);
            return noPhotos ? 1 : 0;
        }
        finally
        {
            timer.Stop();
            cancellation.Cancel();
        }
    }

    private static void ShowMessage(string message, MessageBoxIcon icon = MessageBoxIcon.Information) =>
        MessageBox.Show(message, "PhotoMotion Wallpaper", MessageBoxButtons.OK, icon);
}

internal sealed class ProbeSession(DisplayPlayback? playback) : IDisposable
{
    private DesktopLayer? attachedLayer;
    private DisplayInfo[] monitors = [];
    private readonly List<ProbeSurface> surfaces = [];
    public string? Issue { get; private set; }
    private long nextWorkerRequest = Environment.TickCount64;
    private (nint Window, uint ProcessId) requestedWorker;

    public void Refresh()
    {
        try
        {
            Issue = null;
            DisplayInfo[] currentMonitors = Native.GetMonitors();
            playback?.SetDisplays(currentMonitors);
            DisplayInfo[] ready = playback is null
                ? currentMonitors
                : currentMonitors.Where(display => playback.VisiblePlayer(display.Id) is not null).ToArray();
            if (ready.Length == 0 && playback is not null)
            {
                ClearSurfaces();
                return;
            }

            if (DesktopLayer.Find() is not DesktopLayer layer)
            {
                ClearSurfaces();
                long now = Environment.TickCount64;
                var desktop = DesktopLayer.GetDesktop();
                if (desktop.Window != 0 && desktop != requestedWorker && now >= nextWorkerRequest)
                {
                    nextWorkerRequest = now + 5000;
                    if (DesktopLayer.RequestWorker(desktop.Window))
                        requestedWorker = desktop;
                }

                Issue = "正在等待 Windows 桌面恢复。";
                return;
            }

            requestedWorker = default;
            if (layer == attachedLayer && ready.SequenceEqual(monitors) &&
                surfaces.All(surface => surface.IsVisible && surface.IsPlacedOn(layer)))
                return;

            if (layer != attachedLayer)
                ClearSurfaces();
            foreach (ProbeSurface surface in surfaces.ToArray())
            {
                if (ready.Contains(surface.Display) && surface.IsVisible && surface.IsPlacedOn(layer) &&
                    (playback is not null || surface.DisplayNumber == Array.IndexOf(currentMonitors, surface.Display) + 1))
                    continue;
                surface.Dispose();
                surfaces.Remove(surface);
            }
            if (ready.Length == 0)
            {
                Issue = "无法读取显示器。";
                return;
            }

            var added = new List<ProbeSurface>();
            foreach (DisplayInfo display in ready)
            {
                if (surfaces.Any(surface => surface.Display == display))
                    continue;
                ProbeSurface surface = ProbeSurface.Create(layer, display,
                    Array.IndexOf(currentMonitors, display) + 1, playback);
                surfaces.Add(surface);
                added.Add(surface);
            }

            if (DesktopLayer.Find() != layer || !surfaces.All(surface => surface.IsPlacedOn(layer)))
                throw new InvalidOperationException("Desktop layout changed during attachment.");

            foreach (ProbeSurface surface in added)
                surface.Reveal(layer);

            attachedLayer = layer;
            monitors = ready;

        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ClearSurfaces();
            Issue = "无法挂载到 Windows 桌面，正在重试。";
        }
    }

    public void Repaint()
    {
        foreach (ProbeSurface surface in surfaces)
            surface.RequestPaint();
    }

    private void ClearSurfaces()
    {
        foreach (ProbeSurface surface in surfaces)
            surface.Dispose();
        surfaces.Clear();
        attachedLayer = null;
        monitors = [];
    }

    public void Dispose() => ClearSurfaces();
}
