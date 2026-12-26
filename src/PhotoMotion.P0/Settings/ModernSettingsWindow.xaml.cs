using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WpfButton = System.Windows.Controls.Button;
using ToggleButton = System.Windows.Controls.Primitives.ToggleButton;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfGrid = System.Windows.Controls.Grid;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfMessageBox = System.Windows.MessageBox;
using WpfSelectionChangedEventArgs = System.Windows.Controls.SelectionChangedEventArgs;
using WpfScrollViewer = System.Windows.Controls.ScrollViewer;
using WpfScrollChangedEventArgs = System.Windows.Controls.ScrollChangedEventArgs;

namespace PhotoMotion.P0;

internal partial class ModernSettingsWindow : Window, ISettingsWindow
{
    private readonly SettingsService service;
    private readonly SettingsViewModel model;
    private readonly DispatcherTimer snackbarTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly DispatcherTimer sourceLayoutTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip trayMenu = new();
    private readonly ToolStripMenuItem trayWallpaper;
    private readonly ToolStripMenuItem trayPause;
    private readonly ToolStripMenuItem trayPrevious;
    private readonly ToolStripMenuItem trayNext;
    private bool updating = true;
    private bool exiting;
    private bool showedStartupNotice;
    private bool? compactLayout;
    private int sourceColumns = 1;
    private int requestedSourceColumns = 1;
    private long previewQuietUntil;
    private SourceRow[] sourceTiles = [];
    private double? pendingLibraryOffset;
    private bool intervalInMinutes;
    private string? diagnosticsText;

    internal SourceCoverCache SourceCovers { get; }
    private DisplayPlayback Playback => service.Playback;
    private IntervalTarget Target => IntervalScope.SelectedItem as IntervalTarget ?? IntervalTarget.Default;

    public ModernSettingsWindow(SettingsService service, Icon icon)
    {
        this.service = service;
        model = new SettingsViewModel(service);
        SourceCovers = new SourceCoverCache(service.Catalog);
        InitializeComponent();
        ApplyTheme();
        SourceInitialized += (_, _) =>
        {
            ApplyPreviewRendering();
            ApplyCaptionTheme();
            if (PresentationSource.FromVisual(this) is HwndSource source)
                source.AddHook(HandleLibraryWheel);
        };
        Gallery.BackRequested += CloseSourceGallery;
        DisplayMap.Selected += SelectDisplay;
        DisplayMap.SetDisplays([]);
        Loaded += (_, _) => LayoutBody();
        SizeChanged += (_, _) =>
        {
            DeferPreview();
            LayoutBody();
        };
        Body.SizeChanged += (_, _) => DisplayMap.MaxHeight = Math.Max(88, Body.ActualHeight * 0.58);
        ScreenPane.ScrollChanged += (_, e) =>
        {
            if (e.VerticalChange != 0)
                DeferPreview();
        };
        sourceLayoutTimer.Tick += (_, _) =>
        {
            sourceLayoutTimer.Stop();
            sourceColumns = requestedSourceColumns;
            RebuildSourceRows();
        };
        snackbarTimer.Tick += (_, _) =>
        {
            snackbarTimer.Stop();
            Snackbar.Visibility = Visibility.Collapsed;
        };
        service.Notice += ShowNotice;

        trayMenu.Items.Add("打开播放设置", null, (_, _) => ShowSettings());
        trayWallpaper = new ToolStripMenuItem(service.WallpaperToggleLabel, null, (_, _) =>
        {
            service.ToggleWallpaper();
            RefreshPlaybackStatus();
            DisplayMap.UpdateFrames(Playback, true);
        }) { Name = "ToggleWallpaper" };
        trayPause = new ToolStripMenuItem("暂停", null, (_, _) => ChangePause());
        trayPrevious = new ToolStripMenuItem("上一项", null, (_, _) => ChangeItem(-1));
        trayNext = new ToolStripMenuItem("下一项", null, (_, _) => ChangeItem(1));
        trayMenu.Items.AddRange([trayWallpaper, trayPause, trayPrevious, trayNext]);
        trayMenu.Items.Add("退出 PhotoMotion", null, (_, _) => System.Windows.Forms.Application.ExitThread());
        tray = new NotifyIcon { Icon = icon, Text = "PhotoMotion", ContextMenuStrip = trayMenu, Visible = true };
        tray.DoubleClick += (_, _) => ShowSettings();

        updating = false;
        RefreshControls();
        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(this);
    }

