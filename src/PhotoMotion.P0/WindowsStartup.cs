using Microsoft.Win32;

namespace PhotoMotion.P0;

internal static class WindowsStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string EntryName = "PhotoMotionWallpaper";

    public static bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(EntryName) is string command && command.Length > 0;
    }

    public static void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            using RegistryKey? existing = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            existing?.DeleteValue(EntryName, throwOnMissingValue: false);
            return;
        }

        string? exe = Environment.ProcessPath;
        if (exe is null || exe.StartsWith(@"\\", StringComparison.Ordinal) ||
            !string.Equals(Path.GetFileName(exe), "PhotoMotion.P0.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("开机启动需要从 Windows 本地目录运行 PhotoMotion.P0.exe。");

        string command = $"\"{exe}\" --background";
        if (command.Length > 260)
            throw new InvalidOperationException("开机启动路径过长，请将程序移到较短的 Windows 本地目录。");
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(EntryName, command, RegistryValueKind.String);
    }
}
