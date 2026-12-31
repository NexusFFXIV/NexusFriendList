using NexusFriendList.Configuration;

namespace NexusFriendList.UI;

internal static class FriendGroupPresentation
{
    public static string Label(FriendGroup? group)
    {
        if (group is null) return "Ohne Gruppe";
        if (group.NativeSymbol is not int symbol) return group.Name;
        if (symbol == 1) return "★ Favoriten";
        var icon = Icon(symbol);
        return string.IsNullOrWhiteSpace(group.Name) ? icon : $"{icon} {group.Name.Trim()}";
    }

    public static string Icon(int symbol) => symbol switch
    {
        1 => "★",
        2 => "●",
        3 => "▲",
        4 => "◆",
        5 => "♥",
        6 => "♠",
        7 => "♣",
        _ => string.Empty,
    };
}
