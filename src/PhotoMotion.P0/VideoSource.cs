namespace PhotoMotion.P0;

internal sealed record VideoSource(string Path, bool IsDirectory)
{
    public const string FileFilter = "视频文件|*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.webm;*.mkv";

    public static bool IsVideo(string path) => System.IO.Path.GetExtension(path).ToUpperInvariant()
        is ".MP4" or ".M4V" or ".MOV" or ".WMV" or ".AVI" or ".WEBM" or ".MKV";

    public static VideoSource? Validate(VideoSource? source)
    {
        if (source is null || string.IsNullOrWhiteSpace(source.Path) || !System.IO.Path.IsPathFullyQualified(source.Path))
            return null;

        try
        {
            string path = SourceScanner.Normalize(source.Path);
            // Allow file-system paths only, excluding Win32 device namespaces.
            if (path.StartsWith(@"\\.\", StringComparison.Ordinal) || path.StartsWith(@"\\?\", StringComparison.Ordinal))
                return null;
            return source.IsDirectory || IsVideo(path) ? source with { Path = path } : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            return null;
        }
    }

}
