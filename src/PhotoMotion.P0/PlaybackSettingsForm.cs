namespace PhotoMotion.P0;

internal sealed class PlaybackSettingsForm : Form
{
    private readonly DisplayPlayback playback;
    private readonly SourceCatalog catalog;
    private readonly Action refreshDesktop;
    private readonly Func<string?> desktopIssue;
    private readonly SettingsStore? store;
    private readonly ComboBox screen = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox mode = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox enabled = new() { Text = "在此显示器播放", AutoSize = true };
    private readonly CheckBox allSources = new() { Text = "使用全部启用的目录", AutoSize = true };
    private readonly CheckedListBox folders = new() { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
    private readonly Label status = new() { AutoSize = true, Text = "请先选择显示器。" };
    private readonly Label storageStatus = new() { AutoSize = true };
    private readonly Label nowPlaying = new() { AutoEllipsis = true, Dock = DockStyle.Fill, Height = 24 };
    private readonly Button pause = new() { Text = "暂停", AutoSize = true };
    private readonly ComboBox duration = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 82 };
    private readonly CheckBox shuffle = new() { Text = "随机播放", AutoSize = true };
    private readonly CheckBox fullscreen = new() { Text = "全屏时暂停", AutoSize = true };
    private readonly CheckBox startup = new() { Text = "开机启动", AutoSize = true };
    private readonly Button apply = new() { Text = "应用到此屏", AutoSize = true };
    private readonly Button playOnly = new() { Text = "仅在此屏播放", AutoSize = true };
    private readonly ContextMenuStrip trayMenu = new();
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem trayPause;
    private DisplayInfo[] currentDisplays = [];
    private SourceOption[] currentSources = [];
    private bool updating;
    private bool fillingFolders;

