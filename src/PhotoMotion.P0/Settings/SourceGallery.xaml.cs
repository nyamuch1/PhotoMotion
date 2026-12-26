using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfScrollViewer = System.Windows.Controls.ScrollViewer;
using WpfScrollChangedEventArgs = System.Windows.Controls.ScrollChangedEventArgs;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace PhotoMotion.P0;

internal partial class SourceGallery : WpfUserControl
{
    private const int PageSize = 24;
    private const int MinimumCellWidth = 148;
    private static readonly SemaphoreSlim ScanSlot = new(1);
    private static readonly System.Drawing.Size ThumbnailLimit = new(384, 216);
    private string? folder;
    private string[] paths = [];
    private int page;
    private int PageCount => (int)Math.Ceiling(paths.Length / (double)PageSize);
    private CancellationTokenSource? request;

    public static readonly DependencyProperty CellWidthProperty =
        DependencyProperty.Register(nameof(CellWidth), typeof(double), typeof(SourceGallery), new PropertyMetadata(148d));
    public static readonly DependencyProperty ImageHeightProperty =
        DependencyProperty.Register(nameof(ImageHeight), typeof(double), typeof(SourceGallery), new PropertyMetadata(78.75d));

    public SourceGallery()
    {
        InitializeComponent();
    }

    public event Action? BackRequested;
    public WpfScrollViewer Scroller => GalleryScroller;
    public double CellWidth => (double)GetValue(CellWidthProperty);
    public double ImageHeight => (double)GetValue(ImageHeightProperty);

    public void Open(string path, string name)
    {
        folder = path;
        FolderName.Text = name;
        FolderName.ToolTip = path;
        BackButton.Focus();
        _ = ScanAsync(path);
    }

    private Task ScanAsync(string path)
    {
        paths = [];
        page = 0;
        GalleryTiles.ItemsSource = null;
        Paging.Visibility = Visibility.Collapsed;
        Summary.Text = "正在扫描图片…";

        return RunRequestAsync(async token =>
        {
            await ScanSlot.WaitAsync(token);
            DirectoryScan scan;
            try
            {
                scan = await Task.Run(() => SourceScanner.Scan(path, token), token);
            }
            finally
            {
                ScanSlot.Release();
            }

            token.ThrowIfCancellationRequested();
            paths = scan.Paths;
            Summary.Text = scan.Status switch
            {
                "access_denied" => "无法访问此目录。",
                "ready" when paths.Length > 0 => $"{paths.Length:N0} 张图片",
                "ready" => "此目录没有可预览的图片。",
                _ => "此目录暂不可用。"
            };
            await ShowPageAsync(path, token);
        });
    }

    private Task ChangePageAsync(int direction)
    {
        int next = page + direction;
        if (folder is not string path || next < 0 || next >= PageCount)
            return Task.CompletedTask;
        page = next;
        return RunRequestAsync(token => ShowPageAsync(path, token));
    }

    private async Task RunRequestAsync(Func<CancellationToken, Task> action)
    {
        request?.Cancel();
        var current = new CancellationTokenSource();
        request = current;
        try
        {
            // Use the WPF dispatcher even when WinForms owns the message loop.
            await Dispatcher.Yield(DispatcherPriority.Background);
            current.Token.ThrowIfCancellationRequested();
            await action(current.Token);
        }
        catch (OperationCanceledException) when (current.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(request, current))
                request = null;
            current.Dispose();
        }
    }

    private async Task ShowPageAsync(string path, CancellationToken token)
    {
        int pageCount = PageCount;
        Paging.Visibility = pageCount > 1 ? Visibility.Visible : Visibility.Collapsed;
        PreviousPage.IsEnabled = page > 0;
        NextPage.IsEnabled = page + 1 < pageCount;
        PageLabel.Text = $"{page + 1} / {pageCount}";

        GalleryImage[] images = paths.Skip(page * PageSize).Take(PageSize)
            .Select(file => new GalleryImage(file, Path.GetRelativePath(path, file))).ToArray();
        GalleryTiles.ItemsSource = images;
        GalleryScroller.ScrollToTop();
        foreach (GalleryImage image in images)
        {
            BitmapSource? thumbnail = await Task.Run(() => GalleryThumbnail.LoadAsync(image.Path, ThumbnailLimit, token), token);
            token.ThrowIfCancellationRequested();
            image.SetThumbnail(thumbnail);
        }
    }

    private void GalleryScrolled(object sender, WpfScrollChangedEventArgs e)
    {
        if (e.ViewportWidthChange == 0 || e.ViewportWidth <= 0)
            return;

        int columns = Math.Max(1, (int)(e.ViewportWidth / MinimumCellWidth));
        double width = Math.Floor(e.ViewportWidth / columns);
        SetValue(CellWidthProperty, width);
        SetValue(ImageHeightProperty, Math.Max(1, width - 8) * 9 / 16);
    }

    private void BackClicked(object sender, RoutedEventArgs e) => BackRequested?.Invoke();

    private void RefreshClicked(object sender, RoutedEventArgs e)
    {
        if (folder is string path)
            _ = ScanAsync(path);
    }

    private void PreviousClicked(object sender, RoutedEventArgs e) => _ = ChangePageAsync(-1);
    private void NextClicked(object sender, RoutedEventArgs e) => _ = ChangePageAsync(1);

    public void Clear()
    {
        request?.Cancel();
        folder = null;
        paths = [];
        GalleryTiles.ItemsSource = null;
    }

    private sealed class GalleryImage(string path, string relativePath) : INotifyPropertyChanged
    {
        public string Path => path;
        public string Name => System.IO.Path.GetFileName(path);
        public string RelativePath => relativePath;
        public BitmapSource? Thumbnail { get; private set; }
        public string Status { get; private set; } = "加载中…";
        public event PropertyChangedEventHandler? PropertyChanged;

        public void SetThumbnail(BitmapSource? thumbnail)
        {
            Thumbnail = thumbnail;
            Status = thumbnail is null ? "无法预览" : "";
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }
}
