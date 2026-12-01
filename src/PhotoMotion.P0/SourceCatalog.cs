namespace PhotoMotion.P0;

internal enum SourceKind { Photos, Videos, VideoFile }

internal sealed record SourceKey(string Path, SourceKind Kind)
{
    public string GetIdentity() => $"{(int)Kind}:{Path}";

    public static SourceKey? Normalize(string path, SourceKind kind)
    {
        if (!Enum.IsDefined(kind) || string.IsNullOrWhiteSpace(path))
            return null;
        try
        {
            string normalized = SourceScanner.Normalize(path);
            return kind == SourceKind.Photos || VideoSource.Validate(new(normalized, kind == SourceKind.Videos)) is not null
                ? new(normalized, kind) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }
}

internal readonly record struct SourceOption(int Id, string Path, bool Enabled, int Count, string Status, SourceKind Kind)
{
    public SourceKey Key => new(Path, Kind);

    public override string ToString()
    {
        string state = !Enabled ? "已停用" : Status switch
        {
            "ready" => Kind == SourceKind.Photos ? $"{Count} 张" : $"{Count} 个视频",
            "queued" or "scanning" => "扫描中",
            "access_denied" => "无法访问",
            _ => "来源不可用"
        };
        string kind = Kind switch { SourceKind.Photos => "图片目录", SourceKind.Videos => "视频目录", _ => "视频文件" };
        return $"{Id}. [{kind}] {Path}  ·  {state}";
    }
}

internal sealed class SourceCatalog(CancellationToken cancellation) : IDisposable
{
    private readonly List<Source> sources = [];
    private int nextId = 1;
    private Task<ScanResult>? pending;
    private Source? scanning;
    private CancellationTokenSource? scanCancellation;
    private bool queueChanged;

    public string[] Playlist { get; private set; } = [];
    public bool Shuffle { get; private set; } = true;
    public event Action? SettingsChanged;

    public bool HasSource(int id) => sources.Any(source => source.Id == id);

    public SourceOption[] GetSources() => sources.Select(source =>
        new SourceOption(source.Id, source.Path, source.Enabled, source.Paths.Length,
            source == scanning ? "scanning" : source.Status, source.Kind)).ToArray();

    public void SetShuffle(bool enabled)
    {
        if (Shuffle == enabled)
            return;
        Shuffle = enabled;
        queueChanged = true;
        SettingsChanged?.Invoke();
    }

    public string[] CreatePlaylist(int[] ids) =>
        SourceScanner.Mix(sources.Where(source => source.Enabled && ids.Contains(source.Id))
            .Select(source => source.Paths), Shuffle ? Random.Shared : null);

    public bool Add(string path, bool enabled = true, SourceKind kind = SourceKind.Photos, bool notify = true)
    {
        SourceKey? key = SourceKey.Normalize(path, kind);
        if (key is null || sources.Any(source => source.Kind == kind && SourceScanner.PathComparer.Equals(source.Path, key.Path)))
            return false;

        sources.Add(new Source(nextId++, key.Path, kind) { Enabled = enabled });
        if (notify)
            SettingsChanged?.Invoke();
        return true;
    }

    public bool ChangeSource(int id, string action)
    {
        Source? source = sources.Find(item => item.Id == id);
        if (source is null)
            return false;

        if (action == "rescan")
        {
            if (!source.Enabled)
                return false;
            if (source == scanning)
            {
                source.Revision++;
                scanCancellation!.Cancel();
            }
            source.ForceReload = true;
            source.Due = 0;
            return true;
        }

        if (action == "remove" || action == "disable" && source.Enabled)
        {
            if (source == scanning)
                scanCancellation!.Cancel();
            source.Revision++;
            source.Enabled = false;
            source.CloseWatcher();
            queueChanged = true;
            if (action == "remove")
                sources.Remove(source);
            SettingsChanged?.Invoke();
        }
        else if (action == "enable" && !source.Enabled)
        {
            source.Enabled = true;
            source.Paths = [];
            source.Status = "queued";
            source.Due = 0;
            SettingsChanged?.Invoke();
        }
        return true;
    }

