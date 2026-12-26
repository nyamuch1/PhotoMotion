namespace PhotoMotion.P0;

internal interface ISettingsWindow : IDisposable
{
    void ShowSettings();
    void SaveSettings();
    void RefreshChoices();
    void RefreshPlaybackStatus();
    void RefreshPreviews(bool frameChanged);
}

internal sealed class SettingsService : IDisposable
{
    private readonly SettingsStore? store;
    private readonly Action refreshDesktop;
    private readonly Action repaintDesktop;
    private readonly Func<string?> desktopIssue;
    private readonly Queue<string> diagnostics = new();
    private AppSettings? pending;
    private Task<string?>? writing;
    private long due;
    private string? lastIssue;

    public SettingsService(DisplayPlayback playback, SourceCatalog catalog, SettingsStore? store, AppSettings restored,
        Action refreshDesktop, Action repaintDesktop, Func<string?> desktopIssue)
    {
        Playback = playback;
        Catalog = catalog;
        this.store = store;
        this.refreshDesktop = refreshDesktop;
        this.repaintDesktop = repaintDesktop;
        this.desktopIssue = desktopIssue;
        Dark = restored.DarkSettings;
        SoftwarePreview = restored.SoftwarePreview;
        StartupAvailable = store is not null;
        if (StartupAvailable)
        {
            try
            {
                Startup = WindowsStartup.IsEnabled();
            }
            catch (Exception error) when (IsSettingsError(error))
            {
                StartupAvailable = false;
                StartupNotice = "无法读取开机启动状态。";
            }
        }
        if (store is { Status.Length: > 0 })
            StartupNotice = store.Status;
        Playback.SettingsChanged += SaveSettings;
        Catalog.SettingsChanged += SaveSettings;
    }

    public DisplayPlayback Playback { get; }
    public SourceCatalog Catalog { get; }
    public bool StartupAvailable { get; }
    public bool Startup { get; private set; }
    public bool Dark { get; private set; }
    public bool SoftwarePreview { get; private set; }
    public string? StartupNotice { get; }
    public string? Issue => desktopIssue() ?? Playback.StartupIssue;
    public string Diagnostics => diagnostics.Count == 0 ? "暂无诊断记录" : string.Join(Environment.NewLine, diagnostics);
    public event Action<string, bool>? Notice;

    public void SaveSettings()
    {
        if (store is null)
            return;
        pending = Playback.CaptureSettings(Startup) with { DarkSettings = Dark, SoftwarePreview = SoftwarePreview };
        due = Environment.TickCount64 + 300;
    }

    public void Tick()
    {
        if (Issue != lastIssue)
        {
            lastIssue = Issue;
            if (lastIssue is not null)
                Record("桌面宿主或播放设置报告异常。");
        }

        if (writing?.IsCompleted == true)
        {
            string? error = writing.GetAwaiter().GetResult();
            writing = null;
            if (error is not null)
                Publish(error, true);
            else if (pending is null)
                Publish("设置已保存");
        }

        if (writing is null && pending is AppSettings snapshot && Environment.TickCount64 >= due)
        {
            pending = null;
            writing = Task.Run(() => Write(snapshot));
        }
    }

    public string WallpaperToggleLabel => Playback.WallpaperEnabled ? "禁用壁纸" : "启用壁纸";

    public void ToggleWallpaper()
    {
        Playback.SetWallpaperEnabled(!Playback.WallpaperEnabled);
        refreshDesktop();
    }

    public void ChangeDisplay(string id, bool enabled, bool only = false)
    {
        Playback.SetDisplayEnabled(id, enabled, only);
        refreshDesktop();
    }

    public void EnableAll()
    {
        Playback.EnableAllDisplays();
        refreshDesktop();
    }

    public void ChangeMode(bool independent)
    {
        Playback.SelectMode(independent);
        refreshDesktop();
    }

    public void ChangeAppearance(string id, DisplayAppearance appearance)
    {
        Playback.SetAppearance(id, appearance);
        repaintDesktop();
    }

    public void ChangeSpan(bool enabled)
    {
        Playback.SetSpan(enabled);
        repaintDesktop();
    }

    public bool ChangeSources(string displayId, int[]? ids)
    {
        if (ids is { Length: 0 } && Playback.IsEnabled(displayId))
        {
            Publish("请为当前显示器保留至少一个来源。", true);
            return false;
        }
        bool wasIndependent = Playback.IsIndependent;
        Playback.SetDisplaySources(displayId, ids);
        refreshDesktop();
        if (!wasIndependent && Playback.IsIndependent)
            Publish("已切换到各屏独立播放。");
        return true;
    }

    public void ChangeStartup(bool enabled)
    {
        if (!StartupAvailable || Startup == enabled)
            return;
        try
        {
            WindowsStartup.SetEnabled(enabled);
            Startup = enabled;
            SaveSettings();
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            Publish(error is InvalidOperationException ? error.Message : "无法更改开机启动设置。", true);
        }
    }

    public void ChangeTheme(bool dark)
    {
        Dark = dark;
        SaveSettings();
    }

    public void ChangePreviewRendering(bool software)
    {
        SoftwarePreview = software;
        SaveSettings();
    }

    public void AddSource(string path, SourceKind kind)
    {
        if (!Catalog.Add(path, kind: kind))
            Publish("来源已存在或路径无效。", true);
    }

    public void SourceAction(int id, string action)
    {
        if (!Catalog.ChangeSource(id, action))
            Publish("无法更新所选来源。", true);
        else if (action == "rescan")
            Publish("已安排重新扫描。");
        else if (action == "remove")
            Publish("已移除来源，原文件仍保留。");
    }

    public void RefreshScanCache()
    {
        Catalog.RefreshScanCache();
        Publish("已安排刷新来源扫描缓存。");
    }

    public void ClearDiagnostics() => diagnostics.Clear();

    public void Publish(string message, bool error = false)
    {
        if (error)
            Record(message);
        Notice?.Invoke(message, error);
    }

    private void Record(string message)
    {
        if (diagnostics.Count == 40)
            diagnostics.Dequeue();
        diagnostics.Enqueue($"{DateTime.Now:HH:mm:ss}  {message}");
    }

    private string? Write(AppSettings snapshot)
    {
        try
        {
            store!.Save(snapshot);
            return null;
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            return error is InvalidOperationException ? error.Message : "无法保存设置，本次改动仍有效。";
        }
    }

    private static bool IsSettingsError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException;

    public void Dispose()
    {
        Playback.SettingsChanged -= SaveSettings;
        Catalog.SettingsChanged -= SaveSettings;
        string? error = writing?.GetAwaiter().GetResult();
        if (pending is AppSettings snapshot)
            error = Write(snapshot);
        if (error is not null)
            System.Diagnostics.Trace.TraceWarning(error);
    }
}
