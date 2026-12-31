using NexusFriendList.Configuration;
using NexusFriendList.Models;

namespace NexusFriendList.Services;

internal static class FriendListOrganizer
{
    internal static IEnumerable<FriendListEntry> Order(IEnumerable<FriendListEntry> source, FriendListSettings settings)
    {
        return source.Select(entry => new
            {
                Entry = entry,
                GroupId = settings.ResolveGroup(entry),
                Online = entry.OnlineStatus.HasFlag(FFXIVClientStructs.FFXIV.Client.UI.Info.InfoProxyCommonList.CharacterData.OnlineStatus.Online),
            })
            .OrderBy(item => GroupRank(item.GroupId, settings))
            .ThenByDescending(item => item.Online)
            .ThenBy(item => settings.SortMode switch
            {
                FriendSortMode.HomeWorld => item.Entry.HomeWorld,
                FriendSortMode.CurrentWorld => item.Entry.CurrentWorld,
                _ => 0,
            })
            .ThenBy(item => item.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .Select(item => item.Entry);
    }

    private static int GroupRank(Guid groupId, FriendListSettings settings)
    {
        if (groupId == Guid.Empty) return int.MaxValue;
        var index = settings.GroupDefinitions.FindIndex(group => group.Id == groupId);
        return index < 0 ? int.MaxValue - 1 : index;
    }
}
