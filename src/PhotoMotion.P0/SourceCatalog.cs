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
    private long queueRevision;
    private long appliedQueueRevision;
    private long mediaRevision;
    private long appliedMediaRevision;
    private Task<PlaylistResult>? pendingPlaylist;
    private Dictionary<string, int[]> assignments = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, int[]> appliedAssignments = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string[]> displayPlaylists = new(StringComparer.OrdinalIgnoreCase);

    public string[] Playlist { get; private set; } = [];
    public bool Shuffle { get; private set; } = true;
    public long PlaylistGeneration => appliedQueueRevision;
    public event Action? SettingsChanged;

    public bool HasSource(int id) => sources.Any(source => source.Id == id);

    public SourceOption[] GetSources() => sources.Select(source =>
        new SourceOption(source.Id, source.Path, source.Enabled, source.Paths.Length,
            source == scanning ? "scanning" : source.Status, source.Kind)).ToArray();

    public IReadOnlyList<string>? GetPhotoPaths(int id) =>
        sources.Find(source => source.Id == id && source.Kind == SourceKind.Photos && source.Status == "ready")?.Paths;

    public void SetShuffle(bool enabled)
    {
        if (Shuffle == enabled)
            return;
        Shuffle = enabled;
        MarkMediaChanged();
        SettingsChanged?.Invoke();
    }

    public void SetAssignments(IEnumerable<KeyValuePair<string, int[]>> requested)
    {
        var next = new Dictionary<string, int[]>(requested, StringComparer.OrdinalIgnoreCase);
        if (next.Count == assignments.Count && next.All(entry =>
                assignments.TryGetValue(entry.Key, out int[]? previous) && previous.SequenceEqual(entry.Value)))
            return;

        assignments = next;
        queueRevision++;
    }

    public string[] GetDisplayPlaylist(string id) =>
        assignments.TryGetValue(id, out int[]? requested) && appliedAssignments.TryGetValue(id, out int[]? applied) &&
        requested.SequenceEqual(applied) ? displayPlaylists.GetValueOrDefault(id) ?? [] : [];

    public bool Add(string path, bool enabled = true, SourceKind kind = SourceKind.Photos, bool notify = true) =>
        TryAdd(path, kind, out _, enabled, notify);

    public bool TryAdd(string path, SourceKind kind, out int id, bool enabled = true, bool notify = true)
    {
        id = 0;
        SourceKey? key = SourceKey.Normalize(path, kind);
        if (key is null || sources.Any(source => source.Kind == kind && SourceScanner.PathComparer.Equals(source.Path, key.Path)))
            return false;

        id = nextId++;
        sources.Add(new Source(id, key.Path, kind) { Enabled = enabled });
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
            MarkMediaChanged();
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

    public void RefreshScanCache()
    {
        foreach (Source source in sources)
        {
            if (source.Enabled)
                ChangeSource(source.Id, "rescan");
            else
                source.Paths = [];
        }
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

        PollPlaylists();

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
        string[] previousPaths = due.Paths;
        pending = Task.Run(() => Scan(due, previousPaths, revision, needsWatcher, forceReload, token), token);
    }

    private void PollPlaylists()
    {
        if (pendingPlaylist?.IsCompleted == true)
        {
            PlaylistResult result = pendingPlaylist.GetAwaiter().GetResult();
            pendingPlaylist = null;
            if (result.Revision == queueRevision)
            {
                Playlist = result.All;
                displayPlaylists = result.ByDisplay;
                appliedQueueRevision = result.Revision;
                appliedMediaRevision = result.MediaRevision;
                appliedAssignments = result.Assignments;
            }
        }

        if (pendingPlaylist is not null || appliedQueueRevision == queueRevision || cancellation.IsCancellationRequested)
            return;

        // The scanner publishes immutable arrays. Snapshot the references before leaving the message loop.
        var enabled = sources.Where(source => source.Enabled).Select(source => (source.Id, source.Paths)).ToArray();
        var requested = assignments;
        bool shuffle = Shuffle;
        long revision = queueRevision;
        long media = mediaRevision;
        bool mediaChanged = media != appliedMediaRevision;
        string[] previousAll = Playlist;
        var previousAssignments = appliedAssignments;
        var previousPlaylists = displayPlaylists;
        pendingPlaylist = Task.Run(() =>
        {
            Random? random = shuffle ? Random.Shared : null;
            string[] all = mediaChanged ? SourceScanner.Mix(enabled.Select(source => source.Paths), random) : previousAll;
            var byDisplay = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach ((string displayId, int[] ids) in requested)
            {
                if (!mediaChanged && previousAssignments.TryGetValue(displayId, out int[]? previous) &&
                    previous.SequenceEqual(ids) && previousPlaylists.TryGetValue(displayId, out string[]? cached))
                    byDisplay[displayId] = cached;
                else
                    byDisplay[displayId] = SourceScanner.Mix(enabled.Where(source => ids.Contains(source.Id))
                        .Select(source => source.Paths), random);
            }
            return new PlaylistResult(revision, media, requested, all, byDisplay);
        });
    }

    private void MarkMediaChanged()
    {
        mediaRevision++;
        queueRevision++;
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
        if (result.PathsChanged || result.ForceReload && result.Scan.Status == "ready")
            MarkMediaChanged();
        source.Paths = result.Scan.Paths;
        source.Status = result.Scan.Status;
    }

    private static ScanResult Scan(Source source, string[] previousPaths, long revision, bool needsWatcher, bool forceReload, CancellationToken token)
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
            bool pathsChanged = !previousPaths.SequenceEqual(scan.Paths, SourceScanner.PathComparer);
            return new(revision, scan, watcher, forceReload, pathsChanged);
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

    private sealed record PlaylistResult(long Revision, long MediaRevision, Dictionary<string, int[]> Assignments,
        string[] All, Dictionary<string, string[]> ByDisplay);
    private sealed record ScanResult(long Revision, DirectoryScan Scan, FileSystemWatcher? Watcher, bool ForceReload, bool PathsChanged);
}
