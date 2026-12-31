using Dalamud.Bindings.ImGui;
using Dalamud.Game.Config;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System.Numerics;

namespace NexusFriendList.UI.Theme;

public sealed record ThemeColors(
    uint Background,
    uint Row,
    uint Surface,
    uint Header,
    uint Group,
    uint Border,
    uint Text,
    uint MutedText,
    uint Accent,
    uint ScrollbarTrack,
    uint ScrollbarThumb,
    uint Success,
    uint Warning,
    uint Danger);

public sealed class CustomThemeProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public ThemeColors Colors { get; set; } = FriendListTheme.Presets[0].Colors;
}

internal sealed class FriendListTheme
{
    internal sealed record Preset(string Id, string Name, ThemeColors Colors);

    // ColorThemeType indexes the themed columns of the game's UIColor sheet.
    public static IReadOnlyList<Preset> Presets { get; } =
    [
        new("dark", "Dark", DarkColors(0x1F2124, 0x242629, 0x303336, 0x3D4043, 0x4D5256, 0xFFE0A0, 0x151719, 0x73787A)),
        new("light", "Light", LightColors(0xE0D9C9, 0xE6DFD0, 0xF2EBDB, 0xCFC4AE, 0xD6C9B0, 0x5D421A, 0xC6BCA8, 0x827257)),
        new("classic-ff", "Classic FF", DarkColors(0x121B42, 0x192451, 0x202C5E, 0x303D72, 0x374A83, 0xDFE8FF, 0x0B1330, 0x8195C5)),
        new("clear-blue", "Clear Blue", DarkColors(0x142C3C, 0x193649, 0x214257, 0x2A4D66, 0x325C77, 0xAEE5FF, 0x11232F, 0x679CB7)),
        new("clear-white", "Clear White", LightColors(0xDFE3E4, 0xE8EAEB, 0xF0F2F1, 0xD0D6D9, 0xD7DEE1, 0x344D64, 0xCAD1D3, 0x758790)),
        new("clear-green", "Clear Green", DarkColors(0x1C322C, 0x233E35, 0x2B4A3F, 0x35584C, 0x436553, 0xDEF2B8, 0x152B25, 0x789F82)),
        new("clear-grey", "Clear Grey", DarkColors(0x2B2F36, 0x313741, 0x3B424B, 0x474F5B, 0x505A66, 0xDFE6EF, 0x20252B, 0x848D9A)),
        new("clear-pink", "Clear Pink", LightColors(0xE7CEDA, 0xF2DBE6, 0xFAE7EF, 0xE2BFD2, 0xEBCADA, 0x692F50, 0xD6B3C4, 0x9E6484)),
    ];

    private readonly (ImGuiCol Slot, Vector4 Color)[] style;
    public ThemeColors Colors { get; }
    public Vector4 Text { get; }
    public Vector4 MutedText { get; }
    public Vector4 Accent { get; }
    public Vector4 GroupBackground { get; }
    public Vector4 Success { get; }
    public Vector4 Warning { get; }
    public Vector4 Danger { get; }

