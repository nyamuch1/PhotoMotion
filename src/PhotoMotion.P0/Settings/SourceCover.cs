using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PhotoMotion.P0;

internal sealed class SourceCover : FrameworkElement
{
    private static readonly DependencyPropertyKey HasPreviewsPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(HasPreviews), typeof(bool), typeof(SourceCover), new PropertyMetadata(false));
    public static readonly DependencyProperty HasPreviewsProperty = HasPreviewsPropertyKey.DependencyProperty;

    public bool HasPreviews => (bool)GetValue(HasPreviewsProperty);

    private BitmapSource? frame;
    private SourceCoverCache? cache;
    private CancellationTokenSource? request;

    public SourceCover()
    {
        IsHitTestVisible = false;
        Loaded += CoverLoaded;
        Unloaded += CoverUnloaded;
        DataContextChanged += (_, _) => RefreshCover();
        IsVisibleChanged += (_, _) => RefreshCover();
    }

    protected override System.Windows.Size MeasureOverride(System.Windows.Size available)
    {
        double width = double.IsFinite(available.Width) ? available.Width : 176;
        return new System.Windows.Size(width, width * 9 / 16);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (frame is not null && ActualWidth > 0 && ActualHeight > 0)
            drawing.DrawImage(frame, new Rect(RenderSize));
    }

    private void CoverLoaded(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is ModernSettingsWindow window)
        {
            cache = window.SourceCovers;
            cache.CoverChanged += OnCoverChanged;
        }
        RefreshCover();
    }

    private void CoverUnloaded(object sender, RoutedEventArgs e)
    {
        if (cache is not null)
            cache.CoverChanged -= OnCoverChanged;
        cache = null;
        RefreshCover();
    }

    private void OnCoverChanged(int id)
    {
        if (DataContext is SourceRow source && source.Id == id)
            RefreshCover();
    }

    private void RefreshCover()
    {
        request?.Cancel();
        frame = null;
        SetValue(HasPreviewsPropertyKey, false);
        InvalidateVisual();
        if (cache is not null && IsVisible && DataContext is SourceRow { CanPreviewImages: true } source)
            _ = LoadCoverAsync(cache, source);
    }

    private async Task LoadCoverAsync(SourceCoverCache cache, SourceRow source)
    {
        var current = new CancellationTokenSource();
        request = current;
        try
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            BitmapSource? result = await cache.LoadAsync(source, current.Token);
            current.Token.ThrowIfCancellationRequested();
            frame = result;
            SetValue(HasPreviewsPropertyKey, result is not null);
            InvalidateVisual();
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
}
