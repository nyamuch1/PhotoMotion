using System.Diagnostics;
using System.Drawing.Imaging;
using PhotoMotion.P0;

// A 3 × 2 lossless image with a semitransparent blue corner and EXIF orientation 6.
const string webp = "UklGRlIAAABXRUJQVlA4WAoAAAAYAAAAAgAAAQAAVlA4TBMAAAAvAkAAEA8Q+z//D/yPChMQ0f8IAEVYSUYYAAAASUkqAAgAAAABABIBAwABAAAABgAAAAAA";
DirectoryInfo temporary = Directory.CreateTempSubdirectory("PhotoMotion-decoder-");
try
{
    string bad = Path.Combine(temporary.FullName, "broken.webp");
    string good = Path.Combine(temporary.FullName, "照片.WEBP");
    string png = Path.Combine(temporary.FullName, "fallback.png");
    File.WriteAllBytes(good, Convert.FromBase64String(webp));
    File.WriteAllBytes(bad, "RIFF\0\0\0\0WEBP"u8.ToArray());
    using (var sample = new Bitmap(2, 3))
        sample.Save(png, ImageFormat.Png);

    var target = new DisplayTarget(new Size(2, 3), WallpaperLayout.Fill);
    DirectoryScan scan = SourceScanner.Scan(temporary.FullName, CancellationToken.None);
    Check(scan.Paths.ToHashSet().SetEquals([good, bad, png]), "Supported files enter the directory queue");
    using Photo? photo = await PhotoLoader.LoadOne(good, null, [target], CancellationToken.None);
    Check(photo is not null && photo.Path == good && photo.SourceSize == new Size(2, 3),
        "WebP applies EXIF before sizing");
    Color corner = photo!.ForDisplay(target).Bitmap.GetPixel(1, 0);
    Check(corner.B > corner.R && corner.A == 255, "WebP alpha is composited and its blue corner is rotated");
    using Bitmap? thumbnail = await PhotoLoader.LoadThumbnail(good, new Size(384, 216), CancellationToken.None);
    Check(thumbnail?.Size == new Size(2, 3) && thumbnail.GetPixel(1, 0).B > thumbnail.GetPixel(1, 0).R,
        "Gallery thumbnails honor EXIF orientation without enlarging a small image");
    Check(await PhotoLoader.LoadThumbnail(bad, new Size(384, 216), CancellationToken.None) is null,
        "Invalid images can be skipped by the gallery");
    using var wallpaper = new WallpaperPlayback([bad, png], 4, CancellationToken.None);
    wallpaper.SetDisplayTargets([target]);
    var timer = Stopwatch.StartNew();
    while (!wallpaper.HasFrame && timer.Elapsed < TimeSpan.FromSeconds(5))
    {
        wallpaper.Advance(Stopwatch.GetTimestamp(), paused: false);
        Thread.Sleep(10);
    }
    Check(wallpaper.CurrentName == Path.GetFileName(png), "Corrupt WebP does not prevent an existing format from playing");
    Console.WriteLine("Passed WebP scan, alpha, EXIF, corrupt input, gallery thumbnails and PNG fallback checks.");
    CheckMediaAssignments(temporary.FullName);
    CheckPlaybackGroups(temporary.FullName);
}
finally
{
    temporary.Delete(recursive: true);
}

static void Check(bool condition, string description)
{
    if (!condition)
        throw new InvalidOperationException(description);
}

