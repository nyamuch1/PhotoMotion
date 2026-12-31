using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhotoMotion.P0;

internal sealed record SavedSource(string Path, bool Enabled = true, SourceKind Kind = SourceKind.Photos);
internal sealed record SavedAssignment(string DisplayId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Paths = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SourceKey[]? Sources = null);
internal sealed record SavedSourceGroup(string Name, SourceKey[] Sources);
internal sealed record SavedDisplaySourcePlan(string DisplayId, SourceKey[] Assigned, SourceKey[] Enabled,
    SavedSourceGroup[] Groups, string? ActiveGroup, bool UseAll);
internal sealed record SavedDisplayInterval(int Width, int Height, int Seconds, bool UseMinutes);
internal sealed record SavedScreenInterval(string DisplayId, int Seconds, bool UseMinutes);
internal sealed record SavedDisplayAppearance(string DisplayId, bool MotionEnabled = true, WallpaperLayout StaticLayout = WallpaperLayout.Auto);
internal sealed record SavedVideoAssignment(string DisplayId, VideoSource Source);
internal sealed record AppSettings
{
    public AppSettings() { }

    public const int CurrentVersion = 9;
    public int Version { get; init; } = CurrentVersion;
    public SavedSource[] Sources { get; init; } = [];
    public SavedAssignment[] Assignments { get; init; } = [];
    public SavedDisplaySourcePlan[] SourcePlans { get; init; } = [];
    public string[] DisabledDisplays { get; init; } = [];
    public string? OnlyDisplay { get; init; }
    public bool Independent { get; init; }
    public bool WallpaperEnabled { get; init; } = true;
    public int DurationSeconds { get; init; } = PlaybackInterval.DefaultSeconds;
    public bool DurationInMinutes { get; init; }
    public SavedDisplayInterval[] DisplayIntervals { get; init; } = [];
    public SavedScreenInterval[] ScreenIntervals { get; init; } = [];
    public bool SpanDisplays { get; init; }
    public bool DarkSettings { get; init; }
    public bool SoftwarePreview { get; init; }
    public bool ReduceVideoResolution { get; init; }
    public SavedDisplayAppearance[] DisplayAppearances { get; init; } = [];
    public bool Shuffle { get; init; } = true;
    public bool PauseOnFullscreen { get; init; } = true;
    public bool StartWithWindows { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SavedVideoAssignment[]? VideoAssignments { get; init; }
    [JsonPropertyName("video")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public VideoSource? LegacyVideo { get; init; }
}

internal sealed class SettingsStore(string directory)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true
    };
    private readonly string path = Path.Combine(directory, "settings.json");
    private bool preserveInvalid;
    private bool readOnly;
    public string Status { get; private set; } = "";

    public AppSettings Load()
    {
        bool hasPrimary = TryRead(path, out AppSettings? primary, out bool future);
        if (future)
        {
            readOnly = true;
            Status = "配置版本较新。本次修改仅在运行中有效。";
            return new AppSettings();
        }

        bool hasBackup = TryRead(path + ".bak", out AppSettings? backup, out bool futureBackup);
        if (futureBackup)
        {
            readOnly = true;
            Status = "备份配置版本较新。本次修改仅在运行中有效。";
            return primary ?? new AppSettings();
        }
        if (hasPrimary)
            return primary!;

        preserveInvalid = File.Exists(path);
        if (hasBackup)
        {
            Status = "已从备份恢复设置。";
            return backup!;
        }

        if (preserveInvalid)
            Status = "设置文件损坏，已加载默认设置。";
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        if (readOnly)
            throw new InvalidOperationException("配置版本较新，无法保存到此文件。");

        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $"settings-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings, Json);
                stream.Flush(flushToDisk: true);
            }

            if (preserveInvalid && File.Exists(path))
                File.Move(path, path + $".corrupt-{Guid.NewGuid():N}");

