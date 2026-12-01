namespace PhotoMotion.P0;

internal readonly record struct DirectoryScan(string[] Paths, string Status);

internal static class SourceScanner
{
    public static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static DirectoryScan Scan(string root, CancellationToken cancellation) => Scan(root, IsPhoto, cancellation);

    public static DirectoryScan Scan(string root, Func<string, bool> includes, CancellationToken cancellation)
    {
        var files = new List<string>();
        var directories = new Stack<string>();
        directories.Push(root);

        while (directories.TryPop(out string? directory))
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                // Check again before traversal in case a directory was replaced after enumeration.
                FileAttributes attributes = File.GetAttributes(directory);
                if (!attributes.HasFlag(FileAttributes.Directory) || attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    if (directory == root)
                        return new([], "unsupported_root");
                    continue;
                }

                foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
                {
                    cancellation.ThrowIfCancellationRequested();
                    try
                    {
                        FileAttributes entryAttributes = File.GetAttributes(entry);
                        if (entryAttributes.HasFlag(FileAttributes.ReparsePoint))
                            continue;
                        if (entryAttributes.HasFlag(FileAttributes.Directory))
                            directories.Push(entry);
                        else if (includes(entry))
                            files.Add(entry);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // The file may have been removed or become unreadable during scanning.
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (directory == root)
                    return new([], ex is UnauthorizedAccessException ? "access_denied" : "unavailable");
            }
        }

        files.Sort(PathComparer);
        return new(files.ToArray(), "ready");
    }

    public static string[] Mix(IEnumerable<string[]> sources, Random? random)
    {
        string[] paths = sources.SelectMany(source => source).Distinct(PathComparer).ToArray();
        random?.Shuffle(paths.AsSpan());
        return paths;
    }

    private static bool IsPhoto(string path) =>
        Path.GetExtension(path).ToUpperInvariant() is ".JPG" or ".JPEG" or ".PNG" or ".BMP" or ".WEBP";
}
