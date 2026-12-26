using System.Collections.ObjectModel;
using System.ComponentModel;

namespace PhotoMotion.P0;

internal sealed class SettingsViewModel(SettingsService service)
{
    public ObservableCollection<SourceRow> Sources { get; } = [];
    public DisplayInfo[] Displays { get; private set; } = [];
    public string? SelectedId { get; private set; }
    public DisplayInfo? SelectedDisplay => Displays
        .Where(display => StringComparer.OrdinalIgnoreCase.Equals(display.Id, SelectedId))
        .Select(display => (DisplayInfo?)display).FirstOrDefault();
    public SourceOption[] Options { get; private set; } = [];

    public bool RefreshDisplays()
    {
        if (Displays.SequenceEqual(service.Playback.Displays))
            return false;
        Displays = service.Playback.Displays.ToArray();
        if (SelectedDisplay is null)
            SelectedId = Displays.Length == 0 ? null : Displays[0].Id;
        return true;
    }

    public void Select(string id) => SelectedId = id;

    public bool RefreshSources(bool force = false)
    {
        SourceOption[] current = service.Catalog.GetSources();
        if (!force && Options.SequenceEqual(current))
            return false;
        Options = current;
        int[]? selected = SelectedId is null ? null : service.Playback.AssignedSources(SelectedId);
        bool independent = service.Playback.IsIndependent;
        var bindings = Displays.Select((display, index) =>
            (Number: index + 1, Ids: independent ? service.Playback.AssignedSources(display.Id) : null)).ToArray();
        var currentIds = current.Select(source => source.Id).ToHashSet();
        for (int i = Sources.Count - 1; i >= 0; i--)
        {
            if (!currentIds.Contains(Sources[i].Id))
                Sources.RemoveAt(i);
        }
        for (int i = 0; i < current.Length; i++)
        {
            SourceOption source = current[i];
            string[] badges = bindings.Where(binding => binding.Ids?.Contains(source.Id) ?? source.Enabled)
                .Select(binding => $"屏幕 {binding.Number}").ToArray();
            bool editing = independent && selected is not null;
            bool assigned = selected?.Contains(source.Id) == true;
            if (i == Sources.Count)
                Sources.Add(new SourceRow(source, editing, assigned, badges));
            else
                Sources[i].Update(source, editing, assigned, badges);
        }
        return true;
    }
}

internal sealed class SourceRow(SourceOption source, bool editingAssignment, bool assigned, string[] displayBadges) : INotifyPropertyChanged
{
    public int Id => source.Id;
    public string Path => source.Path;
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd(System.IO.Path.DirectorySeparatorChar)) is { Length: > 0 } name
        ? name : Path;
    public bool Enabled => source.Enabled;
    public SourceKind Kind => source.Kind;
    public bool EditingAssignment => editingAssignment;
    public bool Assigned => assigned;
    public string[] DisplayBadges => displayBadges;
    public string KindLabel => Kind switch { SourceKind.Photos => "图片目录", SourceKind.Videos => "视频目录", _ => "视频文件" };
    public string Glyph => Kind switch { SourceKind.Photos => "\uEB9F", SourceKind.Videos => "\uE8B7", _ => "\uE714" };
    public string CountLabel => !Enabled ? $"{source.Count} 项 · 已停用" : source.Status switch
    {
        "scanning" => $"{source.Count} 项 · 扫描中",
        "queued" => "等待扫描",
        "ready" => $"{source.Count} 项",
        _ => $"{source.Count} 项 · 不可用"
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(SourceOption option, bool editing, bool isAssigned, string[] badges)
    {
        bool enabledChanged = source.Enabled != option.Enabled;
        bool countChanged = enabledChanged || source.Count != option.Count || source.Status != option.Status;
        bool editingChanged = editingAssignment != editing;
        bool assignmentChanged = assigned != isAssigned;
        bool badgesChanged = !displayBadges.SequenceEqual(badges);

        source = option;
        editingAssignment = editing;
        assigned = isAssigned;
        if (badgesChanged)
            displayBadges = badges;

        if (enabledChanged)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
        if (countChanged)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CountLabel)));
        if (editingChanged)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EditingAssignment)));
        if (assignmentChanged)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Assigned)));
        if (badgesChanged)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayBadges)));
    }
}