    public void Poll()
    {
        long now = Environment.TickCount64;
        foreach (Source source in sources)
        {
            if (!source.Enabled)
                continue;
            if (source.Watcher is not null && Interlocked.Exchange(ref source.WatchFailed, 0) != 0)
                source.CloseWatcher();
            long changed = Interlocked.Exchange(ref source.ChangedAt, 0);
            if (changed != 0)
            {
                if (source.Due != 0)
                    source.Due = changed + 350;
                source.ForceReload = true;
            }
        }

        if (pending is { IsCompleted: true })
            FinishScan(now);

        if (queueChanged)
        {
            Playlist = SourceScanner.Mix(sources.Where(source => source.Enabled).Select(source => source.Paths),
                Shuffle ? Random.Shared : null);
            queueChanged = false;
        }

        if (pending is not null || cancellation.IsCancellationRequested)
            return;

        Source? due = sources.Where(source => source.Enabled && source.Due <= now).MinBy(source => source.Due);
        if (due is null)
            return;

        scanning = due;
        scanCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        CancellationToken token = scanCancellation.Token;
        long revision = due.Revision;
        bool needsWatcher = due.Watcher is null;
        bool forceReload = due.ForceReload;
        due.ForceReload = false;
        due.Due = long.MaxValue;
        pending = Task.Run(() => Scan(due, revision, needsWatcher, forceReload, token), token);
    }

    private void FinishScan(long now)
    {
        Task<ScanResult> completed = pending!;
        Source source = scanning!;
        pending = null;
        scanning = null;
        scanCancellation!.Dispose();
        scanCancellation = null;
        if (completed.IsCanceled)
            return;

        ScanResult result = completed.GetAwaiter().GetResult();
        if (!source.Enabled || source.Revision != result.Revision)
        {
            result.Watcher?.Dispose();
            return;
        }

        if (result.Scan.Status != "ready")
            source.CloseWatcher();
        source.Watcher ??= result.Watcher;
        source.Due = Math.Min(source.Due, now + (source.Watcher is null ? 5000 : 60000));
        bool pathsChanged = !source.Paths.SequenceEqual(result.Scan.Paths, SourceScanner.PathComparer);
        queueChanged |= pathsChanged || result.ForceReload && result.Scan.Status == "ready";
        source.Paths = result.Scan.Paths;
        source.Status = result.Scan.Status;
    }

    private static ScanResult Scan(Source source, long revision, bool needsWatcher, bool forceReload, CancellationToken token)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            // Arm change notifications before enumeration so writes during the scan trigger a follow-up.
            if (needsWatcher)
                watcher = TryWatch(source);
            DirectoryScan scan = source.Kind switch
            {
                SourceKind.Photos => SourceScanner.Scan(source.Path, token),
                SourceKind.Videos => SourceScanner.Scan(source.Path, VideoSource.IsVideo, token),
                _ => File.Exists(source.Path) ? new([source.Path], "ready") : new([], "unavailable")
            };
            token.ThrowIfCancellationRequested();
            if (scan.Status != "ready")
            {
                watcher?.Dispose();
                watcher = null;
            }
            return new(revision, scan, watcher, forceReload);
        }
        catch
        {
            watcher?.Dispose();
            throw;
        }
    }

    private static FileSystemWatcher? TryWatch(Source source)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            string? root = source.Kind == SourceKind.VideoFile ? Path.GetDirectoryName(source.Path) : source.Path;
            if (root is null || File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
                return null;
            watcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = source.Kind != SourceKind.VideoFile,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
            };
            if (source.Kind == SourceKind.VideoFile)
                watcher.Filter = Path.GetFileName(source.Path);
            void Changed(object sender, FileSystemEventArgs args) =>
                Interlocked.Exchange(ref source.ChangedAt, Environment.TickCount64);
            watcher.Changed += Changed;
            watcher.Created += Changed;
            watcher.Deleted += Changed;
            watcher.Renamed += Changed;
            watcher.Error += (_, _) =>
            {
                Interlocked.Exchange(ref source.WatchFailed, 1);
                Interlocked.Exchange(ref source.ChangedAt, Environment.TickCount64);
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            watcher?.Dispose();
            return null;
        }
    }

    public void Dispose()
    {
        foreach (Source source in sources)
            source.CloseWatcher();
        if (pending is not null)
        {
            scanCancellation!.Cancel();
            scanCancellation.Dispose();
            _ = pending.ContinueWith(static task =>
            {
                if (task.IsCompletedSuccessfully)
                    task.Result.Watcher?.Dispose();
                else if (task.IsFaulted)
                    _ = task.Exception;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private sealed class Source(int id, string path, SourceKind kind)
    {
        public int Id { get; } = id;
        public string Path { get; } = path;
        public SourceKind Kind { get; } = kind;
        public bool Enabled = true;
        public long Due;
        public long Revision;
        public long ChangedAt;
        public int WatchFailed;
        public bool ForceReload;
        public string[] Paths = [];
        public string Status = "queued";
        public FileSystemWatcher? Watcher;

        public void CloseWatcher()
        {
            Watcher?.Dispose();
            Watcher = null;
        }
    }

    private sealed record ScanResult(long Revision, DirectoryScan Scan, FileSystemWatcher? Watcher, bool ForceReload);
}