    public void ShowSettings()
    {
        RefreshChoices();
        RefreshPlaybackStatus();
        if (!IsVisible)
            Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        DisplayMap.UpdateFrames(Playback, true);
        if (!showedStartupNotice && service.StartupNotice is string notice)
        {
            showedStartupNotice = true;
            ShowNotice(notice, true);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!exiting)
        {
            CommitInterval();
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    private void LayoutBody()
    {
        bool smallHeader = ActualWidth < 600;
        WpfGrid.SetColumnSpan(HeaderInfo, smallHeader ? 2 : 1);
        WpfGrid.SetRow(HeaderActions, smallHeader ? 1 : 0);
        WpfGrid.SetColumn(HeaderActions, smallHeader ? 0 : 1);
        WpfGrid.SetColumnSpan(HeaderActions, smallHeader ? 2 : 1);
        HeaderActions.Margin = smallHeader ? new Thickness(0, 8, 0, 0) : new Thickness(0);

        bool compact = ActualWidth < 940;
        AdvancedScroller.MaxHeight = compact ? double.PositiveInfinity : Math.Clamp(ActualHeight - 430, 52, 180);
        if (compactLayout == compact)
            return;

        compactLayout = compact;
        CompactTabs.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        StatusBadge.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Body.ColumnDefinitions[0].Width = new GridLength(compact ? 1 : 2, GridUnitType.Star);
        Body.ColumnDefinitions[1].Width = new GridLength(compact ? 0 : 12);
        Body.ColumnDefinitions[2].Width = new GridLength(compact ? 0 : 3, GridUnitType.Star);
        WpfGrid.SetColumn(LibraryPane, compact ? 0 : 2);
        if (compact)
        {
            GlobalFooter.Child = null;
            GlobalHost.Child = GlobalCard;
        }
        else
        {
            GlobalHost.Child = null;
            GlobalFooter.Child = GlobalCard;
        }
        GlobalFooter.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        UpdateCompactPane();
        RefreshPlaybackStatus();
    }

    private void CompactTabChanged(object sender, RoutedEventArgs e)
    {
        if (compactLayout == true)
            UpdateCompactPane();
    }

    private void UpdateCompactPane()
    {
        bool compact = compactLayout == true;
        ScreenPane.Visibility = !compact || ScreenTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        LibraryPane.Visibility = !compact || LibraryTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        GlobalPane.Visibility = compact && GlobalTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private nint HandleLibraryWheel(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int mouseWheel = 0x020A;
        if (handled || message != mouseWheel)
            return 0;

        FrameworkElement viewport = Gallery.IsVisible ? Gallery.Scroller : Library;
        if (!viewport.IsVisible)
            return 0;

        int position = unchecked((int)lParam);
        var screen = new System.Windows.Point(unchecked((short)position), unchecked((short)(position >> 16)));
        System.Windows.Point point = viewport.PointFromScreen(screen);
        if (new Rect(viewport.RenderSize).Contains(point))
            handled = ScrollLibrary(unchecked((short)((long)wParam >> 16)));
        return 0;
    }

    private void ScrollLibraryWithWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) =>
        e.Handled = ScrollLibrary(e.Delta);

    private bool ScrollLibrary(int delta)
    {
        WpfScrollViewer? scroll = Gallery.IsVisible
            ? Gallery.Scroller
            : Library.Template.FindName("LibraryScroller", Library) as WpfScrollViewer;
        if (scroll is null || scroll.ScrollableHeight <= 0)
            return false;

        int lines = SystemInformation.MouseWheelScrollLines;
        if (lines != 0)
        {
            double step = lines < 0 ? scroll.ViewportHeight : lines * 16.0;
            double current = pendingLibraryOffset ?? scroll.VerticalOffset;
            double offset = Math.Clamp(current - delta / 120.0 * step, 0, scroll.ScrollableHeight);
            if (offset != current)
            {
                pendingLibraryOffset = offset;
                scroll.ScrollToVerticalOffset(offset);
            }
        }
        return true;
    }

    private void LibraryScrollChanged(object sender, WpfScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not WpfScrollViewer scroll)
            return;

        pendingLibraryOffset = null;
        if (e.VerticalChange != 0)
            DeferPreview();
        if (scroll.Name != "LibraryScroller" || e.ViewportWidthChange == 0 || e.ViewportWidth <= 0)
            return;

        int columns = Math.Max(1, (int)(e.ViewportWidth / 184));
        if (columns != requestedSourceColumns)
        {
            requestedSourceColumns = columns;
            sourceLayoutTimer.Stop();
            if (sourceColumns != columns)
                sourceLayoutTimer.Start();
        }
    }

    public void SaveSettings() => service.SaveSettings();

    public void RefreshChoices()
    {
        bool changed = model.RefreshDisplays();
        if (changed)
        {
            DisplayMap.SetDisplays(model.Displays);
            RefreshControls();
        }
        else if (model.RefreshSources())
        {
            UpdateLibraryVisibility();
        }
    }

    private void DeferPreview() => previewQuietUntil = Environment.TickCount64 + 160;

    public void RefreshPreviews(bool frameChanged)
    {
        service.Tick();
        if (IsVisible && WindowState != WindowState.Minimized)
            DisplayMap.UpdateFrames(Playback, frameChanged, Environment.TickCount64 >= previewQuietUntil);
    }

    public void RefreshPlaybackStatus()
    {
        string label = Playback.IsUserPaused ? "继续" : "暂停";
        Pause.Content = trayPause.Text = label;
        Pause.IsEnabled = trayPause.Enabled = Playback.WallpaperEnabled;
        trayWallpaper.Text = service.WallpaperToggleLabel;
        WallpaperPlayback? player = model.SelectedId is string id ? Playback.PlayerForDisplay(id) : null;
        bool canNavigate = player?.CanNavigate == true;
        Previous.IsEnabled = Next.IsEnabled = trayPrevious.Enabled = trayNext.Enabled = canNavigate;
        int active = model.Displays.Count(display => Playback.IsEnabled(display.Id));
        int visible = model.Displays.Count(display => Playback.HasVisibleFrame(display.Id));
        string state = !Playback.WallpaperEnabled ? "壁纸已禁用"
            : Playback.IsUserPaused ? $"已暂停 · {active} 屏" : Playback.IsFullscreenPaused ? "全屏暂停"
            : visible > 0 ? $"正在轮播 · {visible} 屏" : active == 0 ? "未启用显示器" : $"等待壁纸 · {active} 屏";
        if (!Equals(PlaybackStatus.Text, state))
            PlaybackStatus.Text = state;
        string details = service.Issue ?? (player?.HasUnavailableMedia == true ? "来源暂不可用，正在等待重试"
            : player?.CurrentName ?? "暂无播放项");
        string labelText = compactLayout == true ? $"{state} · {details}" : details;
        if (NowPlaying.Text != labelText)
            NowPlaying.Text = labelText;
        if (!Equals(NowPlaying.ToolTip, details))
            NowPlaying.ToolTip = details;
        if (Diagnostics.Visibility == Visibility.Visible)
        {
            string text = service.Diagnostics;
            if (diagnosticsText != text)
                Diagnostics.Text = diagnosticsText = text;
        }
    }

    private void RefreshControls()
    {
        updating = true;
        try
        {
            DisplayInfo? selected = model.SelectedDisplay;
            string? id = model.SelectedId;
            DisplayMap.SetSelection(id);
            ScreenControls.IsEnabled = id is not null;
            SelectionDetails.Text = selected is DisplayInfo display
                ? $"屏幕 {Array.IndexOf(model.Displays, display) + 1} · {display.Bounds.Width} × {display.Bounds.Height} · {display.ScalePercent}%"
                : "未检测到显示器";
            ScreenEnabled.IsChecked = id is not null && Playback.IsEnabled(id);
            bool span = Playback.SpanDisplays && !Playback.IsIndependent && model.Displays.Count(item => Playback.IsEnabled(item.Id)) > 1;
            DisplayAppearance appearance = id is null ? DisplayAppearance.Default : Playback.GetAppearance(id);
            FitMode.SelectedIndex = (int)appearance.StaticLayout;
            FitMode.IsEnabled = !appearance.MotionEnabled && !span;
            MotionEnabled.IsChecked = appearance.MotionEnabled;
            MotionEnabled.IsEnabled = !span;
            bool custom = Playback.IsIndependent && id is not null && Playback.AssignedSources(id) is not null;
            AllSources.IsChecked = !custom;
            CustomSources.IsChecked = custom;
            SourceHint.Text = id is not null ? "可直接在来源卡片中分配给当前屏幕。" : "";
            Sync.IsChecked = !Playback.IsIndependent;
            Independent.IsChecked = Playback.IsIndependent;
            Shuffle.IsChecked = service.Catalog.Shuffle;
            Fullscreen.IsChecked = Playback.PauseOnFullscreen;
            Startup.IsChecked = service.Startup;
            Startup.IsEnabled = service.StartupAvailable;
            Span.IsChecked = Playback.SpanDisplays;
            Span.IsEnabled = !Playback.IsIndependent;
            SoftwarePreview.IsChecked = service.SoftwarePreview;
            ReducedVideo.IsChecked = Playback.ReduceVideoResolution;
            ReloadTargets();
            model.RefreshSources(force: true);
            UpdateLibraryVisibility();
        }
        finally
        {
            updating = false;
        }
        RefreshPlaybackStatus();
    }

    private void UpdateLibraryVisibility()
    {
        bool empty = model.Sources.Count == 0;
        EmptyLibrary.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Library.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        if (!sourceTiles.SequenceEqual(model.Sources))
        {
            sourceTiles = model.Sources.ToArray();
            RebuildSourceRows();
        }
    }

    private void SelectDisplay(string id)
    {
        CommitInterval();
        model.Select(id);
        RefreshControls();
    }

    private void RebuildSourceRows()
    {
        double offset = (Library.Template.FindName("LibraryScroller", Library) as WpfScrollViewer)?.VerticalOffset ?? 0;
        Library.ItemsSource = sourceTiles.Chunk(sourceColumns).Select(row => new SourceTileRow(sourceColumns, row)).ToArray();
        if (offset > 0 && Library.Template.FindName("LibraryScroller", Library) is WpfScrollViewer scroll)
            scroll.ScrollToVerticalOffset(offset);
    }

    private sealed record SourceTileRow(int Columns, SourceRow[] Sources);

    private void DisplayEnabled(object sender, RoutedEventArgs e)
    {
        if (updating)
            return;
        if (model.SelectedId is string id)
            service.ChangeDisplay(id, ScreenEnabled.IsChecked == true);
        RefreshControls();
    }

    private void PlayOnly(object sender, RoutedEventArgs e)
    {
        if (model.SelectedId is string id)
            service.ChangeDisplay(id, true, only: true);
        RefreshControls();
    }

    private void EnableAll(object sender, RoutedEventArgs e)
    {
        service.EnableAll();
        RefreshControls();
    }

    private void AppearanceChanged(object sender, RoutedEventArgs e)
    {
        if (updating || model.SelectedId is not string id || FitMode.SelectedIndex < 0)
            return;
        service.ChangeAppearance(id, new DisplayAppearance(MotionEnabled.IsChecked == true, (WallpaperLayout)FitMode.SelectedIndex));
        RefreshControls();
    }

    private void SourceModeChanged(object sender, RoutedEventArgs e)
    {
        if (updating)
            return;
        if (model.SelectedId is not string id)
            return;
        if (sender == AllSources)
            service.ChangeSources(id, null);
        else
        {
            int[] sources = Playback.AssignedSources(id) ?? model.Options.Select(source => source.Id).ToArray();
            if (sources.Length == 0 && model.Options.Length > 0)
                sources = [model.Options[0].Id];
            service.ChangeSources(id, sources);
        }
        RefreshControls();
    }

    private void AssignSource(object sender, RoutedEventArgs e)
    {
        if (updating || sender is not ToggleButton { DataContext: SourceRow { CanAssign: true } row } toggle ||
            (toggle.IsChecked == true) == row.Assigned || model.SelectedId is not string id)
            return;

        int[] ids = (Playback.IsIndependent ? Playback.AssignedSources(id) : null) ?? model.Options.Select(source => source.Id).ToArray();
        int[] updated = toggle.IsChecked == true ? ids.Append(row.Id).Distinct().ToArray() : ids.Where(value => value != row.Id).ToArray();
        if (!service.ChangeSources(id, updated))
            toggle.IsChecked = row.Assigned;
        RefreshControls();
    }

    private void AddSource(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton { Tag: string kindName } || !Enum.TryParse(kindName, out SourceKind kind))
            return;

        string? path;
        if (kind == SourceKind.VideoFile)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "选择单个视频", Filter = VideoSource.FileFilter };
            path = dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }
        else
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = kind == SourceKind.Photos ? "选择图片目录" : "选择视频目录" };
            path = dialog.ShowDialog(this) == true ? dialog.FolderName : null;
        }

        if (path is not null)
        {
            service.AddSource(path, kind);
            RefreshChoices();
        }
    }

    private void OpenSourceGallery(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton { DataContext: SourceRow { CanPreviewImages: true } source })
            return;

        pendingLibraryOffset = null;
        LibraryOverview.Visibility = Visibility.Collapsed;
        Gallery.Visibility = Visibility.Visible;
        Gallery.Open(source.Path, source.Name);
    }

    private void CloseSourceGallery()
    {
        Gallery.Clear();
        Gallery.Visibility = Visibility.Collapsed;
        LibraryOverview.Visibility = Visibility.Visible;
        pendingLibraryOffset = null;
    }

    private void GalleryKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        CloseSourceGallery();
        e.Handled = true;
    }

    private void OpenSourceMenu(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton { DataContext: SourceRow source } button)
            return;
        var menu = new WpfContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        menu.SetResourceReference(StyleProperty, "SourceMenu");
        button.ContextMenu = menu;
        menu.Closed += (_, _) => button.ClearValue(ContextMenuProperty);
        AddMenuItem("重新扫描", () => RunSourceAction(source, "rescan"));
        if (source.CanPreviewImages)
            AddMenuItem("更换封面", () => SourceCovers.Invalidate(source.Id));
        AddMenuItem("打开所在文件夹", () => OpenSourceFolder(source));
        AddMenuItem("移除来源…", () =>
        {
            if (WpfMessageBox.Show(this, $"移除「{source.Name}」？原文件会保留。", "移除来源",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                RunSourceAction(source, "remove");
        });
        menu.IsOpen = true;

        void AddMenuItem(string label, Action action, bool enabled = true)
        {
            var item = new WpfMenuItem { Header = label, IsEnabled = enabled };
            item.SetResourceReference(StyleProperty, "SourceMenuItem");
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    private void OpenSourceFolder(SourceRow source)
    {
        string? folder = source.Kind == SourceKind.VideoFile ? Path.GetDirectoryName(source.Path) : source.Path;
        if (folder is null)
            return;
        try
        {
            using Process? opened = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true, Verb = "open" });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            service.Publish("无法打开所在文件夹。", true);
        }
    }

    private void RunSourceAction(SourceRow source, string action)
    {
        service.SourceAction(source.Id, action);
        if (action == "rescan")
            SourceCovers.Invalidate(source.Id);
        RefreshChoices();
    }

    private void PlaybackModeChanged(object sender, RoutedEventArgs e)
    {
        if (updating)
            return;
        CommitInterval();
        service.ChangeMode(sender == Independent);
        RefreshControls();
    }

    private void GlobalChanged(object sender, RoutedEventArgs e)
    {
        if (updating)
            return;
        if (sender == Shuffle)
            service.Catalog.SetShuffle(Shuffle.IsChecked == true);
        else if (sender == Fullscreen)
            Playback.SetPauseOnFullscreen(Fullscreen.IsChecked == true);
        else if (sender == Startup)
            service.ChangeStartup(Startup.IsChecked == true);
        RefreshControls();
    }

    private void AdvancedChanged(object sender, RoutedEventArgs e)
    {
        if (updating)
            return;
        if (sender == Span)
            service.ChangeSpan(Span.IsChecked == true);
        else if (sender == ReducedVideo)
            Playback.SetVideoResolution(ReducedVideo.IsChecked == true);
        else
        {
            service.ChangePreviewRendering(SoftwarePreview.IsChecked == true);
            ApplyPreviewRendering();
        }
        RefreshControls();
    }

    private void ApplyPreviewRendering()
    {
        if (PresentationSource.FromVisual(this) is HwndSource { CompositionTarget: HwndTarget target })
            target.RenderMode = service.SoftwarePreview ? RenderMode.SoftwareOnly : RenderMode.Default;
    }

    private void ReloadTargets()
    {
        IntervalTarget previous = Target;
        var targets = new List<IntervalTarget> { IntervalTarget.Default };
        if (Playback.IsIndependent)
        {
            targets.AddRange(model.Displays.Select(display => display.Bounds.Size).Concat(Playback.IntervalResolutions)
                .Distinct().OrderBy(size => size.Width).ThenBy(size => size.Height)
                .Select(size => new IntervalTarget($"{size.Width} × {size.Height}", size)));
            if (model.SelectedId is string id)
                targets.Add(new IntervalTarget("当前显示器", ScreenId: id));
        }
        IntervalScope.ItemsSource = targets;
        IntervalScope.SelectedItem = targets.FirstOrDefault(item => item == previous) ?? IntervalTarget.Default;
        LoadInterval();
    }

    private PlaybackInterval? CustomValue(IntervalTarget target) =>
        target.ScreenId is string id ? Playback.ScreenInterval(id)
        : target.Resolution is System.Drawing.Size size ? Playback.ResolutionInterval(size) : null;

    private PlaybackInterval EffectiveInterval(IntervalTarget target)
    {
        if (CustomValue(target) is PlaybackInterval custom)
            return custom;
        return target.ScreenId is not null && model.SelectedDisplay is DisplayInfo selected
            ? Playback.ResolutionInterval(selected.Bounds.Size) ?? Playback.DefaultInterval : Playback.DefaultInterval;
    }

    private void LoadInterval()
    {
        bool previousUpdating = updating;
        updating = true;
        try
        {
            IntervalTarget scope = Target;
            PlaybackInterval interval = EffectiveInterval(scope);
            intervalInMinutes = interval.UseMinutes;
            IntervalAmount.Text = interval.Amount.ToString("0.###", CultureInfo.CurrentCulture);
            IntervalUnit.SelectedIndex = intervalInMinutes ? 1 : 0;
            CustomInterval.IsEnabled = scope != IntervalTarget.Default;
            CustomInterval.IsChecked = CustomValue(scope) is not null;
            PlaybackInterval effective = Playback.IsIndependent && model.SelectedDisplay is DisplayInfo selected
                ? Playback.ScreenInterval(selected.Id) ?? Playback.ResolutionInterval(selected.Bounds.Size) ?? Playback.DefaultInterval
                : Playback.DefaultInterval;
            ScreenIntervalText.Text = $"图片间隔 {effective.Seconds} 秒 · 视频播完后切换";
        }
        finally
        {
            updating = previousUpdating;
        }
    }

    private void EditResolutionInterval(object sender, RoutedEventArgs e)
    {
        if (Playback.IsIndependent && model.SelectedDisplay is DisplayInfo selected &&
            IntervalScope.Items.OfType<IntervalTarget>().FirstOrDefault(item => item.Resolution == selected.Bounds.Size) is IntervalTarget scope)
            IntervalScope.SelectedItem = scope;
        else
            service.Publish("分辨率间隔适用于各屏独立播放。");
    }

    private void EditScreenInterval(object sender, RoutedEventArgs e)
    {
        if (IntervalScope.Items.OfType<IntervalTarget>().FirstOrDefault(item => item.ScreenId is not null) is IntervalTarget scope)
            IntervalScope.SelectedItem = scope;
        else
            service.Publish("单屏间隔适用于各屏独立播放。");
    }

    private void IntervalScopeChanged(object sender, WpfSelectionChangedEventArgs e)
    {
        if (!updating)
            LoadInterval();
    }

    private void IntervalUnitChanged(object sender, WpfSelectionChangedEventArgs e)
    {
        if (updating || IntervalUnit.SelectedIndex < 0)
            return;
        int seconds = ReadInterval()?.Seconds ?? EffectiveInterval(Target).Seconds;
        SetInterval(Target, new PlaybackInterval(seconds, IntervalUnit.SelectedIndex == 1));
        LoadInterval();
    }

    private PlaybackInterval? ReadInterval()
    {
        if (!decimal.TryParse(IntervalAmount.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal amount) ||
            amount < 0 || amount > PlaybackInterval.MaximumSeconds)
            return null;
        decimal seconds = Math.Round(intervalInMinutes ? amount * 60 : amount, MidpointRounding.AwayFromZero);
        return seconds is >= PlaybackInterval.MinimumSeconds and <= PlaybackInterval.MaximumSeconds
            ? new PlaybackInterval((int)seconds, intervalInMinutes) : null;
    }

    private void IntervalLostFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) => CommitInterval();

    private void IntervalKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitInterval();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            LoadInterval();
            e.Handled = true;
        }
    }

    private void CommitInterval()
    {
        if (updating || IntervalAmount is null)
            return;
        if (ReadInterval() is not PlaybackInterval interval)
            service.Publish("图片间隔应为 1 秒至 24 小时。", true);
        else if (interval != EffectiveInterval(Target))
            SetInterval(Target, interval);
        LoadInterval();
    }

    private void SetInterval(IntervalTarget target, PlaybackInterval interval)
    {
        if (target.ScreenId is string id)
            Playback.SetScreenInterval(id, interval);
        else
            Playback.SetInterval(target.Resolution, interval);
    }

    private void OverrideIntervalChanged(object sender, RoutedEventArgs e)
    {
        if (updating)
            return;
        var target = Target;
        if (CustomInterval.IsChecked == true)
            SetInterval(target, EffectiveInterval(target));
        else if (target.ScreenId is string id)
            Playback.SetScreenInterval(id, null);
        else if (target.Resolution is System.Drawing.Size size)
            Playback.ClearInterval(size);
        LoadInterval();
    }

    private void ChangeItem(int step)
    {
        Playback.Navigate(step, model.SelectedId);
        RefreshPlaybackStatus();
    }

    private void Navigate(object sender, RoutedEventArgs e) => ChangeItem(sender == Previous ? -1 : 1);
    private void TogglePause(object sender, RoutedEventArgs e) => ChangePause();

    private void ChangePause()
    {
        Playback.TogglePause();
        RefreshPlaybackStatus();
    }

    private void ToggleTheme(object sender, RoutedEventArgs e)
    {
        service.ChangeTheme(!service.Dark);
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        bool dark = service.Dark;
        SetBrush("PageBrush", dark ? "#202020" : "#F3F3F3");
        SetBrush("CardBrush", dark ? "#2B2B2B" : "#FFFFFF");
        SetBrush("LineBrush", dark ? "#3A3A3A" : "#E5E5E5");
        SetBrush("TextBrush", dark ? "#FFFFFF" : "#1B1B1B");
        SetBrush("MutedBrush", dark ? "#A0A0A0" : "#5D5D5D");
        SetBrush("AccentBrush", dark ? "#76B9ED" : "#0067C0");
        SetBrush("ButtonBrush", "#0067C0");
        SetBrush("TintBrush", dark ? "#1D3A50" : "#E6F2FC");
        SetBrush("HoverBrush", dark ? "#383838" : "#EDEDED");
        SetBrush("FieldBrush", dark ? "#333333" : "#FFFFFF");
        SetBrush("ToastBrush", dark ? "#373737" : "#292929");
        Resources[System.Windows.SystemColors.WindowBrushKey] = Resources["CardBrush"];
        Resources[System.Windows.SystemColors.WindowTextBrushKey] = Resources["TextBrush"];
        Resources[System.Windows.SystemColors.HighlightBrushKey] = Resources["ButtonBrush"];
        ApplyCaptionTheme();
    }

    private void ApplyCaptionTheme()
    {
        // DWM colors are COLORREF, with the red component in the low byte.
        uint foreground = service.Dark ? 0xFFFFFFu : 0x1B1B1Bu;
        uint background = service.Dark ? 0x202020u : 0xF3F3F3u;
        Native.SetSettingsCaptionColors(new WindowInteropHelper(this).Handle, background, foreground);
    }

    private void SetBrush(string key, string hex)
    {
        var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        Resources[key] = brush;
    }

    private void ShowNotice(string message, bool error)
    {
        if (!IsVisible)
            return;
        SnackbarText.Text = message;
        Snackbar.Visibility = Visibility.Visible;
        snackbarTimer.Stop();
        snackbarTimer.Interval = TimeSpan.FromSeconds(error ? 7 : 4);
        snackbarTimer.Start();
    }

    private void RefreshCache(object sender, RoutedEventArgs e) => service.RefreshScanCache();

    private void ShowDiagnostics(object sender, RoutedEventArgs e)
    {
        Diagnostics.Visibility = Diagnostics.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        RefreshPlaybackStatus();
    }

    private void ClearDiagnostics(object sender, RoutedEventArgs e)
    {
        service.ClearDiagnostics();
        RefreshPlaybackStatus();
        service.Publish("已清空本次运行的诊断记录。");
    }

    public void Dispose()
    {
        exiting = true;
        service.Notice -= ShowNotice;
        snackbarTimer.Stop();
        sourceLayoutTimer.Stop();
        tray.Dispose();
        trayMenu.Dispose();
        DisplayMap.Dispose();
        Gallery.Clear();
        Close();
    }

    private sealed record IntervalTarget(string Label, System.Drawing.Size? Resolution = null, string? ScreenId = null)
    {
        public static IntervalTarget Default { get; } = new("默认间隔");
        public override string ToString() => Label;
    }
}
