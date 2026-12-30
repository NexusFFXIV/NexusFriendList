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
            Groups[contentId] = group.Trim();
    }
}
