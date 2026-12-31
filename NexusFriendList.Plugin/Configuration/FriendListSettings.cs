using Dalamud.Configuration;

using NexusFriendList.Models;
using NexusFriendList.UI.Theme;

namespace NexusFriendList.Configuration;

public enum FriendSortMode { FavoritesThenOnline, Alphabetical, HomeWorld, CurrentWorld }

public sealed class FriendGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    // null means a plugin-only group; 1..7 are the native symbol groups.
    public int? NativeSymbol { get; set; }
}

public sealed class FriendListSettings : IPluginConfiguration
{
    public int Version { get; set; } = 2;
    public bool OverlayEnabled { get; set; } = true;
    public bool DiagnosticsEnabled { get; set; }
    public FriendSortMode SortMode { get; set; } = FriendSortMode.FavoritesThenOnline;
    public List<FriendGroup> GroupDefinitions { get; set; } = new();
    public Dictionary<ulong, Guid> GroupAssignments { get; set; } = new();
    public HashSet<Guid> FoldedGroupIds { get; set; } = new();
    public float NameColumnWidth { get; set; } = 320f;
    public float JobColumnWidth { get; set; } = 64f;
    public float LocationColumnWidth { get; set; } = 78f;
    public float FreeCompanyColumnWidth { get; set; } = 64f;
    public float LanguageColumnWidth { get; set; } = 86f;
    public string ThemeId { get; set; } = "auto";
    public List<CustomThemeProfile> CustomThemes { get; set; } = [];

    internal CustomThemeProfile? SelectedCustomTheme => Guid.TryParse(ThemeId, out var id)
        ? CustomThemes.Find(profile => profile.Id == id)
        : null;

    internal FriendListTheme.Preset? SelectedPreset => FriendListTheme.Presets.FirstOrDefault(preset => preset.Id == ThemeId);

    internal void NormalizeThemes()
    {
        CustomThemes ??= [];
        CustomThemes = CustomThemes.Where(profile => profile?.Colors is not null && profile.Id != Guid.Empty)
            .DistinctBy(profile => profile.Id)
            .ToList();
        if (SelectedPreset is null && SelectedCustomTheme is null)
            ThemeId = "auto";
    }

    public void NormalizeGroups()
    {
        GroupDefinitions ??= new List<FriendGroup>();
        GroupAssignments ??= new Dictionary<ulong, Guid>();
        FoldedGroupIds ??= new HashSet<Guid>();
        Version = 2;
        for (var symbol = 1; symbol <= 7; symbol++)
        {
            var id = NativeId(symbol);
            var group = GroupDefinitions.FirstOrDefault(group => group.Id == id);
            if (group is null)
                GroupDefinitions.Add(new FriendGroup { Id = id, NativeSymbol = symbol });
            else
                group.NativeSymbol = symbol;
        }

        GroupDefinitions.RemoveAll(group => group.Id == Guid.Empty ||
            (group.NativeSymbol is int symbol && (symbol is < 1 or > 7 || group.Id != NativeId(symbol))) ||
            (group.NativeSymbol is null && string.IsNullOrWhiteSpace(group.Name)));
        GroupDefinitions = GroupDefinitions.DistinctBy(group => group.Id).ToList();
        var known = GroupDefinitions.Select(group => group.Id).ToHashSet();
        foreach (var id in GroupAssignments.Where(pair => !known.Contains(pair.Value)).Select(pair => pair.Key).ToArray())
            GroupAssignments.Remove(id);
        FoldedGroupIds.RemoveWhere(id => id != Guid.Empty && !known.Contains(id));
    }

    public bool CreateGroup(string? name)
    {
        var normalized = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || GroupDefinitions.Any(group => string.Equals(group.Name, normalized, StringComparison.OrdinalIgnoreCase))) return false;
        GroupDefinitions.Add(new FriendGroup { Name = normalized });
        return true;
    }

    public void DeleteGroup(Guid id)
    {
        GroupDefinitions.RemoveAll(group => group.Id == id && group.NativeSymbol is null);
        FoldedGroupIds.Remove(id);
        foreach (var contentId in GroupAssignments.Where(pair => pair.Value == id).Select(pair => pair.Key).ToArray())
            GroupAssignments.Remove(contentId);
    }

    public void MoveGroup(Guid id, int direction)
    {
        var index = GroupDefinitions.FindIndex(group => group.Id == id);
        var target = index + direction;
        if (index < 0 || target < 0 || target >= GroupDefinitions.Count) return;
        (GroupDefinitions[index], GroupDefinitions[target]) = (GroupDefinitions[target], GroupDefinitions[index]);
    }

    public void ToggleCollapsed(Guid id)
    {
        if (!FoldedGroupIds.Add(id)) FoldedGroupIds.Remove(id);
    }

    public static Guid NativeId(int symbol) => new(symbol, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    public static int NativeSymbol(FriendListEntry entry) => (int)((entry.ExtraFlags >> 16) & 7);

    public Guid ResolveGroup(FriendListEntry entry)
    {
        if (GetGroup(entry.ContentId) is { NativeSymbol: null } local)
            return local.Id;

        var symbol = NativeSymbol(entry);
        return symbol == 0 ? Guid.Empty : NativeId(symbol);
    }

    public FriendGroup? GetGroup(ulong contentId) => GroupAssignments.TryGetValue(contentId, out var id)
        ? GroupDefinitions.FirstOrDefault(group => group.Id == id)
        : null;

    public void SetGroup(ulong contentId, Guid? id)
    {
        if (id is null || GroupDefinitions.All(group => group.Id != id.Value)) GroupAssignments.Remove(contentId);
        else GroupAssignments[contentId] = id.Value;
    }
}
