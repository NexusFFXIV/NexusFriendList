using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using NexusFriendList.Configuration;
using NexusFriendList.Models;

namespace NexusFriendList.Services;

internal sealed unsafe class NativeFriendGroupController
{
    private const string SetFriendGroupSignature =
        "48 89 5C 24 10 48 89 74 24 18 57 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? " +
        "48 33 C4 48 89 84 24 ?? ?? ?? ?? 48 8B 01 41 0F B6 F0 8B FA 48 8B D9 FF 50 20 3B F8";
    private readonly delegate* unmanaged<InfoProxyFriendList*, uint, byte, byte> setFriendGroup;
    private readonly FriendListSnapshotService snapshot;
    private readonly FriendListSettings settings;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IPluginLog log;
    private (ulong ContentId, Guid GroupId, int Symbol, long Deadline)? pendingGroup;
    internal string? Error { get; private set; }

    internal NativeFriendGroupController(ISigScanner scanner, FriendListSnapshotService snapshot, FriendListSettings settings, IDalamudPluginInterface pluginInterface, IPluginLog log)
    {
        this.snapshot = snapshot; this.settings = settings; this.pluginInterface = pluginInterface; this.log = log;
        if (scanner.TryScanText(SetFriendGroupSignature, out var address))
            setFriendGroup = (delegate* unmanaged<InfoProxyFriendList*, uint, byte, byte>)address;
    }

    internal void Assign(FriendListEntry entry, FriendGroup? group)
    {
        if (pendingGroup.HasValue)
            return;

        Error = null;
        var id = group?.Id ?? Guid.Empty;
        var symbol = group?.NativeSymbol ?? 0;
        if (FriendListSettings.NativeSymbol(entry) == symbol)
        {
            SaveAssignment(entry.ContentId, id);
            return;
        }

        if (setFriendGroup == null)
        {
            Fail("Die native Gruppenfunktion ist in dieser FF14-Version nicht verfügbar.");
            return;
        }

        var proxy = InfoProxyFriendList.Instance();
        if (proxy == null || proxy->CharData == null)
        {
            Fail("Die native Freundesliste ist gerade nicht bereit.");
            return;
        }

        for (uint index = 0; index < proxy->EntryCount; index++)
        {
            var friend = proxy->GetEntry(index);
            if (friend == null || friend->ContentId != entry.ContentId)
                continue;

            if ((int)friend->Group == symbol)
            {
                SaveAssignment(entry.ContentId, id);
                return;
            }

            if (setFriendGroup(proxy, index, (byte)symbol) == 0)
            {
                Fail("FF14 konnte die Gruppenzuordnung nicht anfordern.");
                return;
            }

            pendingGroup = (entry.ContentId, id, symbol, Environment.TickCount64 + 5000);
            return;
        }

        Fail("Der Charakter wurde in der nativen Freundesliste nicht gefunden.");
    }

    internal void AdvanceNativeGroupChange()
    {
        if (pendingGroup is not { } change)
            return;

        if (snapshot.TryRefresh() && snapshot.Entries.Any(entry =>
                entry.ContentId == change.ContentId && FriendListSettings.NativeSymbol(entry) == change.Symbol))
        {
            pendingGroup = null;
            SaveAssignment(change.ContentId, change.GroupId);
        }
        else if (Environment.TickCount64 >= change.Deadline)
        {
            Fail("FF14 hat die Gruppenzuordnung nicht bestätigt.");
        }
    }

    private void SaveAssignment(ulong contentId, Guid groupId)
    {
        var group = settings.GroupDefinitions.FirstOrDefault(group => group.Id == groupId);
        settings.SetGroup(contentId, group is { NativeSymbol: null } ? group.Id : null);
        pluginInterface.SavePluginConfig(settings);
    }

    private void Fail(string message)
    {
        pendingGroup = null;
        Error = message;
        log.Warning("Friend group change failed: {Message}", message);
    }
}
