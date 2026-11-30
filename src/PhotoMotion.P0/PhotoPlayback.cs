using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PhotoMotion.P0;

internal sealed class PhotoPlayback(string[] initialPaths, double period, CancellationToken cancellation) : IDisposable
{
    private const double TransitionSeconds = 0.6;
    private Photo? current;
    private Photo? next;
    private Task<Photo?>? pending;
    private CancellationTokenSource? loadCancellation;
    private string[] playlist = initialPaths;
    private string[]? loadingPlaylist;
    private bool exhausted;
    private long retryDecodeAt;
    private DisplayTarget[] targets = [];
    private DisplayTarget[]? loadingTargets;
    private bool refitNeeded;
    private bool loadingRefit;
    private long began;
    private long? transitionBegan;
    private TransitionKind? transitionKind;
    private long frameTime;
    private long previousFrameTime;
    private bool frameInvalidated;
    private double seconds = period;
    private double currentMotionSeconds = period + TransitionSeconds;
    private double incomingMotionSeconds;
    private int requestedStep;
    private int loadingStep;
    private bool manualNext;
    private long loadRevision;
    private long loadingRevision;

    public bool HasFrame => current is not null;
    public bool NoUsablePhotos => exhausted && current is null;
    public string? CurrentName => current is Photo photo ? Path.GetFileName(photo.Path) : null;
    public Size? CurrentSize => current?.SourceSize;
    public void SetDuration(double duration) => seconds = duration;

    public bool HasAnimatedFrame(Size displaySize, DisplayAppearance appearance) =>
        current is Photo photo && frameTime != previousFrameTime &&
        (transitionBegan is not null || (appearance.MotionEnabled &&
            Stopwatch.GetElapsedTime(began, previousFrameTime).TotalSeconds < currentMotionSeconds &&
            !photo.ForDisplay(appearance.GetTarget(displaySize)).IsComposed));

    public void Navigate(int step)
    {
        if (transitionBegan is long started)
        {
            FinishTransition(started);
            frameInvalidated = true;
        }
        requestedStep = step;
        InvalidateLoad();
    }

    public void SetPlaylist(string[] paths)
    {
        if (ReferenceEquals(playlist, paths))
            return;

        playlist = paths;
        refitNeeded = current is Photo photo && targets.Any(target => !photo.Bitmaps.ContainsKey(target));
        InvalidateLoad();
    }

    private void InvalidateLoad()
    {
        exhausted = false;
        loadRevision++;
        if (requestedStep == 0 && pending is not null)
            requestedStep = loadingStep;
        loadCancellation?.Cancel();
        if (transitionBegan is null)
        {
            next?.Dispose();
            next = null;
            manualNext = false;
        }
    }

    public void SuspendPreload() => InvalidateLoad();

    public void SetDisplayTargets(DisplayTarget[] requestedTargets)
    {
        if (targets.SequenceEqual(requestedTargets))
            return;

        targets = requestedTargets;
        current?.RetainDisplayTargets(targets);
        next?.RetainDisplayTargets(targets);
        refitNeeded = current is Photo photo && targets.Any(target => !photo.Bitmaps.ContainsKey(target));
        InvalidateLoad();
    }

    // Called on the message-loop thread. A single worker transfers a completed bitmap here.
    public bool Advance(long timestamp, bool paused)
    {
        Photo? previousFrame = current;
        bool repaint = frameInvalidated;
        frameInvalidated = false;
        previousFrameTime = frameTime;
        frameTime = timestamp;
        if (pending is { IsCompleted: true })
        {
            Task<Photo?> completed = pending;
            pending = null;
            loadCancellation!.Dispose();
            loadCancellation = null;
            if (!completed.IsCanceled)
                AcceptLoaded(completed.GetAwaiter().GetResult());
            loadingPlaylist = null;
            loadingTargets = null;
        }

        if (next is not null && transitionBegan is long started &&
            Stopwatch.GetElapsedTime(started, frameTime).TotalSeconds >= TransitionSeconds)
            FinishTransition(started);

        if (next is not null && transitionBegan is null &&
            (manualNext || !paused && Stopwatch.GetElapsedTime(began, frameTime).TotalSeconds >= seconds))
        {
            incomingMotionSeconds = seconds + TransitionSeconds;
            if (paused)
            {
                FinishTransition(frameTime);
            }
            else
            {
                transitionBegan = frameTime;
                transitionKind = Transition.Choose(transitionKind, Random.Shared);
            }
        }

        // A polling-only source can repair a file without changing its path.
        if (exhausted && !paused && Environment.TickCount64 >= retryDecodeAt)
            exhausted = false;

        if (!exhausted && pending is null && next is null && targets.Length > 0 && playlist.Length > 0 &&
            (!paused || requestedStep != 0 || refitNeeded))
        {
            (int Index, string Path, PanAxis Axis)? previous = current is Photo photo
                ? (photo.Index, photo.Path, photo.Motion.Axis)
                : null;
            string[] snapshot = playlist;
            DisplayTarget[] requestedTargets = targets;
            loadCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            CancellationToken token = loadCancellation.Token;
            loadingPlaylist = snapshot;
            loadingTargets = requestedTargets;
            loadingRevision = loadRevision;
            loadingStep = requestedStep;
            requestedStep = 0;
            int step = loadingStep == 0 ? 1 : loadingStep;
            string? refitPath = loadingStep == 0 && refitNeeded && previous is { } wanted &&
                snapshot.Contains(wanted.Path, SourceScanner.PathComparer) ? wanted.Path : null;
            refitNeeded = false;
            loadingRefit = refitPath is not null;
            pending = refitPath is null
                ? Task.Run(() => PhotoLoader.LoadNext(snapshot, previous, requestedTargets, token, step), token)
                : Task.Run(() => PhotoLoader.LoadNext([refitPath], null, requestedTargets, token), token);
        }
        return repaint || !ReferenceEquals(previousFrame, current);
    }

