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
    using var wallpaper = new WallpaperPlayback([bad, png], 4, CancellationToken.None);
    wallpaper.SetDisplayTargets([target]);
    var timer = Stopwatch.StartNew();
    while (!wallpaper.HasFrame && timer.Elapsed < TimeSpan.FromSeconds(5))
    {
        wallpaper.Advance(Stopwatch.GetTimestamp(), paused: false);
        Thread.Sleep(10);
    }
    Check(wallpaper.CurrentName == Path.GetFileName(png), "Corrupt WebP does not prevent an existing format from playing");
    Console.WriteLine("Passed WebP scan, alpha, EXIF, corrupt input and PNG fallback checks.");
    CheckMediaAssignments(temporary.FullName);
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
    Console.WriteLine("Passed mixed source migration, shared directory selection and display reconnect checks.");
}
