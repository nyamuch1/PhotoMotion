using System.Text.Json;
using PhotoMotion.P0;

internal static class SettingsChecks
{
    public static void Run()
    {
        DirectoryInfo temporary = Directory.CreateTempSubdirectory("PhotoMotion-settings-");
        try
        {
            string directory = temporary.FullName;
            string config = Path.Combine(directory, "settings.json");
            string photoRoot = Path.Combine(directory, "本地 照片");
            var videoFile = new VideoSource(Path.Combine(directory, "循环 壁纸.mp4"), IsDirectory: false);
            var videoFolder = new VideoSource(Path.Combine(directory, "视频 目录"), IsDirectory: true);
            var store = new SettingsStore(directory);
            Check(store.Load() is { DurationSeconds: 4, WallpaperEnabled: true }, "Defaults for missing file");

            var first = new AppSettings
            {
                Sources = [new(photoRoot, false), new(photoRoot, Kind: SourceKind.Videos), new(videoFile.Path, Kind: SourceKind.VideoFile)],
                Assignments = [new("display-1", Sources: [new(photoRoot, SourceKind.Photos), new(photoRoot, SourceKind.Videos),
                    new(videoFile.Path, SourceKind.VideoFile)])],
                DisabledDisplays = ["display-2"], OnlyDisplay = "display-1",
                Independent = true, WallpaperEnabled = false, DurationSeconds = 3, PauseOnFullscreen = false, Shuffle = false,
                DisplayIntervals = [new SavedDisplayInterval(1080, 1920, 90, true)],
                ScreenIntervals = [new SavedScreenInterval("display-1", 12, false)],
                DarkSettings = true, SpanDisplays = true, SoftwarePreview = true, ReduceVideoResolution = true,
                DisplayAppearances = [new SavedDisplayAppearance("display-1", false, WallpaperLayout.Fill)]
            };
            store.Save(first);
            AppSettings loaded = store.Load();
            Check(loaded.DurationSeconds == 3 && !loaded.WallpaperEnabled && !loaded.PauseOnFullscreen && !loaded.Shuffle &&
                loaded.Sources.SequenceEqual(first.Sources.Select(source => source with { Enabled = true })) && loaded.OnlyDisplay == "display-1" &&
                loaded.Assignments.Single().Sources!.SequenceEqual(first.Assignments.Single().Sources!) &&
                loaded.DisplayIntervals.Single() == first.DisplayIntervals.Single() &&
                loaded.DisplayAppearances.Single() == first.DisplayAppearances.Single() &&
                loaded.ScreenIntervals.Single() == first.ScreenIntervals.Single() &&
                loaded.DarkSettings && loaded.SpanDisplays && loaded.SoftwarePreview && loaded.ReduceVideoResolution,
                "Read back settings, custom intervals and Unicode paths");

            store.Save(first with { DurationSeconds = 4 });
            File.WriteAllText(config, "{broken");
            var recovery = new SettingsStore(directory);
            Check(recovery.Load().DurationSeconds == 3, "Recover previous atomic backup");
            recovery.Save(first);
            Check(Directory.GetFiles(directory, "settings.json.corrupt-*").Length == 1, "Preserve corrupt settings");

            File.WriteAllText(config, JsonSerializer.Serialize(new
            {
                version = 1,
                sources = new[] { new { id = "test", path = photoRoot, enabled = false } },
                playback = new { durationSeconds = 3, order = "sequential" },
                display = new { mode = "independent", assignments = new Dictionary<string, string[]> { ["display-1"] = ["test"] } },
                system = new { pauseOnFullscreen = false }
            }));
            AppSettings migrated = new SettingsStore(directory).Load();
            Check(migrated.Version == AppSettings.CurrentVersion && migrated.Independent && !migrated.Shuffle &&
                !migrated.PauseOnFullscreen && migrated.Assignments.Single().Sources!.SequenceEqual([new SourceKey(photoRoot, SourceKind.Photos)]),
                "Migrate version 1 display assignments");

            File.WriteAllText(config, """{"version":2,"durationSeconds":3,"onlyDisplay":"display-1"}""");
            AppSettings versionTwo = new SettingsStore(directory).Load();
            Check(versionTwo.Version == AppSettings.CurrentVersion && versionTwo.DurationSeconds == 3 &&
                versionTwo.OnlyDisplay == "display-1" && versionTwo.DisplayIntervals.Length == 0,
                "Migrate version 2 while preserving the common interval and screen selection");

            File.WriteAllText(config, JsonSerializer.Serialize(new
            {
                version = 3,
                displayIntervals = new[] { new { width = 1080, height = 1920, seconds = 90, useMinutes = true } }
            }));
            AppSettings versionThree = new SettingsStore(directory).Load();
            Check(versionThree.Version == AppSettings.CurrentVersion && versionThree.DisplayAppearances.Length == 0 &&
                versionThree.DisplayIntervals.Single() == first.DisplayIntervals.Single(),
                "Migrate version 3 while preserving resolution-specific intervals");

            File.WriteAllText(config, """{"version":4,"durationSeconds":7}""");
            AppSettings versionFour = new SettingsStore(directory).Load();
            Check(versionFour.Version == AppSettings.CurrentVersion && versionFour.LegacyVideo is null &&
                versionFour.DurationSeconds == 7, "Version 4 settings keep photo playback and saved preferences");

            File.WriteAllText(config, JsonSerializer.Serialize(new
            {
                version = 5, video = new { path = videoFolder.Path, isDirectory = true }
            }));
            AppSettings versionFive = new SettingsStore(directory).Load();
            Check(versionFive.Version == AppSettings.CurrentVersion && versionFive.LegacyVideo == videoFolder &&
                versionFive.VideoAssignments is null, "Version 5 retains the legacy source until a display is detected");

            store.Save(first with
            {
                Version = 6,
                VideoAssignments = [new("display-1", videoFolder),
                    new("display-2", videoFolder with { Path = videoFolder.Path + Path.DirectorySeparatorChar }),
                    new("display-2", videoFile), new("DISPLAY-2", videoFolder)]
            });
            Check(store.Load().VideoAssignments!.SequenceEqual([new SavedVideoAssignment("display-1", videoFolder),
                new SavedVideoAssignment("display-2", videoFile)]), "Retain validated legacy assignments until display migration");

            store.Save(first with
            {
                DurationSeconds = 60, DurationInMinutes = true,
                ScreenIntervals = [new("display-1", 12, false), new("DISPLAY-1", 20, false), new("display-2", 0, false)],
                DisplayIntervals = [first.DisplayIntervals.Single(), new SavedDisplayInterval(1080, 1920, 30, false),
                    new SavedDisplayInterval(1920, 1080, -1, false)]
            });
            AppSettings validated = store.Load();
            Check(validated.DurationSeconds == 60 && validated.DurationInMinutes &&
                validated.DisplayIntervals.Single() == first.DisplayIntervals.Single() &&
                validated.ScreenIntervals.Single() == first.ScreenIntervals.Single(),
                "Keep valid custom defaults and one valid override per resolution");

            File.WriteAllText(config, """{"version":7,"durationSeconds":5,"independent":true}""");
            AppSettings versionSeven = new SettingsStore(directory).Load();
            Check(versionSeven.Version == AppSettings.CurrentVersion && versionSeven.DurationSeconds == 5 &&
                versionSeven.Independent && versionSeven.WallpaperEnabled && !versionSeven.DarkSettings && !versionSeven.SpanDisplays &&
                versionSeven.ScreenIntervals.Length == 0, "Migrate v7 with default modern settings");

            const string future = "{\"version\":999}";
            File.WriteAllText(config, future);
            var newer = new SettingsStore(directory);
            newer.Load();
            bool rejected = false;
            try
            {
                newer.Save(first);
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            Check(rejected && File.ReadAllText(config) == future, "Preserve unknown newer settings");

            string backup = config + ".bak";
            File.WriteAllText(backup, future);
            foreach (string? primary in new[] { null, "{broken", """{"version":4,"durationSeconds":7}""" })
            {
                if (primary is null)
                    File.Delete(config);
                else
                    File.WriteAllText(config, primary);

                var older = new SettingsStore(directory);
                Check(older.Load().DurationSeconds == (primary?.Contains("durationSeconds") == true ? 7 : 4),
                    "Keep a readable primary while protecting a newer backup");
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    rejected = false;
                    try
                    {
                        older.Save(first);
                    }
                    catch (InvalidOperationException)
                    {
                        rejected = true;
                    }
                    Check(rejected && File.ReadAllText(backup) == future, "Preserve the only newer backup across saves");
                }
            }

            Console.WriteLine("Passed settings round-trip, recovery, migration and version compatibility checks.");
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }

    private static void Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException(description);
    }
}
