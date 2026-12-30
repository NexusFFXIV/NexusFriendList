using Dalamud.Configuration;

namespace NexusFriendList;

public enum FriendSortMode
{
    FavoritesThenOnline,
    Alphabetical,
    HomeWorld,
    CurrentWorld,
}

public sealed class FriendListSettings : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public bool OverlayEnabled { get; set; } = true;
    public bool DiagnosticsEnabled { get; set; }
    public FriendSortMode SortMode { get; set; } = FriendSortMode.FavoritesThenOnline;
    public HashSet<ulong> Favorites { get; set; } = new();
    public Dictionary<ulong, string> Groups { get; set; } = new();
    public HashSet<string> GroupNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public float NameColumnWidth { get; set; } = 320f;
    public float JobColumnWidth { get; set; } = 64f;
    public float LocationColumnWidth { get; set; } = 78f;
    public float FreeCompanyColumnWidth { get; set; } = 64f;
    public float GrandCompanyColumnWidth { get; set; } = 42f;
    public float LanguageColumnWidth { get; set; } = 86f;

    public void NormalizeGroups()
    {
        GroupNames ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Groups ??= new Dictionary<ulong, string>();

        foreach (var group in Groups.Values.Where(value => !string.IsNullOrWhiteSpace(value)))
            GroupNames.Add(group.Trim());

        var knownGroups = GroupNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var contentId in Groups.Keys.ToArray())
        {
            var group = Groups[contentId].Trim();
            if (group.Length == 0 || !knownGroups.Contains(group))
                Groups.Remove(contentId);
            else
                Groups[contentId] = group;
        }
    }

    public bool CreateGroup(string? group)
    {
        var normalized = group?.Trim();
        return !string.IsNullOrWhiteSpace(normalized) && GroupNames.Add(normalized);
    }

    public void DeleteGroup(string group)
    {
        GroupNames.Remove(group);
        foreach (var contentId in Groups
                     .Where(pair => string.Equals(pair.Value, group, StringComparison.OrdinalIgnoreCase))
                     .Select(pair => pair.Key)
                     .ToArray())
            Groups.Remove(contentId);
    }

    public void ToggleFavorite(ulong contentId)
    {
        if (!Favorites.Add(contentId))
            Favorites.Remove(contentId);
    }

    public void SetGroup(ulong contentId, string? group)
    {
        if (string.IsNullOrWhiteSpace(group))
            Groups.Remove(contentId);
        else
        {
            var normalized = group.Trim();
            if (GroupNames.Contains(normalized))
                Groups[contentId] = normalized;
            else
                Groups.Remove(contentId);
        }
    }
}
