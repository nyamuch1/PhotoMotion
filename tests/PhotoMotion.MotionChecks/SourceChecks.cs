using PhotoMotion.P0;

internal static class SourceChecks
{
    public static void Run()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory("PhotoMotion-");
        try
        {
            string first = Directory.CreateDirectory(Path.Combine(temp.FullName, "照片 一")).FullName;
            string child = Directory.CreateDirectory(Path.Combine(first, "子目录")).FullName;
            string second = Directory.CreateDirectory(Path.Combine(temp.FullName, "照片 二")).FullName;
            string photoOne = Touch(first, "a.JPG");
            string photoTwo = Touch(child, "b.png");
            string photoThree = Touch(second, "c.jpeg");
            string ignored = Touch(first, "notes.txt");

            DirectoryScan scan = SourceScanner.Scan(first, CancellationToken.None);
            Check(scan.Status == "ready" && scan.Paths.ToHashSet().SetEquals([photoOne, photoTwo]), "Recursive scan");
            DirectoryScan unavailable = SourceScanner.Scan(Path.Combine(temp.FullName, "missing"), CancellationToken.None);
            Check(unavailable.Status == "unavailable" && unavailable.Paths.Length == 0, "Missing root");
            Check(SourceScanner.Normalize(first + Path.DirectorySeparatorChar + ".") == first, "Normalize directory");
            string[] mixed = SourceScanner.Mix([scan.Paths, [photoTwo, photoThree]], new Random(123));
            Check(mixed.Length == 3 && mixed.ToHashSet().SetEquals([photoOne, photoTwo, photoThree]), "Deduplicate overlap");

            using var catalog = new SourceCatalog(CancellationToken.None);
            catalog.Add(first);
            catalog.Add(first + Path.DirectorySeparatorChar);
            catalog.Add(child);
            catalog.Add(second);
            WaitFor(catalog, photoOne, photoTwo, photoThree);
            Check(catalog.CreatePlaylist([1]).ToHashSet().SetEquals([photoOne, photoTwo]) &&
                catalog.CreatePlaylist([3]).SequenceEqual([photoThree]), "Displays can select separate source queues");
            catalog.ChangeSource(1, "disable");
            WaitFor(catalog, photoTwo, photoThree);
            Check(catalog.CreatePlaylist([1]).Length == 0, "Assigned sources respect enable status");
            catalog.ChangeSource(2, "remove");
            WaitFor(catalog, photoThree);
            Check(File.Exists(photoOne) && File.Exists(photoTwo) && File.Exists(ignored), "Removing sources preserves files");

            string added = Touch(second, "new.bmp");
            catalog.ChangeSource(3, "rescan");
            WaitFor(catalog, photoThree, added);
            catalog.ChangeSource(1, "enable");
            WaitFor(catalog, photoOne, photoTwo, photoThree, added);
            Console.WriteLine("Passed recursive source scanning, overlap deduplication, source commands, and rescan checks.");
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static string Touch(string root, string name)
    {
        string path = Path.Combine(root, name);
        File.WriteAllBytes(path, []);
        return path;
    }

    private static void WaitFor(SourceCatalog catalog, params string[] expected)
    {
        long deadline = Environment.TickCount64 + 5000;
        do
        {
            catalog.Poll();
            if (catalog.Playlist.Length == expected.Length && catalog.Playlist.ToHashSet().SetEquals(expected))
                return;
            Thread.Sleep(10);
        } while (Environment.TickCount64 < deadline);

        throw new InvalidOperationException("Source playlist did not converge.");
    }

    private static void Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException(description);
    }
}
