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
            var store = new SettingsStore(directory);
            Check(store.Load().DurationSeconds == 4, "Defaults for missing file");

            var first = new AppSettings
            {
                Sources = [new SavedSource(photoRoot, false)],
                Assignments = [new SavedAssignment("display-1", [photoRoot])],
                DisabledDisplays = ["display-2"], OnlyDisplay = "display-1",
                Independent = true, DurationSeconds = 3, PauseOnFullscreen = false, Shuffle = false,
                DisplayIntervals = [new SavedDisplayInterval(1080, 1920, 90, true)],
                DisplayAppearances = [new SavedDisplayAppearance("display-1", false, WallpaperLayout.Fill)]
            };
            store.Save(first);
            AppSettings loaded = store.Load();
            Check(loaded.DurationSeconds == 3 && !loaded.PauseOnFullscreen && !loaded.Shuffle &&
                loaded.Sources.Single() == first.Sources.Single() && loaded.OnlyDisplay == "display-1" &&
                loaded.Assignments.Single().Paths.SequenceEqual([photoRoot]) &&
                loaded.DisplayIntervals.Single() == first.DisplayIntervals.Single() &&
                loaded.DisplayAppearances.Single() == first.DisplayAppearances.Single(),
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
                !migrated.PauseOnFullscreen && migrated.Assignments.Single().Paths.SequenceEqual([photoRoot]),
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

            store.Save(first with
            {
                DurationSeconds = 60, DurationInMinutes = true,
                DisplayIntervals = [first.DisplayIntervals.Single(), new SavedDisplayInterval(1080, 1920, 30, false),
                    new SavedDisplayInterval(1920, 1080, -1, false)]
            });
            AppSettings validated = store.Load();
            Check(validated.DurationSeconds == 60 && validated.DurationInMinutes &&
                validated.DisplayIntervals.Single() == first.DisplayIntervals.Single(),
                "Keep valid custom defaults and one valid override per resolution");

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
