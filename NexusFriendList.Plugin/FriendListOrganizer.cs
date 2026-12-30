namespace NexusFriendList;

public static class FriendListOrganizer
{
    public static IEnumerable<FriendListEntry> Order(IEnumerable<FriendListEntry> source, FriendListSettings settings)
    {
        var query = source.Select(entry => new
        {
            Entry = entry,
            Favorite = settings.Favorites.Contains(entry.ContentId),
            Group = settings.Groups.TryGetValue(entry.ContentId, out var group) ? group : string.Empty,
            Online = entry.OnlineStatus != FFXIVClientStructs.FFXIV.Client.UI.Info.InfoProxyCommonList.CharacterData.OnlineStatus.Offline,
        });

        return settings.SortMode switch
        {
            FriendSortMode.Alphabetical => query.OrderByDescending(x => x.Favorite).ThenBy(x => x.Group, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Entry.Name, StringComparer.OrdinalIgnoreCase).Select(x => x.Entry),
            FriendSortMode.HomeWorld => query.OrderByDescending(x => x.Favorite).ThenBy(x => x.Entry.HomeWorld).ThenBy(x => x.Entry.Name, StringComparer.OrdinalIgnoreCase).Select(x => x.Entry),
            FriendSortMode.CurrentWorld => query.OrderByDescending(x => x.Favorite).ThenBy(x => x.Entry.CurrentWorld).ThenBy(x => x.Entry.Name, StringComparer.OrdinalIgnoreCase).Select(x => x.Entry),
            _ => query.OrderByDescending(x => x.Favorite).ThenByDescending(x => x.Online).ThenBy(x => x.Group, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Entry.Name, StringComparer.OrdinalIgnoreCase).Select(x => x.Entry),
        };
    }
}
