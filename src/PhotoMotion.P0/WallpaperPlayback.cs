using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PhotoMotion.P0;

internal sealed class WallpaperPlayback(string[] initialPaths, double period, CancellationToken cancellation, bool shuffle = false) : IDisposable
{
    private const double TransitionSeconds = 0.6;
    private WallpaperFrame? current;
    private WallpaperFrame? next;
    private Task<Photo?>? pendingPhoto;
    private CancellationTokenSource? loadCancellation;
    private VideoPlayback? pendingVideo;
    private string[] playlist = initialPaths;
    private string[] playlistSource = initialPaths;
    private bool shuffleRounds = shuffle;
    private bool exhausted;
    private long retryDecodeAt;
    private DisplayTarget[] targets = [];
    private Size videoViewport;
    public bool ReduceVideoResolution { get; set; }
    private Size DecodeViewport => ReduceVideoResolution && !videoViewport.IsEmpty
        ? new Size(Math.Max(1, videoViewport.Width / 2), Math.Max(1, videoViewport.Height / 2))
        : videoViewport;
    private bool refitNeeded;
    private bool loadingRefit;
    private bool searching;
    private int scanIndex;
    private int attemptsLeft;
    private bool canReplayCurrent;
    private int direction;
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
    private bool manualNext;

    public bool HasFrame => current is not null;
    public bool NoUsableMedia => exhausted && current is null;
    public string? CurrentName => current is null ? null : Path.GetFileName(current.Path);
    public Size? CurrentSize => current?.Photo?.SourceSize ?? current?.Video?.Size;
    public bool IsVideo => current?.Video is not null;
    public bool CanNavigate => playlist.Length > 1 || playlist.Length == 1 &&
        !SourceScanner.PathComparer.Equals(current?.Path, playlist[0]);
    public bool HasUnavailableMedia => playlist.Length > 0 && exhausted && (current is null || current.Video?.Finished == true);
    public void SetDuration(double duration) => seconds = duration;

    public bool HasAnimatedFrame(Size displaySize, DisplayAppearance appearance) =>
        current?.Video?.FrameChanged == true ||
        (frameTime != previousFrameTime && (transitionBegan is not null ||
         (current?.Photo is Photo photo && appearance.MotionEnabled &&
             Stopwatch.GetElapsedTime(began, previousFrameTime).TotalSeconds < currentMotionSeconds &&
             !photo.ForDisplay(appearance.GetTarget(displaySize)).IsComposed)));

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

    public void SetPlaylist(string[] paths, bool useShuffle)
    {
        if (ReferenceEquals(playlistSource, paths) && shuffleRounds == useShuffle)
            return;
        playlist = playlistSource = paths;
        shuffleRounds = useShuffle;
        InvalidateLoad();
    }

    public void SwitchToPlaylist()
    {
        if (current is not null && playlist.Contains(current.Path, SourceScanner.PathComparer) &&
            (next is null || playlist.Contains(next.Path, SourceScanner.PathComparer)))
            return;
        requestedStep = 1;
        InvalidateLoad();
    }

    public void SuspendPreload()
    {
        InvalidateLoad();
        current?.Video?.Advance(paused: true, DecodeViewport);
        next?.Video?.Advance(paused: true, DecodeViewport);
    }

    private void InvalidateLoad()
    {
        if (requestedStep == 0 && manualNext && transitionBegan is null)
            requestedStep = direction;
        exhausted = false;
        searching = false;
        CancelPending();
        refitNeeded = current?.Photo is Photo photo && targets.Any(target => !photo.Bitmaps.ContainsKey(target));
        if (transitionBegan is null)
        {
            next?.Dispose();
            next = null;
            manualNext = false;
        }
    }

    public void SetDisplayTargets(DisplayTarget[] requestedTargets)
    {
        if (targets.SequenceEqual(requestedTargets))
            return;

        targets = requestedTargets;
        // One decoder feeds synchronized screens. Fit its shared frame to the bounding target size.
        videoViewport = targets.Length == 0 ? Size.Empty :
            new Size(targets.Max(target => target.Size.Width), targets.Max(target => target.Size.Height));
        current?.Photo?.RetainDisplayTargets(targets);
        next?.Photo?.RetainDisplayTargets(targets);
        InvalidateLoad();
    }