    public PlaybackSettingsForm(DisplayPlayback playback, SourceCatalog catalog, Action refreshDesktop,
        Func<string?> desktopIssue, SettingsStore? store, Icon icon)
    {
        this.playback = playback;
        this.catalog = catalog;
        this.refreshDesktop = refreshDesktop;
        this.desktopIssue = desktopIssue;
        this.store = store;

        Text = "PhotoMotion 播放设置";
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(700, 560);
        MinimumSize = new Size(595, 525);
        screen.AccessibleName = "显示器";
        mode.AccessibleName = "播放模式";
        folders.AccessibleName = "可用于此显示器的图片目录";
        duration.AccessibleName = "换图间隔";

        mode.Items.AddRange(["各屏同步", "各屏独立"]);
        duration.Items.AddRange(["3 秒", "4 秒"]);
        duration.SelectedIndex = playback.Duration == 3 ? 0 : 1;
        shuffle.Checked = catalog.Shuffle;
        fullscreen.Checked = playback.PauseOnFullscreen;
        startup.Enabled = store is not null;
        try
        {
            startup.Checked = startup.Enabled && WindowsStartup.IsEnabled();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            startup.Enabled = false;
            storageStatus.Text = "无法读取开机启动状态。";
        }
        if (store is { Status.Length: > 0 })
            storageStatus.Text = store.Status;

        var addFolder = new Button { Text = "添加图片目录…", AutoSize = true };
        var toggleFolder = new Button { Text = "启停所选目录", AutoSize = true };
        var removeFolder = new Button { Text = "移除所选目录", AutoSize = true };
        var rescanFolder = new Button { Text = "重扫所选目录", AutoSize = true };
        var sourceActions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        sourceActions.Controls.AddRange([addFolder, toggleFolder, rescanFolder, removeFolder]);
        var enableAll = new Button { Text = "启用所有屏幕", AutoSize = true };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        actions.Controls.AddRange([apply, playOnly, enableAll]);
        var previous = new Button { Text = "上一张", AutoSize = true };
        var next = new Button { Text = "下一张", AutoSize = true };
        var playbackControls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        playbackControls.Controls.AddRange([previous, pause, next]);
        var preferences = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        preferences.Controls.AddRange([
            new Label { Text = "换图间隔", AutoSize = true, Margin = new Padding(3, 7, 3, 3) },
            duration, shuffle, fullscreen, startup
        ]);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 14, Dock = DockStyle.Fill, Padding = new Padding(16)
        };
        for (int i = 0; i < 14; i++)
            layout.RowStyles.Add(i == 6 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));

        layout.Controls.Add(new Label { Text = "显示器", AutoSize = true }, 0, 0);
        layout.Controls.Add(screen, 0, 1);
        layout.Controls.Add(new Label { Text = "播放模式", AutoSize = true }, 0, 2);
        layout.Controls.Add(mode, 0, 3);
        layout.Controls.Add(enabled, 0, 4);
        layout.Controls.Add(allSources, 0, 5);
        layout.Controls.Add(folders, 0, 6);
        layout.Controls.Add(sourceActions, 0, 7);
        layout.Controls.Add(actions, 0, 8);
        layout.Controls.Add(nowPlaying, 0, 9);
        layout.Controls.Add(playbackControls, 0, 10);
        layout.Controls.Add(preferences, 0, 11);
        layout.Controls.Add(status, 0, 12);
        layout.Controls.Add(storageStatus, 0, 13);
        Controls.Add(layout);

        screen.SelectedIndexChanged += (_, _) =>
        {
            if (!updating)
                LoadSelection();
        };
        mode.SelectedIndexChanged += (_, _) =>
        {
            if (!updating && mode.SelectedIndex >= 0)
            {
                playback.SelectMode(mode.SelectedIndex == 1);
                refreshDesktop();
                status.Text = mode.SelectedIndex == 1 ? "已切换到各屏独立播放。" : "已切换到各屏同步播放。";
            }
        };
        folders.ItemCheck += (_, eventArgs) =>
        {
            if (!fillingFolders && allSources.Checked)
                eventArgs.NewValue = eventArgs.CurrentValue;
        };
        addFolder.Click += (_, _) => AddFolder();
        toggleFolder.Click += (_, _) => SourceAction("toggle");
        rescanFolder.Click += (_, _) => SourceAction("rescan");
        removeFolder.Click += (_, _) => SourceAction("remove");
        previous.Click += (_, _) => playback.Navigate(-1);
        next.Click += (_, _) => playback.Navigate(1);
        pause.Click += (_, _) => TogglePause();
        duration.SelectedIndexChanged += (_, _) => playback.SetDuration(duration.SelectedIndex == 0 ? 3 : 4);
        shuffle.CheckedChanged += (_, _) => catalog.SetShuffle(shuffle.Checked);
        fullscreen.CheckedChanged += (_, _) => playback.SetPauseOnFullscreen(fullscreen.Checked);
        startup.CheckedChanged += (_, _) => SetWindowsStartup();
        apply.Click += (_, _) => Apply(false);
        playOnly.Click += (_, _) => Apply(true);
        enableAll.Click += (_, _) =>
        {
            playback.EnableAllDisplays();
            refreshDesktop();
            LoadSelection();
            status.Text = "已启用所有显示器。";
        };

        trayMenu.Items.Add("打开播放设置", null, (_, _) => Open());
        trayPause = new ToolStripMenuItem("暂停", null, (_, _) => TogglePause());
        trayMenu.Items.Add(trayPause);
        trayMenu.Items.Add("上一张", null, (_, _) => playback.Navigate(-1));
        trayMenu.Items.Add("下一张", null, (_, _) => playback.Navigate(1));
        trayMenu.Items.Add("退出 PhotoMotion", null, (_, _) => Application.ExitThread());
        tray = new NotifyIcon
        {
            Icon = icon, Text = "PhotoMotion", ContextMenuStrip = trayMenu, Visible = true
        };
        tray.DoubleClick += (_, _) => Open();

        catalog.SettingsChanged += SaveSettings;
        playback.SettingsChanged += SaveSettings;
        RefreshChoices();
        LoadSelection();
        RefreshPlaybackStatus();
    }

    public void RefreshChoices()
    {
        DisplayInfo[] displays = playback.Displays.ToArray();
        SourceOption[] sources = catalog.GetSources();
        bool changedDisplays = !currentDisplays.SequenceEqual(displays);
        bool changedSources = !currentSources.SequenceEqual(sources);

        if (changedDisplays)
        {
            string? selectedId = (screen.SelectedItem as ScreenOption)?.Display.Id;
            currentDisplays = displays;
            currentSources = sources;
            updating = true;
            try
            {
                screen.Items.Clear();
                for (int i = 0; i < displays.Length; i++)
                    screen.Items.Add(new ScreenOption(i + 1, displays[i]));
                if (displays.Length > 0)
                {
                    int index = Array.FindIndex(displays, display => display.Id == selectedId);
                    screen.SelectedIndex = Math.Max(0, index);
                }
            }
            finally
            {
                updating = false;
            }
            LoadSelection();
        }
        else if (changedSources)
        {
            int[]? selection = allSources.Checked ? null : CheckedSources();
            currentSources = sources;
            PopulateFolders(selection);
        }
    }

    private void LoadSelection()
    {
        updating = true;
        try
        {
            var selected = screen.SelectedItem as ScreenOption;
            bool hasScreen = selected is not null;
            mode.SelectedIndex = playback.IsIndependent ? 1 : 0;
            int[]? assigned = selected is null ? null : playback.AssignedSources(selected.Display.Id);
            enabled.Checked = selected is not null && playback.IsEnabled(selected.Display.Id);
            allSources.Checked = assigned is null;
            enabled.Enabled = allSources.Enabled = apply.Enabled = playOnly.Enabled = hasScreen;
            PopulateFolders(assigned);
        }
        finally
        {
            updating = false;
        }
    }

    private void PopulateFolders(int[]? selectedIds)
    {
        int? focused = folders.SelectedItem is SourceOption selected ? selected.Id : null;
        fillingFolders = true;
        folders.BeginUpdate();
        try
        {
            folders.Items.Clear();
            for (int i = 0; i < currentSources.Length; i++)
            {
                SourceOption source = currentSources[i];
                folders.Items.Add(source, selectedIds is null || selectedIds.Contains(source.Id));
                if (source.Id == focused)
                    folders.SelectedIndex = i;
            }
        }
        finally
        {
            folders.EndUpdate();
            fillingFolders = false;
        }
    }

    private int[] CheckedSources() => folders.CheckedItems.Cast<SourceOption>().Select(source => source.Id).ToArray();

    private void AddFolder()
    {
        using var chooser = new FolderBrowserDialog { Description = "选择一个图片目录" };
        if (chooser.ShowDialog(this) != DialogResult.OK)
            return;

        bool added = catalog.Add(chooser.SelectedPath);
        RefreshChoices();
        status.Text = added ? "目录列表已更新。" : "目录已存在或路径无效。";
    }

    private void SourceAction(string action)
    {
        if (folders.SelectedItem is not SourceOption source)
        {
            status.Text = "请在列表中选中一个目录。";
            return;
        }
        string command = action == "toggle" ? source.Enabled ? "disable" : "enable" : action;
        if (!catalog.ChangeSource(source.Id, command))
        {
            status.Text = command == "rescan" && !source.Enabled ? "请先启用此目录。" : "所选目录已不存在。";
            return;
        }
        RefreshChoices();
        status.Text = command switch
        {
            "remove" => "已移除来源，原图仍在原目录。",
            "rescan" => "已安排重新扫描。",
            "disable" => "已停用所选目录。",
            _ => "已启用所选目录。"
        };
    }

    public void RefreshPlaybackStatus()
    {
        string label = playback.IsUserPaused ? "继续" : "暂停";
        pause.Text = trayPause.Text = label;
        string state = playback.IsUserPaused ? "已暂停" : playback.IsFullscreenPaused ? "全屏暂停" : "播放中";
        string? photo = screen.SelectedItem is ScreenOption selected
            ? playback.VisiblePlayer(selected.Display.Id)?.CurrentName
            : null;
        nowPlaying.Text = desktopIssue() ?? playback.StartupIssue ??
            (photo is null ? "此屏暂无播放画面" : $"{state}  ·  {photo}");
    }

    private void TogglePause()
    {
        playback.TogglePause();
        RefreshPlaybackStatus();
    }

    public void SaveSettings()
    {
        if (store is null)
            return;
        try
        {
            store.Save(playback.CaptureSettings(startup.Checked));
            storageStatus.Text = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            storageStatus.Text = ex is InvalidOperationException ? ex.Message : "无法保存设置，本次改动仍有效。";
        }
    }

    private void SetWindowsStartup()
    {
        if (updating)
            return;
        try
        {
            WindowsStartup.SetEnabled(startup.Checked);
            SaveSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.SecurityException)
        {
            updating = true;
            startup.Checked = !startup.Checked;
            updating = false;
            storageStatus.Text = ex is InvalidOperationException ? ex.Message : "无法更改开机启动设置。";
        }
    }

    private void Apply(bool only)
    {
        if (screen.SelectedItem is not ScreenOption selected)
            return;

        int[]? sources = allSources.Checked ? null : CheckedSources();
        if ((only || enabled.Checked) && (sources is { Length: 0 } || currentSources.Length == 0))
        {
            status.Text = "请选择至少一个图片目录。";
            return;
        }

        playback.ConfigureDisplay(selected.Display.Id, sources, enabled.Checked, only);
        if (sources is not null && (enabled.Checked || only))
            playback.SelectMode(true);
        refreshDesktop();
        LoadSelection();
        status.Text = only ? $"仅在显示器 {selected.Number} 播放。" : $"已应用到显示器 {selected.Number}。";
    }

    private void Open()
    {
        RefreshChoices();
        LoadSelection();
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.CloseReason == CloseReason.UserClosing && !e.Cancel)
        {
            e.Cancel = true;
            Hide();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            catalog.SettingsChanged -= SaveSettings;
            playback.SettingsChanged -= SaveSettings;
            tray?.Dispose();
            trayMenu.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed record ScreenOption(int Number, DisplayInfo Display)
    {
        public override string ToString()
        {
            Rectangle bounds = Display.Bounds;
            return $"{Number}. {Display.DeviceName}  ·  {bounds.Width} × {bounds.Height}  ·  ({bounds.X}, {bounds.Y})";
        }
    }
}
