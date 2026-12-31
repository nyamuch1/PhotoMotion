using System.Diagnostics;

namespace PhotoMotion.P0;

internal sealed class DisplayPlayback(string[] paths, int period, SourceCatalog? catalog, CancellationToken cancellation, string[] initialCommands) : IDisposable
{
    private WallpaperPlayback? shared = new(paths, period, cancellation, catalog?.Shuffle ?? false);
    private readonly Dictionary<string, WallpaperPlayback> individual = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int[]> assignments = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DisplaySourcePlan> sourcePlans = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> updatedPlaybackSources = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Size, PlaybackInterval> displayIntervals = [];
    private readonly Dictionary<string, PlaybackInterval> screenIntervals = new(StringComparer.OrdinalIgnoreCase);
    private Rectangle? spanBounds;
    public bool SpanDisplays { get; private set; }
    public bool ReduceVideoResolution { get; private set; }
    private readonly Dictionary<string, DisplayAppearance> displayAppearances = new(StringComparer.OrdinalIgnoreCase);
    private readonly DisplaySelection selection = new();
    private DisplayInfo[] displays = [];
    private long playlistGeneration = -1;
    private bool independent;
    private string[] startupCommands = initialCommands;
    private readonly PlaybackClock clock = new();
    private bool userPaused;
    private bool fullscreen;
    private VideoSource? legacyVideo;
    private SavedVideoAssignment[]? legacyVideoAssignments;

    public string? StartupIssue { get; private set; }
    public bool NoUsableMedia => shared?.NoUsableMedia == true;
    public IReadOnlyList<DisplayInfo> Displays => displays;
    public bool IsIndependent => independent;
    public bool WallpaperEnabled { get; private set; } = true;
    public bool IsPaused => userPaused || IsFullscreenPaused;
    public bool IsUserPaused => userPaused;
    public bool IsFullscreenPaused => fullscreen && PauseOnFullscreen;
    public PlaybackInterval DefaultInterval { get; private set; } = new(period);
    public IEnumerable<Size> IntervalResolutions => displayIntervals.Keys;
    public bool PauseOnFullscreen { get; private set; } = true;
    public event Action? SettingsChanged;
    public bool IsEnabled(string id) => selection.IsEnabled(id);
    public int[]? AssignedSources(string id) => assignments.GetValueOrDefault(id);
    public DisplaySourcePlan GetSourcePlan(string id)
    {
        if (sourcePlans.TryGetValue(id, out DisplaySourcePlan? plan))
            return plan;
        int[]? previous = AssignedSources(id);
        return new DisplaySourcePlan(previous ?? [], previous ?? [], [], UseAll: previous is null);
    }
    public DisplayAppearance GetAppearance(string id) => displayAppearances.GetValueOrDefault(id, DisplayAppearance.Default);

    public void SetAppearance(string id, DisplayAppearance appearance)
    {
        if (GetAppearance(id) == appearance)
            return;
        if (appearance == DisplayAppearance.Default)
            displayAppearances.Remove(id);
        else
            displayAppearances[id] = appearance;
        UpdatePlayers();
        SettingsChanged?.Invoke();
    }

    private DisplayTarget GetTarget(DisplayInfo display) => GetAppearance(display.Id).GetTarget(display.Bounds.Size);

    public void SetDisplayEnabled(string id, bool enabled, bool only = false)
    {
        StartupIssue = null;
        selection.Set(id, enabled, only, displays.Select(display => display.Id));
        UpdatePlayers();
        SettingsChanged?.Invoke();
    }

    public void SetDisplaySources(string id, int[]? sources)
    {
        StartupIssue = null;
        if (sourcePlans.TryGetValue(id, out DisplaySourcePlan? plan))
        {
            SetSourcePlan(id, sources is null
                ? plan with { UseAll = true }
                : plan with { Assigned = plan.Assigned.Union(sources).ToArray(), Enabled = sources, ActiveGroup = null, UseAll = false },
                activateIndependent: sources is not null);
            return;
        }
        SetAssignment(id, sources);
        if (sources is not null && !independent)
        {
            SelectMode(true);
            return;
        }
        SettingsChanged?.Invoke();
    }

