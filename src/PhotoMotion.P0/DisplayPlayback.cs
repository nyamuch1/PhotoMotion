using System.Diagnostics;

namespace PhotoMotion.P0;

internal sealed class DisplayPlayback(string[] paths, int period, SourceCatalog? catalog, CancellationToken cancellation, string[] initialCommands) : IDisposable
{
    private PhotoPlayback? shared = new(paths, period, cancellation);
    private readonly Dictionary<string, PhotoPlayback> individual = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int[]> assignments = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Size, PlaybackInterval> displayIntervals = [];
    private readonly Dictionary<string, DisplayAppearance> displayAppearances = new(StringComparer.OrdinalIgnoreCase);
    private readonly DisplaySelection selection = new();
    private DisplayInfo[] displays = [];
    private string[]? lastPlaylist;
    private bool independent;
    private string[] startupCommands = initialCommands;
    private readonly PlaybackClock clock = new();
    private bool userPaused;
    private bool fullscreen;

    public string? StartupIssue { get; private set; }
    public bool NoUsablePhotos => shared?.NoUsablePhotos == true;
    public IReadOnlyList<DisplayInfo> Displays => displays;
    public bool IsIndependent => independent;
    public bool IsPaused => clock.IsPaused;
    public bool IsUserPaused => userPaused;
    public bool IsFullscreenPaused => fullscreen && PauseOnFullscreen;
    public PlaybackInterval DefaultInterval { get; private set; } = new(period);
    public IEnumerable<Size> IntervalResolutions => displayIntervals.Keys;
    public bool PauseOnFullscreen { get; private set; } = true;
    public event Action? SettingsChanged;
    public bool IsEnabled(string id) => selection.IsEnabled(id);
    public int[]? AssignedSources(string id) => assignments.GetValueOrDefault(id);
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
        SetAssignment(id, sources);
        if (sources is not null && IsEnabled(id) && !independent)
        {
            SelectMode(true);
            return;
        }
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
        if (individual.Remove(id, out PhotoPlayback? player))
        {
            player.Dispose();
            UpdatePlayers();
        }
    }

    public void RestoreSettings(AppSettings settings, bool useSavedDefault)
    {
        selection.Restore(settings.DisabledDisplays, settings.OnlyDisplay);
        independent = settings.Independent;
        PauseOnFullscreen = settings.PauseOnFullscreen;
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
                assignments[assignment.DisplayId] = known.Where(source =>
                    assignment.Paths.Contains(source.Path, SourceScanner.PathComparer)).Select(source => source.Id).ToArray();
        }
    }

    public AppSettings CaptureSettings(bool startup)
    {
        SourceOption[] sources = catalog?.GetSources() ?? [];
        return new AppSettings
        {
            Sources = sources.Select(source => new SavedSource(source.Path, source.Enabled)).ToArray(),
            Assignments = assignments.Select(entry => new SavedAssignment(entry.Key,
                sources.Where(source => entry.Value.Contains(source.Id)).Select(source => source.Path).ToArray())).ToArray(),
            DisabledDisplays = selection.DisabledDisplays, OnlyDisplay = selection.OnlyDisplay,
            Independent = independent, DurationSeconds = DefaultInterval.Seconds, DurationInMinutes = DefaultInterval.UseMinutes,
            DisplayIntervals = displayIntervals.Select(entry => new SavedDisplayInterval(
                entry.Key.Width, entry.Key.Height, entry.Value.Seconds, entry.Value.UseMinutes)).ToArray(),
            DisplayAppearances = displayAppearances.Select(entry => new SavedDisplayAppearance(
                entry.Key, entry.Value.MotionEnabled, entry.Value.StaticLayout)).ToArray(),
            Shuffle = catalog?.Shuffle ?? true,
            PauseOnFullscreen = PauseOnFullscreen, StartWithWindows = startup
        };
    }

    public PlaybackInterval? ResolutionInterval(Size resolution) =>
        displayIntervals.TryGetValue(resolution, out PlaybackInterval interval) ? interval : null;

    private int IntervalSeconds(Size resolution) => (ResolutionInterval(resolution) ?? DefaultInterval).Seconds;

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
            if (individual.TryGetValue(display.Id, out PhotoPlayback? player))
                player.SetDuration(IntervalSeconds(display.Bounds.Size));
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

    private void RefreshPause() => clock.SetPaused(userPaused || IsFullscreenPaused, Stopwatch.GetTimestamp());

    public void Navigate(int step)
    {
        if (independent)
        {
            foreach (PhotoPlayback player in individual.Values)
                player.Navigate(step);
        }
        else
        {
            shared?.Navigate(step);
        }
    }

    public void SetDisplays(DisplayInfo[] snapshot)
    {
        if (displays.SequenceEqual(snapshot))
            return;

        displays = snapshot;
        UpdatePlayers();

        if (snapshot.Length > 0 && startupCommands.Length > 0)
        {
            string[] commands = startupCommands;
            startupCommands = [];
            foreach (string command in commands)
                ApplyStartupCommand(command);
        }
    }

    private void UpdatePlayers()
    {
        DisplayInfo[] active = displays.Where(display => IsEnabled(display.Id)).ToArray();
        var present = active.Select(display => display.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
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
            shared ??= new PhotoPlayback(catalog?.Playlist ?? paths, DefaultInterval.Seconds, cancellation);
            shared.SetDisplayTargets(active.Select(GetTarget).Distinct()
                .OrderBy(target => target.Size.Width).ThenBy(target => target.Size.Height).ThenBy(target => target.Layout).ToArray());
        }
        foreach (DisplayInfo display in active)
        {
            if (independent && !individual.ContainsKey(display.Id))
                individual.Add(display.Id, new PhotoPlayback(GetPlaylist(display.Id), IntervalSeconds(display.Bounds.Size), cancellation));
            if (individual.TryGetValue(display.Id, out PhotoPlayback? playback))
            {
                playback.SetDuration(IntervalSeconds(display.Bounds.Size));
                playback.SetDisplayTargets([GetTarget(display)]);
            }
        }
    }

    public bool Advance()
    {
        RefreshPlaylists();
        long timestamp = clock.Read(Stopwatch.GetTimestamp());

        bool newFrame = false;
        if (independent)
        {
            foreach (PhotoPlayback playback in individual.Values)
                newFrame |= playback.Advance(timestamp, IsPaused);
        }
        else if (shared is not null)
        {
            newFrame = shared.Advance(timestamp, IsPaused);
            if (shared.HasFrame)
                ClearIndividual();
        }
        return newFrame;
    }

    public PhotoPlayback? VisiblePlayer(string id)
    {
        if (!IsEnabled(id))
            return null;

        PhotoPlayback? own = individual.GetValueOrDefault(id);
        if (independent)
            return own is { HasFrame: true } ? own : null;
        if (shared is { HasFrame: true })
            return shared;
        return own is { HasFrame: true } ? own : null;
    }

    public bool HasAnimatedFrame(DisplayInfo display)
    {
        PhotoPlayback? active = independent ? individual.GetValueOrDefault(display.Id) : shared;
        return active is not null && active.HasAnimatedFrame(display.Bounds.Size, GetAppearance(display.Id));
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

        SetAssignment(displays[number - 1].Id, selected);
        SettingsChanged?.Invoke();
    }

    public void SelectMode(bool useIndependent)
    {
        if (independent == useIndependent)
            return;

        independent = useIndependent;
        if (!independent)
        {
            foreach (PhotoPlayback playback in individual.Values)
                playback.SuspendPreload();
        }
        UpdatePlayers();

        SettingsChanged?.Invoke();
    }

    private string[] GetPlaylist(string displayId) =>
        catalog is null ? paths : assignments.TryGetValue(displayId, out int[]? ids)
            ? catalog.CreatePlaylist(ids) : catalog.Playlist;

    private void RefreshPlaylists()
    {
        if (catalog is null || ReferenceEquals(lastPlaylist, catalog.Playlist))
            return;
        lastPlaylist = catalog.Playlist;
        shared?.SetPlaylist(catalog.Playlist);
        foreach ((string id, PhotoPlayback playback) in individual)
            playback.SetPlaylist(GetPlaylist(id));
    }

    private void ClearIndividual()
    {
        foreach (PhotoPlayback playback in individual.Values)
            playback.Dispose();
        individual.Clear();
    }

    public void Dispose()
    {
        shared?.Dispose();
        ClearIndividual();
    }
}
