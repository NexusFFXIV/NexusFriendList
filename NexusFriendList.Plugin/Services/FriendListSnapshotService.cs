using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Arrays;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

using NexusFriendList.Models;

namespace NexusFriendList.Services;

/// <summary>
/// Reads the native friend-list proxy without mutating game state. Remote
/// friendship and block claims are deliberately represented as Unknown unless
/// the game exposes a local flag that proves them.
/// </summary>
public sealed unsafe class FriendListSnapshotService : IDisposable
{
    private delegate nint AddDetailData(InfoProxyDetail* proxy, InfoProxyDetail.AddDataPacket* packet, uint count);

    private readonly IPluginLog log;
    private readonly IGameInteropProvider interop;
    private readonly IObjectTable objectTable;
    private readonly FriendPlayerInfoCache playerInfoCache;
    private readonly Dictionary<ulong, FriendListEntry> entries = new();
    private readonly Dictionary<(ushort World, string Tag, string Name), byte> freeCompanyAffiliations = new();
    private readonly ConcurrentDictionary<ulong, (string Tag, string Name, InfoProxyDetail.AddDataPacket.ClassJobEntry[] Jobs)> details = new();
    private Hook<AddDetailData>? detailHook;
    private bool detailHookAttempted;
    private string? lastFailure;

    public FriendListSnapshotService(IPluginLog log, IGameInteropProvider interop, IObjectTable objectTable, string configDirectory)
    {
        this.log = log;
        this.interop = interop;
        this.objectTable = objectTable;
        playerInfoCache = new FriendPlayerInfoCache(log, configDirectory);
    }

    public void Dispose()
    {
        detailHook?.Dispose();
        playerInfoCache.Save(force: true);
    }

    public IReadOnlyCollection<FriendListEntry> Entries => entries.Values;

    public FriendListEntry WithCachedPlayerInfo(FriendListEntry entry) => playerInfoCache.FillMissing(entry);

    public void ReadFreeCompanyProfile()
    {
        var profile = AgentFreeCompanyProfile.Instance();
        // The low 32 bits of the request field are 2 after the native agent has applied the profile response.
        if (profile == null || (uint)profile->RequestId != 2u || profile->World == 0 ||
            (byte)profile->GrandCompany is < 1 or > 3)
            return;

        var name = profile->Name.ToString();
        var tag = profile->Tag.ToString();
        if (name.Length > 0 && tag.Length > 0)
            freeCompanyAffiliations[(profile->World, tag, name)] = (byte)profile->GrandCompany;
    }