    public void SetSourcePlan(string id, DisplaySourcePlan plan, bool activateIndependent = false)
    {
        sourcePlans[id] = plan;
        int[]? current = AssignedSources(id);
        int[]? next = plan.PlaybackSources;
        bool changed = current is null ? next is not null : next is null || !current.SequenceEqual(next);
        if (changed)
        {
            SetAssignment(id, next);
            if (next is { Length: 0 })
                updatedPlaybackSources.Remove(id);
            else
                updatedPlaybackSources.Add(id);
        }

        if (activateIndependent && !independent)
        {
            SelectMode(true);
            return;
        }
        if (changed && independent)
            UpdatePlayers();
        SettingsChanged?.Invoke();
    }

    public void RemoveSourceFromPlans(int id)
    {
        foreach ((string displayId, DisplaySourcePlan plan) in sourcePlans.ToArray())
        {
            if (plan.Assigned.Contains(id))
                SetSourcePlan(displayId, plan.WithoutSource(id));
        }
    }

    public void SetWallpaperEnabled(bool enabled)
    {
        if (WallpaperEnabled == enabled)
            return;

        WallpaperEnabled = enabled;
        userPaused = false;
        RefreshPause();
        UpdatePlayers();
        SettingsChanged?.Invoke();
    }

    public void EnableAllDisplays()
    {
        selection.EnableAll();
        UpdatePlayers();
        SettingsChanged?.Invoke();
    }

    private void SetAssignment(string id, int[]? sources)
    {
        int[]? previous = AssignedSources(id);
        if (previous is null ? sources is null : sources is not null && previous.SequenceEqual(sources))
            return;

        if (sources is null)
            assignments.Remove(id);
        else
            assignments[id] = sources;
        UpdateCatalogAssignments();
    }

