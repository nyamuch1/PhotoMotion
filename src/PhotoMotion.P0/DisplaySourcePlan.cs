namespace PhotoMotion.P0;

internal sealed record DisplaySourceGroup(string Name, int[] SourceIds);

internal sealed record DisplaySourcePlan(
    int[] Assigned,
    int[] Enabled,
    DisplaySourceGroup[] Groups,
    string? ActiveGroup = null,
    bool UseAll = false)
{
    public const int MaximumGroupNameLength = 48;
    public static readonly StringComparer GroupNames = StringComparer.OrdinalIgnoreCase;

    public DisplaySourceGroup? FindGroup(string? name) =>
        Groups.FirstOrDefault(group => GroupNames.Equals(group.Name, name));

    public int[] DirectoriesIn(string? group) => group is null ? Enabled : FindGroup(group)?.SourceIds ?? [];

    public int[]? PlaybackSources => UseAll ? null : DirectoriesIn(ActiveGroup);

    public DisplaySourcePlan WithoutSource(int id) => this with
    {
        Assigned = Assigned.Where(value => value != id).ToArray(),
        Enabled = Enabled.Where(value => value != id).ToArray(),
        Groups = Groups.Select(group => group with
        {
            SourceIds = group.SourceIds.Where(value => value != id).ToArray()
        }).ToArray()
    };
}