static void CheckPlaybackGroups(string directory)
{
    using var catalog = new SourceCatalog(CancellationToken.None);
    using var playback = new DisplayPlayback([], 300, catalog, CancellationToken.None, []);
    using var service = new SettingsService(playback, catalog, null, new AppSettings(), () => { }, () => { }, () => null);
    var first = new DisplayInfo("first", "first", new Rectangle(0, 0, 80, 48), 100);
    var second = new DisplayInfo("second", "second", new Rectangle(-48, 0, 48, 80), 100);
    playback.SetDisplays([first, second]);
    playback.SelectMode(true);
    catalog.SetShuffle(false);
    int forest = AddFolder("Forest");
    int city = AddFolder("City");

    service.SetSourceAssignment(first.Id, forest, assign: true);
    service.SetSourceAssignment(first.Id, city, assign: true);
    service.SetSourceAssignment(second.Id, city, assign: true);
    Check(playback.GetSourcePlan(first.Id).Assigned.SequenceEqual([forest, city]) &&
        playback.PlayerForDisplay(first.Id) is null && playback.PlayerForDisplay(second.Id) is null,
        "Folder assignment alone leaves both managed screens without a playing directory");

    service.SetPlaybackDirectory(first.Id, forest, enabled: true);
    service.SetPlaybackDirectory(second.Id, city, enabled: true);
    WaitFor(() => Showing(first, "Forest") && Showing(second, "City"), "Enable one directory per screen");
    Check(service.CreatePlaybackGroup(first.Id, "风景") && service.CreatePlaybackGroup(first.Id, "夜景"), "Create independent style groups");
    Check(!service.CreatePlaybackGroup(first.Id, "风景"), "Reject duplicate group names on the same screen");
    service.SetPlaybackGroupMembership(first.Id, "风景", forest, included: true);
    service.ActivatePlaybackGroup(first.Id, "夜景");
    Check(playback.GetSourcePlan(first.Id).ActiveGroup is null && Showing(first, "Forest"),
        "An empty group cannot override current playback");

    service.ActivatePlaybackGroup(first.Id, "风景");
    service.SetPlaybackGroupMembership(first.Id, "夜景", city, included: true);
    Check(playback.AssignedSources(first.Id)!.SequenceEqual([forest]), "Editing another group preserves the active group's playback");
    Check(!playback.GetSourcePlan(first.Id).Enabled.Contains(city), "City is deliberately absent from the manual list");
    service.ActivatePlaybackGroup(first.Id, "夜景");
    WaitFor(() => Showing(first, "City"), "Play the selected group's own directory even though it is absent from the manual list");
    Check(Showing(second, "City") && playback.GetSourcePlan(second.Id).Groups.Length == 0, "Keep the second display independent");

    var store = new SettingsStore(Path.Combine(directory, "source-groups-settings"));
    store.Save(playback.CaptureSettings(false));
    AppSettings settings = store.Load();
    using var reordered = new SourceCatalog(CancellationToken.None);
    foreach (SavedSource source in settings.Sources.Reverse())
        reordered.Add(source.Path, kind: source.Kind);
    using var restored = new DisplayPlayback([], 300, reordered, CancellationToken.None, []);
    restored.RestoreSettings(settings, useSavedDefault: true);
    restored.SetDisplays([second, first]);
    DisplaySourcePlan restoredPlan = restored.GetSourcePlan(first.Id);
    Check(restoredPlan.ActiveGroup == "夜景" && restoredPlan.Assigned.Length == 2 && restoredPlan.Enabled.Length == 1 &&
        reordered.GetSources().Single(source => source.Id == restoredPlan.PlaybackSources!.Single()).Path == Path.Combine(directory, "City"),
        "Restore separate manual and group directories by stable path and display ID");

    service.SetPlaybackGroupMembership(first.Id, "夜景", city, included: false);
    Check(playback.PlayerForDisplay(first.Id) is null && Showing(second, "City"),
        "Disabling the last active directory withdraws wallpaper from only that display");
    service.SetPlaybackGroupMembership(first.Id, "夜景", city, included: true);
    service.SetSourceAssignment(first.Id, city, assign: false);
    Check(playback.GetSourcePlan(first.Id).FindGroup("夜景")!.SourceIds.Length == 0, "Unassignment removes group membership");
    service.DeletePlaybackGroup(first.Id, "夜景");
    Check(playback.GetSourcePlan(first.Id).ActiveGroup is null &&
        playback.AssignedSources(first.Id)!.SequenceEqual([forest]), "Deleting the active group falls back to the enabled directory list");
    Console.WriteLine("Passed separate directory assignment, playback eligibility, style groups, screen isolation, and settings restoration checks.");

    int AddFolder(string name)
    {
        string folder = Path.Combine(directory, name);
        Directory.CreateDirectory(folder);
        using var bitmap = new Bitmap(40, 40);
        bitmap.Save(Path.Combine(folder, name + ".bmp"), ImageFormat.Bmp);
        Check(catalog.TryAdd(folder, SourceKind.Photos, out int id), "Add playback source");
        return id;
    }

    bool Showing(DisplayInfo display, string name) => playback.PlayerForDisplay(display.Id)?.CurrentName == name + ".bmp";

    void WaitFor(Func<bool> predicate, string description)
    {
        var timer = Stopwatch.StartNew();
        while (!predicate() && timer.Elapsed < TimeSpan.FromSeconds(8))
        {
            catalog.Poll();
            playback.Advance();
            Thread.Sleep(10);
        }
        Check(predicate(), description);
    }
}

