namespace PhotoMotion.P0;

internal sealed record StartupOptions(int Duration, bool SourceMode, bool Configure, string[] Paths, string[] DisplayCommands,
    bool StartHidden, bool HasExplicitDuration, bool LegacySettings = false)
{
    public static StartupOptions? Parse(string[] args)
    {
        int duration = PlaybackInterval.DefaultSeconds;
        int index = 0;
        bool sourceMode = false;
        bool independent = false;
        bool configure = args.Length == 0;
        bool startHidden = false;
        bool explicitDuration = false;
        bool legacySettings = false;
        if (args is ["--probe"])
            return new StartupOptions(duration, false, false, [], [], false, false);
        var commands = new List<string>();

        while (index < args.Length && args[index].StartsWith("--", StringComparison.Ordinal))
        {
            string option = args[index++];
            if (option == "--sources")
            {
                sourceMode = true;
                break;
            }
            if (option == "--independent")
            {
                independent = true;
                continue;
            }
            if (option == "--legacy-settings")
            {
                configure = true;
                legacySettings = true;
                continue;
            }
            if (option is "--configure" or "--background")
            {
                configure = true;
                startHidden |= option == "--background";
                continue;
            }
            if (index == args.Length)
                return null;

            string value = args[index++];
            if (option == "--duration" && int.TryParse(value, out int seconds) && PlaybackInterval.IsValid(seconds))
            {
                duration = seconds;
                explicitDuration = true;
            }
            else if (option == "--assign" && ParseAssignment(value) is string command)
            {
                commands.Add(command);
            }
            else
            {
                return null;
            }
        }

        string[] paths = args[index..];
        sourceMode |= configure;
        if (paths.Any(path => path.StartsWith("--", StringComparison.Ordinal)) ||
            !sourceMode && (independent || commands.Count > 0 || (explicitDuration && paths.Length == 0)))
            return null;

        if (independent)
            commands.Add("mode independent");
        return new StartupOptions(duration, sourceMode, configure, paths, commands.ToArray(), startHidden, explicitDuration, legacySettings);
    }

    private static string? ParseAssignment(string argument)
    {
        string[] sides = argument.Split('=', 2);
        if (sides.Length != 2 || !int.TryParse(sides[0], out int display) || display <= 0)
            return null;
        if (sides[1] == "all")
            return $"assign {display} all";

        string[] sources = sides[1].Split(',');
        if (sources.Any(value => !int.TryParse(value, out int source) || source <= 0))
            return null;
        return $"assign {display} {string.Join(" ", sources)}";
    }
}