            if (File.Exists(path))
                File.Replace(temporary, path, path + ".bak", ignoreMetadataErrors: true);
            else
                File.Move(temporary, path);
            preserveInvalid = false;
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static bool TryRead(string file, out AppSettings? settings, out bool future)
    {
        future = false;
        settings = null;
        try
        {
            using var stream = File.OpenRead(file);
            using JsonDocument document = JsonDocument.Parse(stream);
            JsonElement root = document.RootElement;
            int version = root.GetProperty("version").GetInt32();
            if (version > AppSettings.CurrentVersion)
            {
                future = true;
                return false;
            }

            settings = version switch
            {
                1 => Migrate(root),
                2 or 3 or 4 or 5 or 6 or 7 or 8 or AppSettings.CurrentVersion => root.Deserialize<AppSettings>(Json),
                _ => null
            };
            if (settings is null)
                return false;

            settings = Validate(settings);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
            InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static AppSettings Validate(AppSettings settings)
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sources = new List<SavedSource>();
        foreach (SavedSource source in settings.Sources ?? [])
        {
            if (source is not null && NormalizeKey(source.Path, source.Kind) is SourceKey key && known.Add(key.GetIdentity()))
                sources.Add(source with { Path = key.Path, Enabled = true });
        }
        var videoDisplays = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var videoDirectories = new HashSet<string>(SourceScanner.PathComparer);
        var videoAssignments = new List<SavedVideoAssignment>();
        foreach (SavedVideoAssignment assignment in settings.VideoAssignments ?? [])
        {
            if (assignment is null || string.IsNullOrWhiteSpace(assignment.DisplayId) ||
                VideoSource.Validate(assignment.Source) is not VideoSource video || videoDisplays.Contains(assignment.DisplayId) ||
                (video.IsDirectory && !videoDirectories.Add(video.Path)))
                continue;

            videoDisplays.Add(assignment.DisplayId);
            videoAssignments.Add(assignment with { Source = video });
        }
        return settings with
        {
            Version = AppSettings.CurrentVersion,
            LegacyVideo = videoAssignments.Count == 0 ? VideoSource.Validate(settings.LegacyVideo) : null,
            VideoAssignments = videoAssignments.Count == 0 ? null : videoAssignments.ToArray(),
            Sources = sources.ToArray(),
            Assignments = (settings.Assignments ?? [])
                .Where(item => item is not null && !string.IsNullOrWhiteSpace(item.DisplayId))
                .Select(item => new SavedAssignment(item.DisplayId, Sources: FilterKeys(item.Sources ??
                    (item.Paths ?? []).Select(path => new SourceKey(path, SourceKind.Photos)).ToArray(), known)))
                .DistinctBy(item => item.DisplayId, StringComparer.OrdinalIgnoreCase).ToArray(),
            SourcePlans = (settings.SourcePlans ?? [])
                .Where(plan => plan is not null && !string.IsNullOrWhiteSpace(plan.DisplayId))
                .Select(plan => ValidateSourcePlan(plan, known))
                .DistinctBy(plan => plan.DisplayId, StringComparer.OrdinalIgnoreCase).ToArray(),
            DisabledDisplays = (settings.DisabledDisplays ?? []).Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            DurationSeconds = PlaybackInterval.IsValid(settings.DurationSeconds)
                ? settings.DurationSeconds : PlaybackInterval.DefaultSeconds,
            DisplayIntervals = (settings.DisplayIntervals ?? [])
                .Where(item => item is not null && item.Width > 0 && item.Height > 0 && PlaybackInterval.IsValid(item.Seconds))
                .DistinctBy(item => (item.Width, item.Height)).ToArray(),
            ScreenIntervals = (settings.ScreenIntervals ?? [])
                .Where(item => item is not null && !string.IsNullOrWhiteSpace(item.DisplayId) && PlaybackInterval.IsValid(item.Seconds))
                .DistinctBy(item => item.DisplayId, StringComparer.OrdinalIgnoreCase).ToArray(),
            DisplayAppearances = (settings.DisplayAppearances ?? [])
                .Where(item => item is not null && !string.IsNullOrWhiteSpace(item.DisplayId))
                .Select(item => Enum.IsDefined(item.StaticLayout) ? item : item with { StaticLayout = WallpaperLayout.Auto })
                .DistinctBy(item => item.DisplayId, StringComparer.OrdinalIgnoreCase).ToArray()
        };
    }

    private static SavedDisplaySourcePlan ValidateSourcePlan(SavedDisplaySourcePlan plan, HashSet<string> known)
    {
        SourceKey[] assigned = FilterKeys(plan.Assigned, known);
        var allowed = assigned.Select(key => key.GetIdentity()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        SavedSourceGroup[] groups = (plan.Groups ?? [])
            .Where(group => group is not null && !string.IsNullOrWhiteSpace(group.Name) &&
                group.Name.Trim().Length <= DisplaySourcePlan.MaximumGroupNameLength)
            .Select(group => new SavedSourceGroup(group.Name.Trim(), FilterKeys(group.Sources, allowed)))
            .DistinctBy(group => group.Name, DisplaySourcePlan.GroupNames).ToArray();
        string? active = groups.FirstOrDefault(group =>
            DisplaySourcePlan.GroupNames.Equals(group.Name, plan.ActiveGroup?.Trim()))?.Name;
        return plan with { Assigned = assigned, Enabled = FilterKeys(plan.Enabled, allowed), Groups = groups, ActiveGroup = active };
    }

    private static SourceKey[] FilterKeys(SourceKey[]? keys, HashSet<string> known) =>
        (keys ?? []).Where(key => key is not null).Select(key => NormalizeKey(key.Path, key.Kind)).OfType<SourceKey>()
            .Where(key => known.Contains(key.GetIdentity())).DistinctBy(key => key.GetIdentity(), StringComparer.OrdinalIgnoreCase).ToArray();

    private static SourceKey? NormalizeKey(string path, SourceKind kind) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) ? SourceKey.Normalize(path, kind) : null;

    private static AppSettings Migrate(JsonElement root)
    {
        var sources = new List<SavedSource>();
        var sourceIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("sources", out JsonElement input))
        {
            foreach (JsonElement entry in input.EnumerateArray())
            {
                if (!entry.TryGetProperty("path", out JsonElement pathValue) || pathValue.GetString() is not string sourcePath)
                    continue;
                bool enabled = !entry.TryGetProperty("enabled", out JsonElement value) || value.GetBoolean();
                sources.Add(new SavedSource(sourcePath, enabled));
                if (entry.TryGetProperty("id", out JsonElement id) && id.GetString() is string key)
                    sourceIds[key] = sourcePath;
            }
        }

        var assignments = new List<SavedAssignment>();
        bool independent = false;
        if (root.TryGetProperty("display", out JsonElement display))
        {
            independent = display.TryGetProperty("mode", out JsonElement mode) && mode.GetString() == "independent";
            if (display.TryGetProperty("assignments", out JsonElement bindings))
            {
                foreach (JsonProperty binding in bindings.EnumerateObject())
                {
                    IEnumerable<JsonElement> ids = binding.Value.ValueKind == JsonValueKind.Array
                        ? binding.Value.EnumerateArray().ToArray()
                        : [binding.Value];
                    string[] paths = ids.Where(id => id.ValueKind == JsonValueKind.String)
                        .Select(id => sourceIds.GetValueOrDefault(id.GetString()!)).OfType<string>().ToArray();
                    assignments.Add(new SavedAssignment(binding.Name, paths));
                }
            }
        }

        bool shuffle = true;
        int duration = PlaybackInterval.DefaultSeconds;
        if (root.TryGetProperty("playback", out JsonElement playback))
        {
            shuffle = !playback.TryGetProperty("order", out JsonElement order) || order.GetString() != "sequential";
            if (playback.TryGetProperty("durationSeconds", out JsonElement value))
                duration = value.GetInt32();
        }

        bool pause = true, startup = false;
        if (root.TryGetProperty("system", out JsonElement system))
        {
            if (system.TryGetProperty("pauseOnFullscreen", out JsonElement fullscreen))
                pause = fullscreen.GetBoolean();
            if (system.TryGetProperty("startWithWindows", out JsonElement launch))
                startup = launch.GetBoolean();
        }

        return new AppSettings
        {
            Sources = sources.ToArray(), Assignments = assignments.ToArray(), Independent = independent,
            DurationSeconds = duration, Shuffle = shuffle, PauseOnFullscreen = pause, StartWithWindows = startup
        };
    }
}
