namespace PhotoMotion.P0;

internal sealed class PlaybackSettingsForm : Form
{
    private readonly DisplayPlayback playback;
    private readonly SourceCatalog catalog;
    private readonly Action refreshDesktop;
    private readonly Action repaintDesktop;
    private readonly Func<string?> desktopIssue;
    private readonly SettingsStore? store;

    private readonly ListView screens = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
        HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable, AccessibleName = "显示器"
    };
    private readonly TabControl pages = new() { Dock = DockStyle.Fill, AccessibleName = "设置分类" };
    private readonly TabPage displayPage = new("显示器");
    private readonly TabPage libraryPage = new("图片目录");
    private readonly TabPage playbackPage = new("播放");
    private readonly Label screenInfo = new() { AutoSize = true };
    private readonly CheckBox enabled = new() { Text = "在此屏播放", AutoSize = true };
    private readonly Button playOnly = new() { Text = "仅在此屏播放", AutoSize = true };
    private readonly CheckBox motion = new() { Text = "启用运镜", AutoSize = true };
    private readonly ComboBox staticLayout = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 174, AccessibleName = "静态图片显示方式"
    };
    private readonly Label intervalSummary = new() { AutoSize = true };
    private readonly Button editScreenInterval = new() { Text = "修改间隔…", AutoSize = true };
    private readonly CheckBox allSources = new() { Text = "使用全部启用目录", AutoSize = true };
    private readonly CheckedListBox assignedFolders = new()
    {
        Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, HorizontalScrollbar = true,
        AccessibleName = "此屏使用的目录"
    };
    private readonly Button applySources = new() { Text = "应用目录", AutoSize = true };

    private readonly ListBox library = new()
    {
        Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, AccessibleName = "图片目录"
    };
    private readonly Button toggleFolder = new() { Text = "停用", AutoSize = true };
    private readonly Button rescanFolder = new() { Text = "重新扫描", AutoSize = true };
    private readonly Button removeFolder = new() { Text = "移除目录", AutoSize = true };

    private readonly RadioButton syncMode = new() { Text = "各屏同步", AutoSize = true };
    private readonly RadioButton independentMode = new() { Text = "各屏独立", AutoSize = true };
    private readonly ComboBox intervalTarget = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 165, AccessibleName = "间隔适用的分辨率"
    };
    private readonly NumericUpDown intervalAmount = new() { Width = 77, ThousandsSeparator = true, AccessibleName = "换图间隔" };
    private readonly ComboBox intervalUnit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 65, AccessibleName = "间隔单位" };
    private readonly Button resetInterval = new() { Text = "使用默认", AutoSize = true };
    private readonly CheckBox shuffle = new() { Text = "随机播放", AutoSize = true };
    private readonly CheckBox fullscreen = new() { Text = "全屏时暂停", AutoSize = true };
    private readonly CheckBox startup = new() { Text = "开机启动", AutoSize = true };

    private readonly Label nowPlaying = new() { AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button pause = new() { Text = "暂停", AutoSize = true };
    private readonly ToolStripStatusLabel status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel storageStatus = new();
    private readonly ContextMenuStrip trayMenu = new();
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem trayPause;
    private DisplayInfo[] currentDisplays = [];
    private SourceOption[] currentSources = [];
    private bool updating;
    private bool updatingInterval;
    private bool intervalInMinutes;

    private ScreenOption? SelectedScreen => screens.Items.Cast<ListViewItem>().FirstOrDefault(item => item.Selected)?.Tag as ScreenOption;
    private Size? SelectedResolution => (intervalTarget.SelectedItem as IntervalTarget)?.Resolution;

    public PlaybackSettingsForm(DisplayPlayback playback, SourceCatalog catalog, Action refreshDesktop,
        Action repaintDesktop, Func<string?> desktopIssue, SettingsStore? store, Icon icon)
    {
        this.playback = playback;
        this.catalog = catalog;
        this.refreshDesktop = refreshDesktop;
        this.repaintDesktop = repaintDesktop;
        this.desktopIssue = desktopIssue;
        this.store = store;

        Text = "PhotoMotion Wallpaper";
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(920, 590);
        MinimumSize = new Size(800, 490);

        screens.Columns.Add("显示器");
        screens.Columns.Add("分辨率");
        screens.Columns.Add("状态");

        staticLayout.Items.AddRange(["自动", "居中（小图不放大）", "适应（显示全图）", "铺满（等比裁剪）", "拉伸"]);
        intervalUnit.Items.AddRange(["秒", "分钟"]);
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

        var previous = new Button { Text = "上一张", AutoSize = true };
        var next = new Button { Text = "下一张", AutoSize = true };
        var enableAll = new Button { Text = "启用所有屏幕", AutoSize = true };
        var addFolder = new Button { Text = "添加目录…", AutoSize = true };
        var saveInterval = new Button { Text = "保存间隔", AutoSize = true };
        BuildLayout(previous, next, enableAll, addFolder, saveInterval);

        screens.SizeChanged += (_, _) => ResizeScreenColumns();
        ResizeScreenColumns();
        screens.SelectedIndexChanged += (_, _) =>
        {
            if (!updating)
                LoadSelection();
        };
        enabled.CheckedChanged += (_, _) =>
        {
            if (!updating)
                ChangeDisplayPlayback(only: false);
        };
        playOnly.Click += (_, _) => ChangeDisplayPlayback(only: true);
        enableAll.Click += (_, _) =>
        {
            playback.EnableAllDisplays();
            RefreshAfterDisplayChange();
            status.Text = "已启用所有显示器。";
        };
        motion.CheckedChanged += (_, _) => SaveAppearance();
        staticLayout.SelectedIndexChanged += (_, _) => SaveAppearance();
        allSources.CheckedChanged += (_, _) => assignedFolders.Enabled = SelectedScreen is not null && !allSources.Checked;
        applySources.Click += (_, _) => ApplySources();
        editScreenInterval.Click += (_, _) => OpenScreenInterval();

        library.SelectedIndexChanged += (_, _) => RefreshLibraryActions();
        addFolder.Click += (_, _) => AddFolder();
        toggleFolder.Click += (_, _) => SourceAction(library.SelectedItem is SourceOption { Enabled: true } ? "disable" : "enable");
        rescanFolder.Click += (_, _) => SourceAction("rescan");
        removeFolder.Click += (_, _) => SourceAction("remove");

        previous.Click += (_, _) => playback.Navigate(-1);
        next.Click += (_, _) => playback.Navigate(1);
        pause.Click += (_, _) => TogglePause();
        syncMode.CheckedChanged += (_, _) =>
        {
            if (syncMode.Checked)
                ChangeMode(false);
        };
        independentMode.CheckedChanged += (_, _) =>
        {
            if (independentMode.Checked)
                ChangeMode(true);
        };
        intervalTarget.SelectedIndexChanged += (_, _) =>
        {
            if (!updatingInterval)
                LoadInterval();
        };
        intervalUnit.SelectedIndexChanged += (_, _) =>
        {
            if (!updatingInterval && intervalUnit.SelectedIndex >= 0)
            {
                PlaybackInterval current = PlaybackInterval.FromAmount(intervalAmount.Value, intervalInMinutes);
                SetIntervalControls(current with { UseMinutes = intervalUnit.SelectedIndex == 1 });
            }
        };
        saveInterval.Click += (_, _) => SaveInterval();
        resetInterval.Click += (_, _) =>
        {
            if (SelectedResolution is Size resolution)
            {
                playback.ClearInterval(resolution);
                RefreshIntervalTargets();
                RefreshIntervalSummary();
                status.Text = "此分辨率已恢复使用默认间隔。";
            }
        };
        shuffle.CheckedChanged += (_, _) => catalog.SetShuffle(shuffle.Checked);
        fullscreen.CheckedChanged += (_, _) => playback.SetPauseOnFullscreen(fullscreen.Checked);
        startup.CheckedChanged += (_, _) => SetWindowsStartup();

        trayMenu.Items.Add("打开播放设置", null, (_, _) => Open());
        trayPause = new ToolStripMenuItem("暂停", null, (_, _) => TogglePause());
        trayMenu.Items.Add(trayPause);
        trayMenu.Items.Add("上一张", null, (_, _) => playback.Navigate(-1));
        trayMenu.Items.Add("下一张", null, (_, _) => playback.Navigate(1));
        trayMenu.Items.Add("退出 PhotoMotion", null, (_, _) => Application.ExitThread());
        tray = new NotifyIcon { Icon = icon, Text = "PhotoMotion", ContextMenuStrip = trayMenu, Visible = true };
        tray.DoubleClick += (_, _) => Open();

        catalog.SettingsChanged += SaveSettings;
        playback.SettingsChanged += SaveSettings;
        RefreshChoices();
        RefreshLibraryActions();
        if (intervalTarget.Items.Count == 0)
            RefreshIntervalTargets();
        LoadSelection();
        if (currentSources.Length == 0)
            pages.SelectedTab = libraryPage;
    }

    private void BuildLayout(Button previous, Button next, Button enableAll, Button addFolder, Button saveInterval)
    {
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(nowPlaying, 0, 0);
        header.Controls.Add(Row(previous, pause, next), 1, 0);

        var display = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(10) };
        display.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        display.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        display.Controls.Add(Stack(0, screens, Row(enableAll)), 0, 0);
        display.Controls.Add(Stack(3, screenInfo,
            Section("播放", Stack(-1, Row(enabled, playOnly), Row(intervalSummary, editScreenInterval))),
            Section("画面", Stack(-1, Row(motion, staticLayout))),
            Section("图片来源", Stack(1, Row(allSources, applySources), assignedFolders), expand: true)), 1, 0);

        TableLayoutPanel folders = Stack(1, Row(addFolder, toggleFolder, rescanFolder, removeFolder), library);
        folders.Padding = new Padding(10);
        TableLayoutPanel preferences = Stack(-1,
            Section("多屏播放", Stack(-1, Row(syncMode, independentMode))),
            Section("换图间隔", Stack(-1,
                Row(FieldLabel("适用范围"), intervalTarget),
                Row(FieldLabel("间隔时间"), intervalAmount, intervalUnit, saveInterval, resetInterval))),
            Section("播放与系统", Stack(-1, Row(shuffle, fullscreen, startup))));
        preferences.Padding = new Padding(10);
        displayPage.Controls.Add(display);
        libraryPage.Controls.Add(folders);
        playbackPage.Controls.Add(preferences);
        pages.TabPages.AddRange([displayPage, libraryPage, playbackPage]);

        var footer = new StatusStrip { SizingGrip = false, Dock = DockStyle.Fill };
        footer.Items.AddRange([status, storageStatus]);
        TableLayoutPanel root = Stack(1, header, pages, footer);
        root.Padding = new Padding(12, 8, 12, 6);
        Controls.Add(root);
    }

    private static TableLayoutPanel Stack(int fillRow, params Control[] controls)
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = controls.Length };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < controls.Length; i++)
        {
            layout.RowStyles.Add(i == fillRow ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(controls[i], 0, i);
        }
        return layout;
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        row.Controls.AddRange(controls);
        return row;
    }

    private static GroupBox Section(string title, TableLayoutPanel content, bool expand = false)
    {
        var section = new GroupBox
        {
            Dock = DockStyle.Fill, Text = title, AutoSize = !expand,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8)
        };
        content.AutoSize = !expand;
        section.Controls.Add(content);
        return section;
    }

    private static Label FieldLabel(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 7, 8, 3) };

    private void ResizeScreenColumns()
    {
        int width = Math.Max(0, screens.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);
        screens.Columns[0].Width = width * 36 / 100;
        screens.Columns[1].Width = width * 40 / 100;
        screens.Columns[2].Width = width - screens.Columns[0].Width - screens.Columns[1].Width;
    }

    public void RefreshChoices()
    {
        DisplayInfo[] displays = playback.Displays.ToArray();
        SourceOption[] sources = catalog.GetSources();
        bool changedDisplays = !currentDisplays.SequenceEqual(displays);
        bool changedSources = !currentSources.SequenceEqual(sources);
        if (changedSources)
        {
            currentSources = sources;
            PopulateLibrary();
        }

        if (changedDisplays)
        {
            string? selectedId = SelectedScreen?.Display.Id;
            currentDisplays = displays;
            updating = true;
            screens.BeginUpdate();
            try
            {
                screens.Items.Clear();
                for (int i = 0; i < displays.Length; i++)
                {
                    var screen = new ScreenOption(i + 1, displays[i]);
                    var item = new ListViewItem(screen.Title) { Tag = screen };
                    item.SubItems.Add(screen.Resolution);
                    item.SubItems.Add(ScreenState(screen));
                    screens.Items.Add(item);
                }
                if (displays.Length > 0)
                {
                    int index = Array.FindIndex(displays, display =>
                        StringComparer.OrdinalIgnoreCase.Equals(display.Id, selectedId));
                    ListViewItem item = screens.Items[Math.Max(0, index)];
                    item.Selected = true;
                    item.Focused = true;
                }
            }
            finally
            {
                screens.EndUpdate();
                updating = false;
            }
            LoadSelection();
            RefreshIntervalTargets();
        }
        else if (changedSources)
        {
            PopulateAssignedFolders(allSources.Checked ? null : CheckedSources());
        }
    }

    private void LoadSelection()
    {
        updating = true;
        try
        {
            ScreenOption? selected = SelectedScreen;
            bool hasScreen = selected is not null;
            screenInfo.Text = selected is not null ? $"{selected.Title}   ·   {selected.Resolution}" :
                currentDisplays.Length == 0 ? "未检测到显示器。" : "请选择显示器。";
            enabled.Enabled = motion.Enabled = playOnly.Enabled = editScreenInterval.Enabled = hasScreen;
            allSources.Enabled = applySources.Enabled = hasScreen;
            enabled.Checked = selected is not null && playback.IsEnabled(selected.Display.Id);
            syncMode.Checked = !playback.IsIndependent;
            independentMode.Checked = playback.IsIndependent;
            int[]? assigned = selected is null ? null : playback.AssignedSources(selected.Display.Id);
            allSources.Checked = assigned is null;
            assignedFolders.Enabled = hasScreen && !allSources.Checked;
            DisplayAppearance appearance = selected is null ? DisplayAppearance.Default : playback.GetAppearance(selected.Display.Id);
            motion.Checked = appearance.MotionEnabled;
            staticLayout.SelectedIndex = (int)appearance.StaticLayout;
            staticLayout.Enabled = hasScreen && !motion.Checked;
            PopulateAssignedFolders(assigned);
        }
        finally
        {
            updating = false;
        }
        RefreshIntervalSummary();
        RefreshPlaybackStatus();
    }

    private void SaveAppearance()
    {
        if (updating || SelectedScreen is not ScreenOption selected || staticLayout.SelectedIndex < 0)
            return;

        staticLayout.Enabled = !motion.Checked;
        playback.SetAppearance(selected.Display.Id, new DisplayAppearance(motion.Checked, (WallpaperLayout)staticLayout.SelectedIndex));
        repaintDesktop();
    }

    private void ChangeDisplayPlayback(bool only)
    {
        if (SelectedScreen is not ScreenOption selected)
            return;

        playback.SetDisplayEnabled(selected.Display.Id, only || enabled.Checked, only);
        RefreshAfterDisplayChange();
        status.Text = only ? $"仅在{selected.Title}播放。" : "";
    }

    private void RefreshAfterDisplayChange()
    {
        updating = true;
        try
        {
            enabled.Checked = SelectedScreen is ScreenOption selected && playback.IsEnabled(selected.Display.Id);
        }
        finally
        {
            updating = false;
        }
        refreshDesktop();
        foreach (ListViewItem item in screens.Items)
        {
            if (item.Tag is ScreenOption screen)
                item.SubItems[2].Text = ScreenState(screen);
        }
        RefreshPlaybackStatus();
    }

    private string ScreenState(ScreenOption screen) => playback.IsEnabled(screen.Display.Id) ? "已启用" : "已关闭";

    private void ChangeMode(bool independent)
    {
        if (updating)
            return;
        playback.SelectMode(independent);
        refreshDesktop();
        RefreshIntervalSummary();
        RefreshPlaybackStatus();
    }

    private int[] CheckedSources() => assignedFolders.CheckedItems.Cast<SourceOption>().Select(source => source.Id).ToArray();

    private void PopulateAssignedFolders(int[]? assigned)
    {
        int? focused = assignedFolders.SelectedItem is SourceOption selected ? selected.Id : null;
        assignedFolders.BeginUpdate();
        try
        {
            assignedFolders.Items.Clear();
            foreach (SourceOption source in currentSources)
            {
                int index = assignedFolders.Items.Add(source, assigned is null || assigned.Contains(source.Id));
                if (source.Id == focused)
                    assignedFolders.SelectedIndex = index;
            }
        }
        finally
        {
            assignedFolders.EndUpdate();
        }
    }

    private void ApplySources()
    {
        if (SelectedScreen is not ScreenOption selected)
            return;
        int[]? assigned = allSources.Checked ? null : CheckedSources();
        if (assigned is { Length: 0 } && playback.IsEnabled(selected.Display.Id))
        {
            status.Text = "请至少勾选一个目录。";
            return;
        }
        bool wasIndependent = playback.IsIndependent;
        playback.SetDisplaySources(selected.Display.Id, assigned);
        refreshDesktop();
        LoadSelection();
        status.Text = !wasIndependent && playback.IsIndependent
            ? "目录已应用，已切换到各屏独立播放。"
            : $"已更新{selected.Title}的目录。";
    }

    private void PopulateLibrary()
    {
        int? focused = library.SelectedItem is SourceOption selected ? selected.Id : null;
        library.BeginUpdate();
        try
        {
            library.Items.Clear();
            foreach (SourceOption source in currentSources)
            {
                int index = library.Items.Add(source);
                if (source.Id == focused)
                    library.SelectedIndex = index;
            }
        }
        finally
        {
            library.EndUpdate();
        }
        RefreshLibraryActions();
    }

    private void RefreshLibraryActions()
    {
        bool selected = library.SelectedItem is SourceOption;
        toggleFolder.Enabled = removeFolder.Enabled = selected;
        rescanFolder.Enabled = library.SelectedItem is SourceOption { Enabled: true };
        toggleFolder.Text = library.SelectedItem is SourceOption { Enabled: false } ? "启用" : "停用";
    }

    private void AddFolder()
    {
        using var chooser = new FolderBrowserDialog { Description = "选择一个图片目录" };
        if (chooser.ShowDialog(this) != DialogResult.OK)
            return;

        bool added = catalog.Add(chooser.SelectedPath);
        RefreshChoices();
        status.Text = added ? "目录已添加。" : "目录已存在或路径无效。";
    }

    private void SourceAction(string command)
    {
        if (library.SelectedItem is not SourceOption source)
            return;
        if (!catalog.ChangeSource(source.Id, command))
        {
            status.Text = "无法更新所选目录。";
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

    private void OpenScreenInterval()
    {
        if (SelectedScreen is not ScreenOption selected)
            return;
        intervalTarget.SelectedItem = new IntervalTarget(playback.IsIndependent ? selected.Display.Bounds.Size : null);
        pages.SelectedTab = playbackPage;
        intervalAmount.Focus();
    }

    private void RefreshIntervalSummary()
    {
        intervalSummary.Text = SelectedScreen is ScreenOption selected
            ? FormatInterval(playback.IsIndependent ? playback.ResolutionInterval(selected.Display.Bounds.Size) : null)
            : "";
    }

    private string FormatInterval(PlaybackInterval? custom)
    {
        PlaybackInterval interval = custom ?? playback.DefaultInterval;
        string scope = custom.HasValue ? "分辨率间隔" : playback.IsIndependent ? "默认间隔" : "同步间隔";
        string unit = interval.UseMinutes ? "分钟" : "秒";
        return $"{scope}  {interval.Amount:0.###} {unit}";
    }

    private void RefreshIntervalTargets()
    {
        Size? selected = SelectedResolution;
        Size[] resolutions = currentDisplays.Select(display => display.Bounds.Size)
            .Concat(playback.IntervalResolutions).Distinct()
            .OrderBy(size => size.Width).ThenBy(size => size.Height).ToArray();
        updatingInterval = true;
        try
        {
            intervalTarget.Items.Clear();
            intervalTarget.Items.Add(new IntervalTarget(null));
            foreach (Size resolution in resolutions)
                intervalTarget.Items.Add(new IntervalTarget(resolution));
            intervalTarget.SelectedIndex = selected is Size size ? Array.IndexOf(resolutions, size) + 1 : 0;
        }
        finally
        {
            updatingInterval = false;
        }
        LoadInterval();
    }

    private void LoadInterval()
    {
        PlaybackInterval? custom = SelectedResolution is Size size ? playback.ResolutionInterval(size) : null;
        resetInterval.Enabled = custom.HasValue;
        SetIntervalControls(custom ?? playback.DefaultInterval);
    }

    private void SetIntervalControls(PlaybackInterval interval)
    {
        updatingInterval = true;
        try
        {
            intervalInMinutes = interval.UseMinutes;
            intervalUnit.SelectedIndex = intervalInMinutes ? 1 : 0;
            intervalAmount.DecimalPlaces = intervalInMinutes ? 3 : 0;
            intervalAmount.Minimum = new PlaybackInterval(PlaybackInterval.MinimumSeconds, intervalInMinutes).Amount;
            intervalAmount.Maximum = new PlaybackInterval(PlaybackInterval.MaximumSeconds, intervalInMinutes).Amount;
            intervalAmount.Increment = intervalInMinutes ? 0.1m : 1m;
            intervalAmount.Value = interval.Amount;
        }
        finally
        {
            updatingInterval = false;
        }
    }

    private void SaveInterval()
    {
        Size? resolution = SelectedResolution;
        playback.SetInterval(resolution, PlaybackInterval.FromAmount(intervalAmount.Value, intervalInMinutes));
        LoadInterval();
        RefreshIntervalSummary();
        status.Text = resolution is null ? "默认换图间隔已更新。" : "已保存此分辨率的间隔，独立播放时生效。";
    }

    public void RefreshPlaybackStatus()
    {
        string label = playback.IsUserPaused ? "继续" : "暂停";
        pause.Text = trayPause.Text = label;
        string state = playback.IsUserPaused ? "已暂停" : playback.IsFullscreenPaused ? "全屏暂停" : "播放中";
        ScreenOption? selected = SelectedScreen;
        PhotoPlayback? player = selected is not null ? playback.VisiblePlayer(selected.Display.Id) : null;
        string? photo = player?.CurrentName;
        string details = player?.CurrentSize is Size size
            ? $"  ·  {size.Width} × {size.Height} {OrientationLabel(size)}" : "";
        string unavailable = selected is null ? screenInfo.Text :
            playback.IsEnabled(selected.Display.Id) ? "此屏暂无播放画面" : "此屏已关闭播放";
        nowPlaying.Text = desktopIssue() ?? playback.StartupIssue ??
            (photo is null ? unavailable : $"{state}  ·  {photo}{details}");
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

    private void Open()
    {
        RefreshChoices();
        RefreshPlaybackStatus();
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

    private static string OrientationLabel(Size size) =>
        size.Width > size.Height ? "横图" : size.Width < size.Height ? "竖图" : "方图";

    private sealed record IntervalTarget(Size? Resolution)
    {
        public override string ToString() => Resolution is Size size ? $"{size.Width} × {size.Height}" : "默认（含同步播放）";
    }

    private sealed record ScreenOption(int Number, DisplayInfo Display)
    {
        public string Title => $"显示器 {Number}";
        public string Resolution => $"{Display.Bounds.Width} × {Display.Bounds.Height}";
    }
}
