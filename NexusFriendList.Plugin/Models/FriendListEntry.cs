using FFXIVClientStructs.FFXIV.Client.UI.Info;

namespace NexusFriendList.Models;

public enum FriendRelationshipState
{
    Confirmed,
    PendingApproval,
    Unknown,
}

public enum LocalBlockState
{
    None,
    Account,
    Character,
}

public sealed record FriendListEntry(
    ulong ContentId,
    string Name,
    ulong AccountId,
    ushort CurrentWorld,
    ushort HomeWorld,
    string FreeCompanyTag,
    byte GrandCompany,
    byte Job,
    ushort Location,
    InfoProxyCommonList.CharacterData.LanguageMask Languages,
    InfoProxyCommonList.CharacterData.OnlineStatus OnlineStatus,
    uint ExtraFlags,
    FriendRelationshipState Relationship,
    LocalBlockState LocalBlock)
{
    public bool IsOtherWorld => CurrentWorld != HomeWorld;
    internal bool HasKnownName => Name.Length > 0 && Name[0] != '#';
    public ushort Level { get; init; }
    public string? FreeCompanyName { get; init; }
    public byte FreeCompanyGrandCompany { get; init; }
    public uint StatusIconId { get; init; }
    public string? StatusText { get; init; }
}