    // The message-loop thread owns decoder handles, frames and queue state.
    public bool Advance(long timestamp, bool paused)
    {
        WallpaperFrame? previousFrame = current;
        bool repaint = frameInvalidated;
        frameInvalidated = false;
        previousFrameTime = frameTime;
        frameTime = timestamp;
        current?.Video?.Advance(paused, DecodeViewport);
        AcceptPending();

        if (next is not null && transitionBegan is long started)
        {
            next.Video?.Advance(paused, DecodeViewport);
            if (Stopwatch.GetElapsedTime(started, frameTime).TotalSeconds >= TransitionSeconds)
                FinishTransition(started);
        }

        bool elapsed = current?.Video is VideoPlayback video
            ? video.Finished
            : Stopwatch.GetElapsedTime(began, frameTime).TotalSeconds >= seconds;
        if (next is not null && transitionBegan is null && (manualNext || !paused && elapsed))
        {
            incomingMotionSeconds = seconds + TransitionSeconds;
            if (paused)
                FinishTransition(frameTime);
            else
            {
                transitionBegan = frameTime;
                transitionKind = current?.Photo is not null && next.Photo is not null
                    ? Transition.Choose(transitionKind, Random.Shared) : TransitionKind.CrossFade;
            }
        }

        if (exhausted && (!paused || requestedStep != 0) && Environment.TickCount64 >= retryDecodeAt)
        {
            exhausted = false;
            searching = false;
        }

        if (!exhausted && pendingPhoto is null && pendingVideo is null && next is null && targets.Length > 0 &&
            (!paused || requestedStep != 0 || refitNeeded || searching))
            StartCandidate();

        return repaint || !ReferenceEquals(previousFrame, current);
    }

    private void StartCandidate()
    {
        if (refitNeeded && requestedStep == 0 && current?.Photo is Photo photo)
        {
            refitNeeded = false;
            StartPhoto(photo.Path, refit: true);
            return;
        }

        if (!searching)
        {
            direction = requestedStep < 0 ? -1 : 1;
            manualNext = requestedStep != 0;
            requestedStep = 0;
            scanIndex = current is null ? -1 : Array.FindIndex(playlist, path => SourceScanner.PathComparer.Equals(current.Path, path));
            canReplayCurrent = scanIndex >= 0 && current?.Video is not null;
            if (shuffleRounds && direction > 0 && scanIndex == playlist.Length - 1 && scanIndex > 0)
            {
                ShuffleRound();
                scanIndex = -1;
            }
            attemptsLeft = playlist.Length - (scanIndex >= 0 ? 1 : 0);
            if (scanIndex < 0 && direction < 0)
                scanIndex = 0;
            searching = true;
        }

        while (attemptsLeft > 0)
        {
            attemptsLeft--;
            scanIndex = (scanIndex + direction + playlist.Length) % playlist.Length;
            string candidate = playlist[scanIndex];
            if (SourceScanner.PathComparer.Equals(current?.Path, candidate))
                continue;
            if (VideoSource.IsVideo(candidate))
                pendingVideo = new VideoPlayback(candidate);
            else
                StartPhoto(candidate, refit: false);
            return;
        }

        if (canReplayCurrent)
        {
            canReplayCurrent = false;
            pendingVideo = new VideoPlayback(current!.Path);
            return;
        }

        exhausted = true;
        retryDecodeAt = playlist.Length == 1 && current?.Photo is not null &&
            SourceScanner.PathComparer.Equals(current.Path, playlist[0])
            ? long.MaxValue : Environment.TickCount64 + 15_000;
    }

    private void ShuffleRound()
    {
        string previous = playlist[scanIndex];
        playlist = (string[])playlist.Clone();
        Random.Shared.Shuffle(playlist.AsSpan());
        if (SourceScanner.PathComparer.Equals(playlist[0], previous))
        {
            int swap = Random.Shared.Next(1, playlist.Length);
            (playlist[0], playlist[swap]) = (playlist[swap], playlist[0]);
        }
    }