    public void RestoreSettings(AppSettings settings, bool useSavedDefault)
    {
        selection.Restore(settings.DisabledDisplays, settings.OnlyDisplay);
        independent = settings.Independent;
        WallpaperEnabled = settings.WallpaperEnabled;
        SpanDisplays = settings.SpanDisplays;
        ReduceVideoResolution = settings.ReduceVideoResolution;
        foreach (SavedScreenInterval interval in settings.ScreenIntervals)
            screenIntervals[interval.DisplayId] = new PlaybackInterval(interval.Seconds, interval.UseMinutes);
        PauseOnFullscreen = settings.PauseOnFullscreen;
        legacyVideo = settings.LegacyVideo;
        legacyVideoAssignments = settings.VideoAssignments;
        if (useSavedDefault)
            DefaultInterval = new PlaybackInterval(settings.DurationSeconds, settings.DurationInMinutes);
        shared?.SetDuration(DefaultInterval.Seconds);
        foreach (SavedDisplayInterval interval in settings.DisplayIntervals)
            displayIntervals[new Size(interval.Width, interval.Height)] = new PlaybackInterval(interval.Seconds, interval.UseMinutes);
        foreach (SavedDisplayAppearance appearance in settings.DisplayAppearances)
            displayAppearances[appearance.DisplayId] = new DisplayAppearance(appearance.MotionEnabled, appearance.StaticLayout);
        if (catalog is not null)
        {
            SourceOption[] known = catalog.GetSources();
            foreach (SavedAssignment assignment in settings.Assignments)
            {
                var keys = (assignment.Sources ?? (assignment.Paths ?? []).Select(path => new SourceKey(path, SourceKind.Photos)).ToArray())
                    .Select(key => key.GetIdentity()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                assignments[assignment.DisplayId] = known.Where(source => keys.Contains(source.Key.GetIdentity()))
                    .Select(source => source.Id).ToArray();
            }
            foreach (SavedDisplaySourcePlan saved in settings.SourcePlans)
            {
                var plan = new DisplaySourcePlan(Resolve(saved.Assigned), Resolve(saved.Enabled),
                    saved.Groups.Select(group => new DisplaySourceGroup(group.Name, Resolve(group.Sources))).ToArray(),
                    saved.ActiveGroup, saved.UseAll);
                sourcePlans[saved.DisplayId] = plan;
                SetAssignment(saved.DisplayId, plan.PlaybackSources);
            }

            int[] Resolve(SourceKey[] keys)
            {
                var identities = keys.Select(key => key.GetIdentity()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                return known.Where(source => identities.Contains(source.Key.GetIdentity())).Select(source => source.Id).ToArray();
            }
        }
    }

    public AppSettings CaptureSettings(bool startup)
    {
        SourceOption[] sources = catalog?.GetSources() ?? [];
        SourceKey[] Keys(int[] ids) => sources.Where(source => ids.Contains(source.Id)).Select(source => source.Key).ToArray();
        return new AppSettings
        {
            Sources = sources.Select(source => new SavedSource(source.Path, source.Enabled, source.Kind)).ToArray(),
            Assignments = assignments.Where(entry => !sourcePlans.ContainsKey(entry.Key))
                .Select(entry => new SavedAssignment(entry.Key, Sources: Keys(entry.Value))).ToArray(),
            SourcePlans = sourcePlans.Select(entry => new SavedDisplaySourcePlan(entry.Key,
                Keys(entry.Value.Assigned), Keys(entry.Value.Enabled),
                entry.Value.Groups.Select(group => new SavedSourceGroup(group.Name, Keys(group.SourceIds))).ToArray(),
                entry.Value.ActiveGroup, entry.Value.UseAll)).ToArray(),
            DisabledDisplays = selection.DisabledDisplays, OnlyDisplay = selection.OnlyDisplay,
            Independent = independent, WallpaperEnabled = WallpaperEnabled, DurationSeconds = DefaultInterval.Seconds, DurationInMinutes = DefaultInterval.UseMinutes,
            DisplayIntervals = displayIntervals.Select(entry => new SavedDisplayInterval(
                entry.Key.Width, entry.Key.Height, entry.Value.Seconds, entry.Value.UseMinutes)).ToArray(),
            ScreenIntervals = screenIntervals.Select(entry => new SavedScreenInterval(
                entry.Key, entry.Value.Seconds, entry.Value.UseMinutes)).ToArray(),
            SpanDisplays = SpanDisplays, ReduceVideoResolution = ReduceVideoResolution,
            DisplayAppearances = displayAppearances.Select(entry => new SavedDisplayAppearance(
                entry.Key, entry.Value.MotionEnabled, entry.Value.StaticLayout)).ToArray(),
            Shuffle = catalog?.Shuffle ?? true,
            PauseOnFullscreen = PauseOnFullscreen, StartWithWindows = startup,
            VideoAssignments = legacyVideoAssignments,
            LegacyVideo = legacyVideo
        };
    }

    public PlaybackInterval? ResolutionInterval(Size resolution) =>
        displayIntervals.TryGetValue(resolution, out PlaybackInterval interval) ? interval : null;

    public PlaybackInterval? ScreenInterval(string id) =>
        screenIntervals.TryGetValue(id, out PlaybackInterval interval) ? interval : null;

    private int IntervalSeconds(DisplayInfo display) =>
        (ScreenInterval(display.Id) ?? ResolutionInterval(display.Bounds.Size) ?? DefaultInterval).Seconds;

    public void SetScreenInterval(string id, PlaybackInterval? interval)
    {
        if (ScreenInterval(id) == interval)
            return;
        if (interval is PlaybackInterval value)
            screenIntervals[id] = value;
        else
            screenIntervals.Remove(id);
        ApplyIntervals();
    }

    public void SetSpan(bool enabled)
    {
        if (SpanDisplays == enabled)
            return;
        SpanDisplays = enabled;
        UpdatePlayers();
        SettingsChanged?.Invoke();
    }

    public void SetVideoResolution(bool reduced)
    {
        if (ReduceVideoResolution == reduced)
            return;
        ReduceVideoResolution = reduced;
        UpdatePlayers();
        SettingsChanged?.Invoke();
    }

    public void SetInterval(Size? resolution, PlaybackInterval interval)
    {
        if (resolution is Size size)
            displayIntervals[size] = interval;
        else
            DefaultInterval = interval;
        ApplyIntervals();
    }

    public void ClearInterval(Size resolution)
    {
        if (displayIntervals.Remove(resolution))
            ApplyIntervals();
    }

    private void ApplyIntervals()
    {
        shared?.SetDuration(DefaultInterval.Seconds);
        foreach (DisplayInfo display in displays)
        {
            if (individual.TryGetValue(display.Id, out WallpaperPlayback? player))
                player.SetDuration(IntervalSeconds(display));
        }
        SettingsChanged?.Invoke();
    }

    public void SetPauseOnFullscreen(bool enabled)
    {
        if (PauseOnFullscreen == enabled)
            return;
        PauseOnFullscreen = enabled;
        RefreshPause();
        SettingsChanged?.Invoke();
    }

    public void UpdateFullscreen(bool active)
    {
        fullscreen = active;
        RefreshPause();
    }

    public void TogglePause()
    {
        userPaused = !userPaused;
        RefreshPause();
    }

    private void RefreshPause() => clock.SetPaused(IsPaused, Stopwatch.GetTimestamp());

    public void Navigate(int step, string? displayId)
    {
        if (independent && displayId is not null)
            individual.GetValueOrDefault(displayId)?.Navigate(step);
        else
            shared?.Navigate(step);
    }

    public void SetDisplays(DisplayInfo[] snapshot)
    {
        if (displays.SequenceEqual(snapshot))
            return;

        displays = snapshot;
        bool migratedVideo = ImportLegacyVideos();
        UpdatePlayers();
        if (migratedVideo)
            SettingsChanged?.Invoke();

        if (snapshot.Length > 0 && startupCommands.Length > 0)
        {
            string[] commands = startupCommands;
            startupCommands = [];
            foreach (string command in commands)
                ApplyStartupCommand(command);
        }
    }

    private bool ImportLegacyVideos()
    {
        if (catalog is null || displays.Length == 0 || (legacyVideo is null && legacyVideoAssignments is not { Length: > 0 }))
            return false;

        var bindings = new List<SavedVideoAssignment>(legacyVideoAssignments ?? []);
        if (legacyVideo is not null)
        {
            string id = selection.OnlyDisplay ?? displays.FirstOrDefault(display =>
                display.Bounds.Location == Point.Empty && IsEnabled(display.Id)).Id
                ?? displays.FirstOrDefault(display => IsEnabled(display.Id)).Id ?? displays[0].Id;
            bindings.Add(new(id, legacyVideo));
        }

        int[] defaultPhotos = catalog.GetSources().Where(source => source.Kind == SourceKind.Photos)
            .Select(source => source.Id).ToArray();
        // Previous global photo selections keep their photo sources on existing screens.
        foreach (DisplayInfo display in displays)
            assignments.TryAdd(display.Id, defaultPhotos);

        foreach (SavedVideoAssignment binding in bindings)
        {
            SourceKind kind = binding.Source.IsDirectory ? SourceKind.Videos : SourceKind.VideoFile;
            catalog.Add(binding.Source.Path, kind: kind, notify: false);
            SourceOption source = catalog.GetSources().First(option => option.Kind == kind &&
                SourceScanner.PathComparer.Equals(option.Path, binding.Source.Path));
            int[] previous = assignments.GetValueOrDefault(binding.DisplayId) ?? defaultPhotos;
            assignments[binding.DisplayId] = previous.Append(source.Id).Distinct().ToArray();
        }

        independent = true;
        legacyVideo = null;
        legacyVideoAssignments = null;
        return true;
    }

    private void UpdatePlayers()
    {
        DisplayInfo[] active = WallpaperEnabled ? displays.Where(display => IsEnabled(display.Id)).ToArray() : [];
        spanBounds = !independent && SpanDisplays && active.Length > 1
            ? active.Select(display => display.Bounds).Aggregate(Rectangle.Union) : null;
        var present = active.Where(display => !independent || !HasEmptySourcePlan(display.Id))
            .Select(display => display.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        UpdateCatalogAssignments();
        foreach (string id in individual.Keys.Where(id => !present.Contains(id)).ToArray())
        {
            individual[id].Dispose();
            individual.Remove(id);
        }

        if (active.Length == 0)
        {
            shared?.Dispose();
            shared = null;
            return;
        }

        if (independent)
        {
            shared?.Dispose();
            shared = null;
        }
        else
        {
            shared ??= new WallpaperPlayback(catalog?.Playlist ?? paths, DefaultInterval.Seconds, cancellation, catalog?.Shuffle ?? false);
            shared.ReduceVideoResolution = ReduceVideoResolution;
            IEnumerable<DisplayTarget> targets = spanBounds is Rectangle span
                ? [SpanAppearance.GetTarget(span.Size)] : active.Select(GetTarget);
            shared.SetDisplayTargets(targets.Distinct()
                .OrderBy(target => target.Size.Width).ThenBy(target => target.Size.Height).ThenBy(target => target.Layout).ToArray());
        }
        foreach (DisplayInfo display in active)
        {
            if (independent && present.Contains(display.Id) && !individual.ContainsKey(display.Id))
                individual.Add(display.Id, new WallpaperPlayback(GetPlaylist(display.Id), IntervalSeconds(display),
                    cancellation, catalog?.Shuffle ?? false));
            if (individual.TryGetValue(display.Id, out WallpaperPlayback? playback))
            {
                playback.ReduceVideoResolution = ReduceVideoResolution;
                playback.SetDuration(IntervalSeconds(display));
                playback.SetDisplayTargets([GetTarget(display)]);
            }
        }
    }

    public bool Advance()
    {
        if (!WallpaperEnabled)
            return false;

        RefreshPlaylists();
        bool newFrame = false;
        long timestamp = clock.Read(Stopwatch.GetTimestamp());

        if (independent)
        {
            foreach (WallpaperPlayback playback in individual.Values)
                newFrame |= playback.Advance(timestamp, IsPaused);
        }
        else if (shared is not null)
        {
            newFrame |= shared.Advance(timestamp, IsPaused);
            if (shared.HasFrame)
                ClearIndividual();
        }
        return newFrame;
    }

    public bool HasVisibleFrame(string id) => VisiblePlayer(id) is not null;

    public WallpaperPlayback? PlayerForDisplay(string id) => WallpaperEnabled && IsEnabled(id)
        ? independent ? individual.GetValueOrDefault(id) : shared
        : null;

    private static readonly DisplayAppearance SpanAppearance = new(false, WallpaperLayout.Fill);

    public void Paint(Graphics graphics, Rectangle area, DisplayInfo display)
    {
        WallpaperPlayback? player = VisiblePlayer(display.Id);
        if (player is null)
            return;
        if (spanBounds is not Rectangle span || player != shared)
        {
            player.Paint(graphics, area, display.Bounds.Size, GetAppearance(display.Id));
            return;
        }

        double scale = Math.Min(area.Width / (double)display.Bounds.Width, area.Height / (double)display.Bounds.Height);
        var viewport = Rectangle.FromLTRB(
            area.Left + (int)Math.Round((span.Left - display.Bounds.Left) * scale),
            area.Top + (int)Math.Round((span.Top - display.Bounds.Top) * scale),
            area.Right + (int)Math.Round((span.Right - display.Bounds.Right) * scale),
            area.Bottom + (int)Math.Round((span.Bottom - display.Bounds.Bottom) * scale));
        var state = graphics.Save();
        try
        {
            graphics.SetClip(area, System.Drawing.Drawing2D.CombineMode.Intersect);
            player.Paint(graphics, viewport, span.Size, SpanAppearance);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    public WallpaperPlayback? VisiblePlayer(string id)
    {
        if (!WallpaperEnabled || !IsEnabled(id))
            return null;

        WallpaperPlayback? own = individual.GetValueOrDefault(id);
        if (independent)
            return own is { HasFrame: true } ? own : null;
        if (shared is { HasFrame: true })
            return shared;
        return own is { HasFrame: true } ? own : null;
    }

    public bool HasAnimatedFrame(DisplayInfo display)
    {
        WallpaperPlayback? active = independent ? individual.GetValueOrDefault(display.Id) : shared;
        return active is not null && (spanBounds is Rectangle span
            ? active.HasAnimatedFrame(span.Size, SpanAppearance)
            : active.HasAnimatedFrame(display.Bounds.Size, GetAppearance(display.Id)));
    }

    private void ApplyStartupCommand(string line)
    {
        if (catalog is null)
            return;

        string[] words = line.Split((char[]?)null, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (words is ["mode", "independent"])
        {
            SelectMode(true);
            return;
        }

        if (words.Length < 3 || words[0] != "assign" || !int.TryParse(words[1], out int number) ||
            number <= 0 || number > displays.Length)
        {
            StartupIssue = "启动参数中的显示器编号无效。";
            return;
        }

        int[]? selected = null;
        if (words is not ["assign", _, "all"])
        {
            var ids = new HashSet<int>();
            foreach (string word in words[2..])
            {
                if (!int.TryParse(word, out int source) || !catalog.HasSource(source))
                {
                    StartupIssue = "启动参数中的目录编号无效。";
                    return;
                }
                ids.Add(source);
            }
            selected = ids.Order().ToArray();
        }

        string displayId = displays[number - 1].Id;
        if (sourcePlans.TryGetValue(displayId, out DisplaySourcePlan? plan))
        {
            SetSourcePlan(displayId, selected is null ? plan with { UseAll = true } :
                plan with { Assigned = plan.Assigned.Union(selected).ToArray(), Enabled = selected, ActiveGroup = null, UseAll = false });
        }
        else
        {
            SetAssignment(displayId, selected);
            SettingsChanged?.Invoke();
        }
    }

    public void SelectMode(bool useIndependent)
    {
        if (independent == useIndependent)
            return;

        independent = useIndependent;
        if (!independent)
        {
            foreach (WallpaperPlayback playback in individual.Values)
                playback.SuspendPreload();
        }
        UpdatePlayers();

        SettingsChanged?.Invoke();
    }

    private string[] GetPlaylist(string displayId) =>
        catalog is null ? paths : assignments.ContainsKey(displayId)
            ? catalog.GetDisplayPlaylist(displayId) : catalog.Playlist;

    private bool HasEmptySourcePlan(string displayId) =>
        sourcePlans.ContainsKey(displayId) && AssignedSources(displayId) is { Length: 0 };

    private void UpdateCatalogAssignments()
    {
        catalog?.SetAssignments(WallpaperEnabled && independent
            ? assignments.Where(entry => IsEnabled(entry.Key) && displays.Any(display =>
                StringComparer.OrdinalIgnoreCase.Equals(display.Id, entry.Key)))
            : []);
    }

    private void RefreshPlaylists()
    {
        if (catalog is null || playlistGeneration == catalog.PlaylistGeneration)
            return;
        playlistGeneration = catalog.PlaylistGeneration;
        shared?.SetPlaylist(catalog.Playlist, catalog.Shuffle);
        foreach ((string id, WallpaperPlayback playback) in individual)
        {
            string[] playlist = GetPlaylist(id);
            playback.SetPlaylist(playlist, catalog.Shuffle);
            if (independent && playlist.Length > 0 && updatedPlaybackSources.Remove(id))
                playback.SwitchToPlaylist();
        }
    }

    private void ClearIndividual()
    {
        foreach (WallpaperPlayback playback in individual.Values)
            playback.Dispose();
        individual.Clear();
    }

    public void Dispose()
    {
        shared?.Dispose();
        ClearIndividual();
    }
}
