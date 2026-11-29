namespace PhotoMotion.P0;

internal sealed class DisplaySelection
{
    private readonly HashSet<string> disabled = new(StringComparer.OrdinalIgnoreCase);
    private string? onlyDisplay;

    public bool IsEnabled(string id) => onlyDisplay is string selected
        ? StringComparer.OrdinalIgnoreCase.Equals(id, selected)
        : !disabled.Contains(id);

    public void Set(string id, bool enabled, bool only, IEnumerable<string> present)
    {
        if (only)
        {
            onlyDisplay = id;
            return;
        }

        if (onlyDisplay is not null && enabled != IsEnabled(id))
        {
            disabled.Clear();
            foreach (string display in present.Where(display => !IsEnabled(display)))
                disabled.Add(display);
            onlyDisplay = null;
        }

        if (enabled)
            disabled.Remove(id);
        else
            disabled.Add(id);
    }

    public void EnableAll()
    {
        onlyDisplay = null;
        disabled.Clear();
    }

    public string[] DisabledDisplays => disabled.ToArray();
    public string? OnlyDisplay => onlyDisplay;

    public void Restore(string[] disabledDisplays, string? only)
    {
        disabled.Clear();
        disabled.UnionWith(disabledDisplays);
        onlyDisplay = string.IsNullOrWhiteSpace(only) ? null : only;
    }
}