    private void StartPhoto(string path, bool refit)
    {
        loadingRefit = refit;
        DisplayTarget[] requestedTargets = targets;
        PanAxis? previousAxis = current?.Photo?.Motion.Axis;
        loadCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        CancellationToken token = loadCancellation.Token;
        pendingPhoto = Task.Run(() => PhotoLoader.LoadOne(path, previousAxis, requestedTargets, token), token);
    }

    private void AcceptPending()
    {
        if (pendingPhoto is { IsCompleted: true } completed)
        {
            pendingPhoto = null;
            loadCancellation!.Dispose();
            loadCancellation = null;
            Photo? loaded = completed.IsCanceled ? null : completed.GetAwaiter().GetResult();
            if (loadingRefit && current?.Photo is Photo previous)
            {
                if (loaded is not null)
                {
                    current = new WallpaperFrame(loaded with { Motion = previous.Motion });
                    previous.Dispose();
                }
            }
            else if (loaded is not null)
                Accept(new WallpaperFrame(loaded));
        }
        if (pendingVideo is VideoPlayback candidate)
        {
            candidate.Advance(paused: true, DecodeViewport);
            if (candidate.HasFrame)
            {
                pendingVideo = null;
                Accept(new WallpaperFrame(candidate));
            }
            else if (candidate.Finished)
            {
                pendingVideo = null;
                candidate.Dispose();
            }
        }
    }

    private void Accept(WallpaperFrame frame)
    {
        searching = false;
        if (current is null)
            SetCurrent(frame, frameTime, seconds + TransitionSeconds);
        else
            next = frame;
    }

    private void FinishTransition(long started)
    {
        if (next is not WallpaperFrame incoming)
            return;
        current?.Dispose();
        SetCurrent(incoming, started, incomingMotionSeconds);
        next = null;
        transitionBegan = null;
        manualNext = false;
    }

    private void SetCurrent(WallpaperFrame frame, long start, double motionSeconds)
    {
        current = frame;
        began = start;
        currentMotionSeconds = motionSeconds;
        refitNeeded = frame.Photo is Photo photo && targets.Any(target => !photo.Bitmaps.ContainsKey(target));
    }

    public void Paint(Graphics graphics, Rectangle viewport, Size displaySize, DisplayAppearance appearance)
    {
        if (current is null)
            return;
        if (transitionBegan is null && current.Video is VideoPlayback video)
        {
            video.Paint(graphics, viewport);
            return;
        }
        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        DisplayTarget target = appearance.GetTarget(displaySize);
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        if (next is not WallpaperFrame incoming || transitionBegan is not long start || transitionKind is not TransitionKind kind)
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
            Draw(incoming, start, incomingMotionSeconds, frame.Incoming);
        }
        finally
        {
            graphics.Restore(state);
        }

        void Draw(WallpaperFrame item, long motionStart, double motionSeconds, Rectangle destination)
        {
            if (item.Video is VideoPlayback layer)
            {
                layer.Paint(graphics, destination, attributes);
                return;
            }

            Photo photo = item.Photo!;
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

    private void CancelPending()
    {
        pendingVideo?.Dispose();
        pendingVideo = null;
        loadCancellation?.Cancel();
        loadCancellation?.Dispose();
        loadCancellation = null;
        if (pendingPhoto is not null)
        {
            // A decoder already inside a native call can still return a frame after cancellation.
            _ = pendingPhoto.ContinueWith(static task =>
            {
                if (task.IsCompletedSuccessfully)
                    task.Result?.Dispose();
                else if (task.IsFaulted)
                    _ = task.Exception;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            pendingPhoto = null;
        }
    }

    public void Dispose()
    {
        current?.Dispose();
        next?.Dispose();
        CancelPending();
    }

    private sealed class WallpaperFrame : IDisposable
    {
        public WallpaperFrame(Photo photo) => Photo = photo;
        public WallpaperFrame(VideoPlayback video) => Video = video;
        public Photo? Photo { get; }
        public VideoPlayback? Video { get; }
        public string Path => Photo?.Path ?? Video!.Path;

        public void Dispose()
        {
            Photo?.Dispose();
            Video?.Dispose();
        }
    }
}
