using Dalamud.Bindings.ImGui;
using System.Numerics;

using NexusFriendList.Configuration;
using NexusFriendList.UI.Theme;

namespace NexusFriendList.UI.Settings;

internal static class FriendListThemeEditor
{
    internal static bool Draw(FriendListSettings settings, FriendListTheme.Preset native)
    {
        var custom = settings.SelectedCustomTheme;
        var preset = settings.SelectedPreset;
        var autoLabel = $"Auto ({native.Name})";
        var selectedLabel = custom is not null ? DisplayName(custom) : preset?.Name ?? autoLabel;
        var changed = false;

        ImGui.SetNextItemWidth(Math.Min(280f, ImGui.GetContentRegionAvail().X * 0.65f));
        if (ImGui.BeginCombo("Profil", selectedLabel))
        {
            if (ImGui.Selectable(autoLabel, settings.ThemeId == "auto"))
                changed = Select(settings, "auto");

            foreach (var item in FriendListTheme.Presets)
            {
                if (ImGui.Selectable(item.Name, item.Id == settings.ThemeId))
                    changed = Select(settings, item.Id);
            }

            if (settings.CustomThemes.Count > 0)
                ImGui.Separator();
            foreach (var item in settings.CustomThemes)
            {
                var id = item.Id.ToString("N");
                if (ImGui.Selectable($"{DisplayName(item)}##{id}", item == custom))
                    changed = Select(settings, id);
            }
            ImGui.EndCombo();
        }

        custom = settings.SelectedCustomTheme;
        preset = settings.SelectedPreset;
        if (ImGui.Button("Als eigenes Profil kopieren"))
        {
            var sourceName = custom is not null ? DisplayName(custom) : (preset ?? native).Name;
            var name = $"{sourceName} (Kopie)";
            for (var copy = 2; settings.CustomThemes.Any(item => item.Name == name); copy++)
                name = $"{sourceName} (Kopie {copy})";

            custom = new CustomThemeProfile { Name = name, Colors = custom?.Colors ?? (preset ?? native).Colors };
            settings.CustomThemes.Add(custom);
            changed = Select(settings, custom.Id.ToString("N"));
        }

        if (custom is null)
            return changed;

        ImGui.SameLine();
        if (ImGui.Button("Profil löschen"))
            ImGui.OpenPopup("Profil löschen?");

        if (ImGui.BeginPopup("Profil löschen?"))
        {
            ImGui.TextUnformatted($"„{DisplayName(custom)}“ löschen?");
            if (ImGui.Button("Löschen"))
            {
                settings.CustomThemes.Remove(custom);
                ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
                return Select(settings, "auto");
            }
            ImGui.SameLine();
            if (ImGui.Button("Abbrechen"))
                ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        var profileName = custom.Name ?? string.Empty;
        ImGui.SetNextItemWidth(Math.Min(280f, ImGui.GetContentRegionAvail().X * 0.65f));
        if (ImGui.InputTextWithHint("Name", "Eigenes Profil", ref profileName, 64))
        {
            custom.Name = profileName;
            changed = true;
        }

        var colors = custom.Colors;
        ImGui.PushItemWidth(Math.Min(180f, ImGui.GetContentRegionAvail().X * 0.52f));
        if (ImGui.CollapsingHeader("Flächen", ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (EditColor("Fenster und Tooltips", colors.Background, out var background)) colors = colors with { Background = background };
            if (EditColor("Tabellenzeilen", colors.Row, out var row)) colors = colors with { Row = row };
            if (EditColor("Zweite Zeilenfarbe und Felder", colors.Surface, out var surface)) colors = colors with { Surface = surface };
            if (EditColor("Kopfzeile und Schaltflächen", colors.Header, out var header)) colors = colors with { Header = header };
            if (EditColor("Gruppenzeilen", colors.Group, out var group)) colors = colors with { Group = group };
            if (EditColor("Rahmen und Trennlinien", colors.Border, out var border)) colors = colors with { Border = border };
        }

        if (ImGui.CollapsingHeader("Text und Status"))
        {
            if (EditColor("Text", colors.Text, out var text)) colors = colors with { Text = text };
            if (EditColor("Sekundärer Text", colors.MutedText, out var muted)) colors = colors with { MutedText = muted };
            if (EditColor("Akzent", colors.Accent, out var accent)) colors = colors with { Accent = accent };
            if (EditColor("Bestätigt", colors.Success, out var success)) colors = colors with { Success = success };
            if (EditColor("Ausstehend", colors.Warning, out var warning)) colors = colors with { Warning = warning };
            if (EditColor("Gesperrt", colors.Danger, out var danger)) colors = colors with { Danger = danger };
        }

        if (ImGui.CollapsingHeader("Scrollleiste"))
        {
            if (EditColor("Schiene", colors.ScrollbarTrack, out var track)) colors = colors with { ScrollbarTrack = track };
            if (EditColor("Griff", colors.ScrollbarThumb, out var thumb)) colors = colors with { ScrollbarThumb = thumb };
        }
        ImGui.PopItemWidth();

        if (colors != custom.Colors)
        {
            custom.Colors = colors;
            changed = true;
        }
        return changed;
    }

    private static bool Select(FriendListSettings settings, string id)
    {
        if (settings.ThemeId == id)
            return false;
        settings.ThemeId = id;
        return true;
    }

    private static string DisplayName(CustomThemeProfile profile) =>
        string.IsNullOrWhiteSpace(profile.Name) ? "Eigenes Profil" : profile.Name.Trim();

    private static bool EditColor(string label, uint rgb, out uint value)
    {
        var rgba = FriendListTheme.Rgba(rgb);
        var color = new Vector3(rgba.X, rgba.Y, rgba.Z);
        value = rgb;
        if (!ImGui.ColorEdit3(label, ref color, ImGuiColorEditFlags.DisplayHex))
            return false;

        value = (Channel(color.X) << 16) | (Channel(color.Y) << 8) | Channel(color.Z);
        return value != rgb;
    }

    private static uint Channel(float value) => (uint)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);
}
