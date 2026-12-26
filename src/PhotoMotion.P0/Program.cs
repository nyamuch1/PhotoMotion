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
                catalog.Add(source.Path, source.Enabled, source.Kind);
            foreach (string path in options.Paths)
                catalog.Add(path);
        }

        using var playback = !options.SourceMode && options.Paths.Length == 0
            ? null
            : new DisplayPlayback(catalog?.Playlist ?? options.Paths, options.Duration, catalog, cancellation.Token, options.DisplayCommands);
        if (store is not null)
            playback?.RestoreSettings(saved, !options.HasExplicitDuration);
        using var session = new ProbeSession(playback);
        using var settingsService = playback is not null && catalog is not null
            ? new SettingsService(playback, catalog, store, saved, session.Refresh, session.Repaint, () => session.Issue)
            : null;
        using ISettingsWindow? settings = settingsService is null ? null : options.LegacySettings
            ? new PlaybackSettingsForm(settingsService, session.Refresh, session.Repaint, icon)
            : new ModernSettingsWindow(settingsService, icon);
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
        bool noMedia = false;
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
            settings?.RefreshPreviews(newFrame);
            if (!options.SourceMode && playback.NoUsableMedia)
            {
                noMedia = true;
                Application.ExitThread();
                return;
            }
            if (newFrame)
            {
                session.Refresh();
                session.Repaint();
            }
            else
            {
                session.RepaintAnimated();
            }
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
                    settings.ShowSettings();
            }
            timer.Start();
            Application.Run();
            if (noMedia)
                ShowMessage("没有可以播放的图片或视频。", MessageBoxIcon.Warning);
            return noMedia ? 1 : 0;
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

    public void Refresh()
    {
        try
        {
            Issue = null;
            DisplayInfo[] currentMonitors = Native.GetMonitors();
            playback?.SetDisplays(currentMonitors);
            DisplayInfo[] ready = playback is null
                ? currentMonitors
                : currentMonitors.Where(display => playback.HasVisibleFrame(display.Id)).ToArray();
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
                if (desktop.Window != 0 && now >= nextWorkerRequest)
                {
                    nextWorkerRequest = now + 5000;
                    DesktopLayer.RequestWorker(desktop.Window);
                }

                Issue = "正在等待 Windows 桌面恢复。";
                return;
            }

            if (layer == attachedLayer && ready.SequenceEqual(monitors) && surfaces.Count == ready.Length &&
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

            foreach (DisplayInfo display in ready)
            {
                if (surfaces.Any(surface => surface.Display == display))
                    continue;

                ProbeSurface? surface = null;
                try
                {
                    surface = ProbeSurface.Create(layer, display,
                        Array.IndexOf(currentMonitors, display) + 1, playback);
                    if (DesktopLayer.Find() != layer)
                        break;
                    surface.Reveal(layer);
                    surfaces.Add(surface);
                    surface = null;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    Issue = "部分显示器无法挂载，正在重试。";
                }
                finally
                {
                    surface?.Dispose();
                }
            }

            if (DesktopLayer.Find() != layer || !surfaces.All(surface => surface.IsPlacedOn(layer)))
                throw new InvalidOperationException("Desktop layout changed during attachment.");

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

    public void RepaintAnimated()
    {
        foreach (ProbeSurface surface in surfaces)
        {
            if (playback?.HasAnimatedFrame(surface.Display) == true)
                surface.RequestPaint();
        }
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