    private void AcceptLoaded(Photo? loaded)
    {
        if (loadingRevision != loadRevision || !ReferenceEquals(playlist, loadingPlaylist) ||
            !ReferenceEquals(targets, loadingTargets))
        {
            loaded?.Dispose();
            return;
        }
        if (loadingRefit && current is Photo existing)
        {
            if (loaded is not null)
            {
                current = loaded with { Index = existing.Index, Motion = existing.Motion };
                existing.Dispose();
            }
            return;
        }
        if (loaded is null)
        {
            exhausted = true;
            retryDecodeAt = playlist.Length == 1 && SourceScanner.PathComparer.Equals(current?.Path, playlist[0])
                ? long.MaxValue
                : Environment.TickCount64 + 30_000;
        }
        else if (current is null)
        {
            SetCurrent(loaded, frameTime, seconds + TransitionSeconds);
        }
        else
        {
            next = loaded;
            manualNext = loadingStep != 0;
        }
    }

    private void FinishTransition(long started)
    {
        if (next is not Photo incoming)
            return;
        current?.Dispose();
        SetCurrent(incoming, started, incomingMotionSeconds);
        next = null;
        transitionBegan = null;
        manualNext = false;
    }

    private void SetCurrent(Photo photo, long start, double motionSeconds)
    {
        current = photo;
        began = start;
        currentMotionSeconds = motionSeconds;
    }

    public void Paint(Graphics graphics, Rectangle viewport, Size displaySize, DisplayAppearance appearance)
    {
        if (current is null)
            return;

        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        DisplayTarget target = appearance.GetTarget(displaySize);
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        if (next is null || transitionBegan is not long start || transitionKind is not TransitionKind kind)
        {
            Draw(current, began, currentMotionSeconds, viewport);
            return;
        }

        double transitionProgress = Stopwatch.GetElapsedTime(start, frameTime).TotalSeconds / TransitionSeconds;
        TransitionFrame frame = Transition.GetFrame(kind, viewport, transitionProgress);
        Draw(current, began, currentMotionSeconds, frame.Outgoing);
        if (frame.IncomingOpacity <= 0 || frame.IncomingClip.Width == 0 || frame.IncomingClip.Height == 0 ||
            !frame.IncomingClip.IntersectsWith(frame.Incoming))
            return;

        GraphicsState state = graphics.Save();
        try
        {
            if (frame.EllipticalClip)
            {
                using var iris = new GraphicsPath();
                iris.AddEllipse(frame.IncomingClip);
                graphics.SetClip(iris, CombineMode.Intersect);
            }
            else
            {
                graphics.SetClip(frame.IncomingClip, CombineMode.Intersect);
            }
            if (frame.IncomingOpacity < 1)
                attributes.SetColorMatrix(new ColorMatrix { Matrix33 = frame.IncomingOpacity });
            Draw(next, start, incomingMotionSeconds, frame.Incoming);
        }
        finally
        {
            graphics.Restore(state);
        }

        void Draw(Photo photo, long motionStart, double motionSeconds, Rectangle destination)
        {
            double progress = Stopwatch.GetElapsedTime(motionStart, frameTime).TotalSeconds / motionSeconds;
            PhotoFrame photoFrame = photo.ForDisplay(target);
            Bitmap bitmap = photoFrame.Bitmap;
            RectangleF crop = appearance.MotionEnabled && !photoFrame.IsComposed
                ? photo.Motion.GetSourceCrop(bitmap.Size, destination.Size, progress)
                : PhotoSizing.GetCoverCrop(bitmap.Size, destination.Size);
            graphics.DrawImage(bitmap, destination, crop.X, crop.Y, crop.Width, crop.Height,
                GraphicsUnit.Pixel, attributes);
        }
    }

    public void Dispose()
    {
        current?.Dispose();
        next?.Dispose();
        loadCancellation?.Cancel();
        loadCancellation?.Dispose();
        if (pending is not null)
        {
            // The worker can be inside a native decoder. Release its result even if shutdown wins the race.
            _ = pending.ContinueWith(static task =>
            {
                if (task.IsCompletedSuccessfully)
                    task.Result?.Dispose();
                else if (task.IsFaulted)
                    _ = task.Exception;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }
}