static void CheckMediaAssignments(string directory)
{
    using var catalog = new SourceCatalog(CancellationToken.None);
    catalog.Add(directory);
    using var playback = new DisplayPlayback([], 4, catalog, CancellationToken.None, []);
    var primary = new DisplayInfo("primary", "primary", new Rectangle(0, 0, 1920, 1080), 100);
    var secondary = new DisplayInfo("secondary", "secondary", new Rectangle(-1080, 0, 1080, 1920), 100);
    var first = new VideoSource(Path.Combine(directory, "视频 一"), IsDirectory: true);
    var second = new VideoSource(Path.Combine(directory, "视频 二.mp4"), IsDirectory: false);
    playback.RestoreSettings(new AppSettings
    {
        LegacyVideo = first,
        VideoAssignments = [new(secondary.Id, second)]
    }, useSavedDefault: true);
    Check(playback.CaptureSettings(false).LegacyVideo == first, "Keep legacy video until display topology is available");
    playback.SetDisplays([secondary, primary]);
    AppSettings migrated = playback.CaptureSettings(false);
    Check(migrated.LegacyVideo is null && migrated.VideoAssignments is null &&
        migrated.Sources.Select(source => source.Kind).ToHashSet().SetEquals([SourceKind.Photos, SourceKind.Videos, SourceKind.VideoFile]),
        "Import old videos into the shared source library");
    Check(migrated.Assignments.Single(item => item.DisplayId == primary.Id).Sources!.Select(key => key.Kind)
        .SequenceEqual([SourceKind.Photos, SourceKind.Videos]) &&
        migrated.Assignments.Single(item => item.DisplayId == secondary.Id).Sources!.Select(key => key.Kind)
        .SequenceEqual([SourceKind.Photos, SourceKind.VideoFile]), "Legacy videos join the corresponding photo selections");

    int sharedVideo = catalog.GetSources().Single(source => source.Kind == SourceKind.Videos).Id;
    playback.SetDisplaySources(primary.Id, [1, sharedVideo]);
    playback.SetDisplaySources(secondary.Id, [sharedVideo]);
    WallpaperPlayback? primaryPlayer = playback.PlayerForDisplay(primary.Id);
    Check(primaryPlayer is not null && !ReferenceEquals(primaryPlayer, playback.PlayerForDisplay(secondary.Id)),
        "The same video folder can feed two independent screen queues");
    playback.SetDisplays([primary]);
    Check(ReferenceEquals(primaryPlayer, playback.PlayerForDisplay(primary.Id)) &&
        playback.PlayerForDisplay(secondary.Id) is null && playback.AssignedSources(secondary.Id)!.SequenceEqual([sharedVideo]),
        "Disconnecting a screen releases only its player and preserves its selection");
    playback.SetDisplays([primary, secondary]);
    Check(playback.PlayerForDisplay(secondary.Id) is not null, "Reconnecting restores its playback queue");
    playback.SetDisplayEnabled(primary.Id, true, only: true);
    playback.TogglePause();
    playback.SetWallpaperEnabled(false);
    Check(playback.IsEnabled(primary.Id) && !playback.IsEnabled(secondary.Id) && playback.PlayerForDisplay(primary.Id) is null &&
        !playback.Advance(), "Disabling wallpapers releases playback without changing the exclusive screen selection");
    AppSettings disabled = playback.CaptureSettings(false);
    Check(!disabled.WallpaperEnabled && disabled.OnlyDisplay == primary.Id &&
        playback.AssignedSources(primary.Id)!.SequenceEqual([1, sharedVideo]), "Preserve the disabled state and screen assignments");

    using var restored = new DisplayPlayback([], 4, catalog, CancellationToken.None, []);
    restored.RestoreSettings(disabled, useSavedDefault: true);
    restored.SetDisplays([primary, secondary]);
    Check(!restored.WallpaperEnabled && restored.PlayerForDisplay(primary.Id) is null,
        "A disabled configuration stays off after startup");
    playback.SetWallpaperEnabled(true);
    Check(!playback.IsUserPaused && playback.PlayerForDisplay(primary.Id) is not null &&
        playback.PlayerForDisplay(secondary.Id) is null, "Re-enable resumes only the previously selected screen");
    Console.WriteLine("Passed mixed source migration, shared directory selection, reconnect and global wallpaper toggle checks.");
}
