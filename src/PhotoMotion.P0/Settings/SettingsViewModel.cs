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
        var bindings = Displays.Select((display, index) =>
            (Number: index + 1, Ids: service.Playback.GetSourcePlan(display.Id).Assigned)).ToArray();
        var currentIds = current.Select(source => source.Id).ToHashSet();
        for (int i = Sources.Count - 1; i >= 0; i--)
        {
            if (!currentIds.Contains(Sources[i].Id))
                Sources.RemoveAt(i);
        }
        for (int i = 0; i < current.Length; i++)
        {
            SourceOption source = current[i];
            if (!force && i < Sources.Count && Sources[i].Id == source.Id)
            {
                Sources[i].UpdateStatus(source);
                continue;
            }
            string[] badges = bindings.Where(binding => binding.Ids.Contains(source.Id))
                .Select(binding => $"屏幕 {binding.Number}").ToArray();
            if (i == Sources.Count)
                Sources.Add(new SourceRow(source, badges));
            else
                Sources[i].Update(source, badges);
        }
        return true;
    }
}

internal sealed class SourceRow(SourceOption source, string[] displayBadges) : INotifyPropertyChanged
{
    private bool showPlaybackToggle;
    private bool enabledForPlayback;
    public bool ShowPlaybackToggle => showPlaybackToggle;
    public bool EnabledForPlayback => enabledForPlayback;
    public int Id => source.Id;
    public string Path => source.Path;
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd(System.IO.Path.DirectorySeparatorChar)) is { Length: > 0 } name
        ? name : Path;
    public SourceKind Kind => source.Kind;
    public bool CanPreviewImages => Kind == SourceKind.Photos;
    public string[] DisplayBadges => displayBadges;
    public string KindLabel => Kind switch { SourceKind.Photos => "图片目录", SourceKind.Videos => "视频目录", _ => "视频文件" };
    public string Glyph => Kind switch { SourceKind.Photos => "\uEB9F", SourceKind.Videos => "\uE8B7", _ => "\uE714" };
    public string CountLabel => source.Status switch
    {
        "scanning" => $"{source.Count} 项 · 扫描中",
        "queued" => "等待扫描",
        "ready" => $"{source.Count} 项",
        _ => $"{source.Count} 项 · 不可用"
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    public void UpdatePlayback(bool showPlayback, bool enabled)
    {
        UpdateFlag(ref showPlaybackToggle, showPlayback, nameof(ShowPlaybackToggle));
        UpdateFlag(ref enabledForPlayback, enabled, nameof(EnabledForPlayback));
    }

    private void UpdateFlag(ref bool current, bool next, string property)
    {
        if (current == next)
            return;
        current = next;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }

    public void Update(SourceOption option, string[] badges)
    {
        bool badgesChanged = !displayBadges.SequenceEqual(badges);

        if (badgesChanged)
            displayBadges = badges;

        UpdateStatus(option);
        if (badgesChanged)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayBadges)));
    }

    public void UpdateStatus(SourceOption option)
    {
        bool changed = source.Count != option.Count || source.Status != option.Status;
        source = option;
        if (changed)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CountLabel)));
    }

}