    public bool TryRefresh()
    {
        var proxy = InfoProxyFriendList.Instance();
        if (proxy is null)
            return false;

        try
        {
            EnableDetailReader();
            entries.Clear();
            var blacklist = InfoProxyBlacklist.Instance();
            var ownCompany = InfoProxyFreeCompany.Instance();
            var ownCompanyMembers = InfoProxyFreeCompanyMember.Instance();
            var ownCompanyRosterReady = ownCompany != null && ownCompany->Id != 0 &&
                ownCompanyMembers != null && ownCompanyMembers->FreeCompanyId == ownCompany->Id;
            var nativeNumbers = FriendListNumberArray.Instance();
            var nativeStrings = FriendListStringArray.Instance();
            for (var index = 0; index < proxy->CharDataSpan.Length; index++)
            {
                var character = proxy->GetEntry((uint)index);
                if (character == null)
                    continue;

                var relationship = (character->ExtraFlags & 0x40) != 0
                    ? FriendRelationshipState.PendingApproval
                    : (character->ExtraFlags & 0x10) != 0
                        ? FriendRelationshipState.Confirmed
                        : FriendRelationshipState.Unknown;

                var localBlock = LocalBlockState.None;
                if (blacklist is not null)
                {
                    localBlock = blacklist->GetBlockResultType(character->AccountId, character->ContentId) switch
                    {
                        InfoProxyBlacklist.BlockResultType.BlockedByAccountId => LocalBlockState.Account,
                        InfoProxyBlacklist.BlockResultType.BlockedByContentId => LocalBlockState.Character,
                        _ => LocalBlockState.None,
                    };
                }

                var tag = ReadFreeCompanyTag(character);
                details.TryGetValue(character->ContentId, out var detail);
                var companyName = tag.Length > 0 && tag == detail.Tag ? detail.Name : null;
                byte companyAffiliation = 0;
                if (ownCompanyRosterReady && tag.Length > 0 && character->HomeWorld == ownCompany->HomeWorldId &&
                    ownCompanyMembers->GetEntryByContentId(character->ContentId) != null)
                {
                    companyName = ownCompany->NameString;
                    companyAffiliation = (byte)ownCompany->GrandCompany;
                }
                else if (companyName is { Length: > 0 })
                {
                    freeCompanyAffiliations.TryGetValue((character->HomeWorld, tag, companyName), out companyAffiliation);
                }
                var jobId = character->Job;
                ushort level = 0;
                var name = ReadName(character);
                uint statusIconId = 0;
                string? statusText = null;
                if (nativeNumbers != null && nativeStrings != null &&
                    index < nativeNumbers->Friends.Length && nativeNumbers->TotalFriendCount == proxy->EntryCount)
                {
                    // The native row uses the same slot as the proxy. Check the name
                    // before using it while the game is rebuilding either list.
                    ref var nativeRow = ref nativeStrings->Friends[index];
                    var nativeName = nativeRow.PlayerName.Value;
                    if (nativeName != null &&
                        Dalamud.Memory.MemoryHelper.ReadSeStringNullTerminated((nint)nativeName).TextValue
                            .Contains(name, StringComparison.Ordinal))
                    {
                        ref var nativeValues = ref nativeNumbers->Friends[index];
                        statusIconId = (uint)Math.Max(0, nativeValues.StatusIconId);
                        // The native row pairs its level with the icon from the 62000 class/job set.
                        const int firstJobIcon = 62000;
                        if (nativeValues.JobIconId is > firstJobIcon and < firstJobIcon + 100 &&
                            nativeValues.Level is > 0 and <= byte.MaxValue)
                        {
                            jobId = (byte)(nativeValues.JobIconId - firstJobIcon);
                            level = (ushort)nativeValues.Level;
                        }

                        var status = nativeRow.Status.Value;
                        if (status != null)
                            statusText = Dalamud.Memory.MemoryHelper.ReadSeStringNullTerminated((nint)status).TextValue;
                    }
                }

                if (level == 0 && detail.Jobs is { } knownJobs)
                    level = Array.Find(knownJobs, job => job.ClassJobId == jobId).Level;

                entries[character->ContentId] = new FriendListEntry(
                    character->ContentId,
                    name,
                    character->AccountId,
                    character->CurrentWorld,
                    character->HomeWorld,
                    tag,
                    (byte)character->GrandCompany,
                    jobId,
                    character->Location,
                    character->Languages,
                    character->State,
                    character->ExtraFlags,
                    relationship,
                    localBlock)
                {
                    Level = level,
                    FreeCompanyName = companyName,
                    FreeCompanyGrandCompany = companyAffiliation,
                    StatusIconId = statusIconId,
                    StatusText = statusText,
                };
            }

            foreach (var player in objectTable.PlayerObjects)
            {
                var character = (Character*)player.Address;
                if (character == null || character->ClassJob == 0 ||
                    !entries.TryGetValue(character->ContentId, out var entry))
                    continue;

                entries[character->ContentId] = entry with
                {
                    Job = character->ClassJob,
                    Level = character->Level > 0 || character->ClassJob != entry.Job ? character->Level : entry.Level,
                };
            }

            foreach (var entry in entries.Values)
                playerInfoCache.Observe(entry);
            playerInfoCache.Save();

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

    private void EnableDetailReader()
    {
        if (detailHookAttempted)
            return;

        var proxy = InfoProxyDetail.Instance();
        if (proxy == null)
            return;

        detailHookAttempted = true;
        try
        {
            detailHook = interop.HookFromAddress<AddDetailData>(
                (nint)proxy->InfoProxyInterface.VirtualTable->AddData, OnDetailReceived);
            detailHook.Enable();
        }
        catch (Exception ex)
        {
            log.Warning(ex, "NexusFriendList could not observe native character details.");
        }
    }

    private nint OnDetailReceived(InfoProxyDetail* proxy, InfoProxyDetail.AddDataPacket* packet, uint count)
    {
        try
        {
            if (packet != null && packet->ContentId != 0 && packet->ContentId == proxy->RequestedContentId)
            {
                var friends = InfoProxyFriendList.Instance();
                var friend = friends == null ? null : friends->GetEntryByContentId(packet->ContentId);
                if (friend != null)
                {
                    var jobs = packet->ClassJobEntries.ToArray();
                    if (jobs.Any(job => job.Level > 0))
                        details[packet->ContentId] = (ReadFreeCompanyTag(friend), packet->FcNameString, jobs);
                }
            }
        }
        catch (Exception ex)
        {
            log.Warning(ex, "NexusFriendList could not read native character details.");
        }

        return detailHook!.Original(proxy, packet, count);
    }

    private static string ReadName(InfoProxyCommonList.CharacterData* character)
    {
        var value = Marshal.PtrToStringUTF8((nint)character + 0x32, 32)?.TrimEnd('\0', ' ');
        return string.IsNullOrWhiteSpace(value) ? $"#{character->ContentId:X}" : value;
    }

    private static string ReadFreeCompanyTag(InfoProxyCommonList.CharacterData* character)
    {
        var value = Marshal.PtrToStringUTF8((nint)character + 0x52, 6)?.TrimEnd('\0', ' ');
        return value ?? string.Empty;
    }
}
