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
                Independent = true, DurationSeconds = 3, PauseOnFullscreen = false, Shuffle = false
            };
            store.Save(first);
            AppSettings loaded = store.Load();
            Check(loaded.DurationSeconds == 3 && !loaded.PauseOnFullscreen && !loaded.Shuffle &&
                loaded.Sources.Single() == first.Sources.Single() && loaded.OnlyDisplay == "display-1" &&
                loaded.Assignments.Single().Paths.SequenceEqual([photoRoot]), "Read back settings and Unicode paths");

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