    public FriendListTheme(ThemeColors colors)
    {
        Colors = colors;
        Text = Rgba(colors.Text);
        MutedText = Rgba(colors.MutedText);
        Accent = Rgba(colors.Accent);
        GroupBackground = Rgba(colors.Group);
        Success = Rgba(colors.Success);
        Warning = Rgba(colors.Warning);
        Danger = Rgba(colors.Danger);

        var background = Rgba(colors.Background);
        var row = Rgba(colors.Row);
        var surface = Rgba(colors.Surface);
        var header = Rgba(colors.Header);
        var border = Rgba(colors.Border);
        var scrollThumb = Rgba(colors.ScrollbarThumb);
        var hovered = Vector4.Lerp(header, Accent, 0.12f);
        var active = Vector4.Lerp(header, Accent, 0.23f);

        style =
        [
            (ImGuiCol.Text, Text),
            (ImGuiCol.TextDisabled, MutedText),
            (ImGuiCol.WindowBg, background),
            (ImGuiCol.ChildBg, Vector4.Zero),
            (ImGuiCol.PopupBg, background),
            (ImGuiCol.Border, border),
            (ImGuiCol.BorderShadow, Vector4.Zero),
            (ImGuiCol.FrameBg, surface),
            (ImGuiCol.FrameBgHovered, hovered),
            (ImGuiCol.FrameBgActive, active),
            (ImGuiCol.TitleBg, header),
            (ImGuiCol.TitleBgActive, GroupBackground),
            (ImGuiCol.TitleBgCollapsed, header),
            (ImGuiCol.CheckMark, Accent),
            (ImGuiCol.Button, header),
            (ImGuiCol.ButtonHovered, hovered),
            (ImGuiCol.ButtonActive, active),
            (ImGuiCol.Header, header),
            (ImGuiCol.HeaderHovered, hovered),
            (ImGuiCol.HeaderActive, active),
            (ImGuiCol.Separator, border),
            (ImGuiCol.SeparatorHovered, hovered),
            (ImGuiCol.SeparatorActive, Accent),
            (ImGuiCol.Tab, header),
            (ImGuiCol.TabHovered, hovered),
            (ImGuiCol.TabActive, active),
            (ImGuiCol.TabUnfocused, header),
            (ImGuiCol.TabUnfocusedActive, active),
            (ImGuiCol.TableHeaderBg, header),
            (ImGuiCol.TableBorderStrong, border),
            (ImGuiCol.TableBorderLight, Vector4.Lerp(row, border, 0.7f)),
            (ImGuiCol.TableRowBg, row),
            (ImGuiCol.TableRowBgAlt, surface),
            (ImGuiCol.ScrollbarBg, Rgba(colors.ScrollbarTrack)),
            (ImGuiCol.ScrollbarGrab, scrollThumb),
            (ImGuiCol.ScrollbarGrabHovered, Vector4.Lerp(scrollThumb, Text, 0.22f)),
            (ImGuiCol.ScrollbarGrabActive, Vector4.Lerp(scrollThumb, Text, 0.42f)),
            (ImGuiCol.TextSelectedBg, Vector4.Lerp(surface, Accent, 0.28f)),
            (ImGuiCol.SliderGrab, scrollThumb),
            (ImGuiCol.SliderGrabActive, Accent),
            (ImGuiCol.ResizeGrip, border),
            (ImGuiCol.ResizeGripHovered, hovered),
            (ImGuiCol.ResizeGripActive, Accent),
            (ImGuiCol.NavHighlight, Accent),
        ];
    }

    public static unsafe Preset ReadNativePreset(IGameConfig gameConfig)
    {
        var stage = AtkStage.Instance();
        var holder = stage == null ? null : stage->AtkUIColorHolder;
        uint index;
        if (holder != null && holder->SetupState != 0)
            index = holder->ActiveColorThemeType;
        else
            gameConfig.TryGet(SystemConfigOption.ColorThemeType, out index);

        return index < Presets.Count ? Presets[(int)index] : Presets[0];
    }

    public ColorScope Push()
    {
        foreach (var (slot, color) in style)
            ImGui.PushStyleColor(slot, color);
        return new ColorScope(style.Length);
    }

    public readonly struct ColorScope(int count) : IDisposable
    {
        public void Dispose() => ImGui.PopStyleColor(count);
    }

    public static Vector4 Rgba(uint rgb) => new(
        ((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

    private static ThemeColors DarkColors(uint background, uint row, uint surface, uint header, uint group,
        uint accent, uint scrollTrack, uint scrollThumb) =>
        new(background, row, surface, header, group, header, 0xF2F2EE, 0xB6B7B6,
            accent, scrollTrack, scrollThumb, 0x81EDA7, 0xFFD890, 0xFF987A);

    private static ThemeColors LightColors(uint background, uint row, uint surface, uint header, uint group,
        uint accent, uint scrollTrack, uint scrollThumb) =>
        new(background, row, surface, header, group, scrollThumb, 0x24212A, 0x57505A,
            accent, scrollTrack, scrollThumb, 0x205234, 0x68470F, 0x8B2D2B);
}
