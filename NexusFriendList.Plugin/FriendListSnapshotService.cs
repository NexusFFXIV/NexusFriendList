using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Info;

namespace NexusFriendList;

/// <summary>
/// Reads the native friend-list proxy without mutating game state. Remote
/// friendship and block claims are deliberately represented as Unknown unless
/// the game exposes a local flag that proves them.
/// </summary>
public sealed unsafe class FriendListSnapshotService
{
    private readonly IPluginLog log;
    private readonly Dictionary<ulong, FriendListEntry> entries = new();
    private string? lastFailure;

    public FriendListSnapshotService(IPluginLog log) => this.log = log;

    public IReadOnlyCollection<FriendListEntry> Entries => entries.Values;

    public bool TryRefresh()
    {
        var proxy = InfoProxyFriendList.Instance();
        if (proxy is null)
            return false;

        try
        {
            entries.Clear();
            var blacklist = InfoProxyBlacklist.Instance();
            foreach (var character in proxy->CharDataSpan)
            {
                var relationship = (character.ExtraFlags & 0x40) != 0
                    ? FriendRelationshipState.PendingApproval
                    : (character.ExtraFlags & 0x10) != 0
                        ? FriendRelationshipState.Confirmed
                        : FriendRelationshipState.Unknown;

                var localBlock = LocalBlockState.None;
                if (blacklist is not null)
                {
                    localBlock = blacklist->GetBlockResultType(character.AccountId, character.ContentId) switch
                    {
                        InfoProxyBlacklist.BlockResultType.BlockedByAccountId => LocalBlockState.Account,
                        InfoProxyBlacklist.BlockResultType.BlockedByContentId => LocalBlockState.Character,
                        _ => LocalBlockState.None,
                    };
                }

                entries[character.ContentId] = new FriendListEntry(
                    character.ContentId,
                    character.AccountId,
                    character.CurrentWorld,
                    character.HomeWorld,
                    character.State,
                    character.ExtraFlags,
                    relationship,
                    localBlock);
            }

            lastFailure = null;
            return true;
        }
        catch (Exception ex)
        {
            if (lastFailure != ex.GetType().FullName)
            {
                lastFailure = ex.GetType().FullName;
                log.Error(ex, "NexusFriendList could not read the native friend-list proxy.");
            }

            return false;
        }
    }
}
