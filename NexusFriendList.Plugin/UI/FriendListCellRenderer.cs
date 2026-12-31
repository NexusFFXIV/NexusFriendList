using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;
using NexusFriendList.Configuration;
using NexusFriendList.Models;
using NexusFriendList.UI.Theme;
using System.Numerics;

namespace NexusFriendList.UI;

internal sealed class FriendListCellRenderer(IDataManager dataManager, ITextureProvider textureProvider)
{
    private IDataManager DataManager { get; } = dataManager;
    private ITextureProvider TextureProvider { get; } = textureProvider;

    internal void SetupColumns(FriendListSettings settings)
    {
        // Fixed widths are shared by the header and scrollable body. This
        // avoids the scrollbar changing the stretch calculation only in the
        // body table and shifting the column separators.
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, settings.NameColumnWidth);
        ImGui.TableSetupColumn("Klasse", ImGuiTableColumnFlags.WidthFixed, settings.JobColumnWidth);
        ImGui.TableSetupColumn("Ort", ImGuiTableColumnFlags.WidthFixed, settings.LocationColumnWidth);
        ImGui.TableSetupColumn("FG", ImGuiTableColumnFlags.WidthFixed, settings.FreeCompanyColumnWidth);
        ImGui.TableSetupColumn("Sprache", ImGuiTableColumnFlags.WidthFixed, settings.LanguageColumnWidth);
    }

    internal void DrawOnlineStatus(FriendListEntry entry, bool online)
    {
        var fallbackLabel = online ? "Online" : "Offline";
        var iconId = entry.StatusIconId != 0 ? entry.StatusIconId : online ? 61505u : 61504u;
        var icon = TextureProvider.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrDefault();
        if (icon is not null && icon.Handle != 0)
            ImGui.Image(icon.Handle, new Vector2(16f, 16f));
        else
            ImGui.TextUnformatted("•");

        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.TextUnformatted(string.IsNullOrWhiteSpace(entry.StatusText) ? fallbackLabel : entry.StatusText);
            ImGui.EndTooltip();
        }
    }

    internal void DrawClassCell(FriendListEntry entry)
    {
        var cellMin = ImGui.GetCursorScreenPos();
        var job = entry.Job > 0 ? DataManager.GetExcelSheet<ClassJob>()?.GetRowOrDefault(entry.Job) : null;
        var hasGrandCompany = entry.GrandCompany is >= 1 and <= 3;

        if (job is { } classJob)
            DrawClassIcon(62100u + classJob.RowId, classJob.Abbreviation.ExtractText());

        if (entry.Level > 0)
        {
            if (job.HasValue)
                ImGui.SameLine(0, 4);
            ImGui.TextUnformatted(entry.Level.ToString());
        }

        if (hasGrandCompany)
        {
            if (job.HasValue || entry.Level > 0)
                ImGui.SameLine(0, 4);
            DrawGrandCompanyIcon(entry.GrandCompany);
        }
        else if (!job.HasValue && entry.Level == 0)
            ImGui.TextDisabled("—");
    }

    internal void DrawFreeCompanyCell(FriendListEntry entry)
    {
        if (entry.FreeCompanyGrandCompany is >= 1 and <= 3)
        {
            DrawGrandCompanyIcon(entry.FreeCompanyGrandCompany, 14f);
            ImGui.SameLine(0, 3f);
        }

        ImGui.TextDisabled(entry.FreeCompanyTag.Length > 0 ? $"<{entry.FreeCompanyTag}>" : "—");
    }

    private void DrawGrandCompanyIcon(byte company, float size = 18f)
    {
        var abbreviation = company switch { 1 => "MS", 2 => "MV", _ => "LU" };
        DrawClassIcon(60870u + company, abbreviation, size);
    }

    private string? GetGrandCompanyName(byte company) =>
        DataManager.GetExcelSheet<GrandCompany>()?.GetRowOrDefault(company)?.Name.ExtractText();

    private void DrawClassIcon(uint iconId, string abbreviation, float size = 18f)
    {
        var icon = TextureProvider.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrDefault();
        if (icon is not null && icon.Handle != 0)
            ImGui.Image(icon.Handle, new Vector2(size, size));
        else
            ImGui.TextUnformatted(abbreviation);
    }

    internal string GetLocationOrWorld(FriendListEntry entry)
    {
        if (entry.Location != 0)
        {
            var territory = DataManager.GetExcelSheet<TerritoryType>()?.GetRowOrDefault(entry.Location);
            if (territory?.PlaceName.ValueNullable?.Name.ExtractText() is { Length: > 0 } name)
                return name;
        }

        // Cross-world friends often have no territory until their details are
        // selected in the native list. Their world is still available and is
        // more useful than displaying the raw numeric ID or an empty cell.
        var worldId = entry.CurrentWorld != 0 ? entry.CurrentWorld : entry.HomeWorld;
        if (worldId != 0)
        {
            var world = DataManager.GetExcelSheet<World>()?.GetRowOrDefault(worldId);
            if (world?.Name.ExtractText() is { Length: > 0 } worldName)
                return worldName;
        }

        return "—";
    }

    internal void DrawLanguages(InfoProxyCommonList.CharacterData.LanguageMask languages, FriendListTheme theme)
    {
        if (languages == InfoProxyCommonList.CharacterData.LanguageMask.None)
        {
            ImGui.TextDisabled("—");
            return;
        }

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(1, 0));
        DrawLanguage("J", ((uint)languages & 0x1u) != 0, theme);
        ImGui.SameLine();
        DrawLanguage("E", ((uint)languages & 0x2u) != 0, theme);
        ImGui.SameLine();
        DrawLanguage("D", ((uint)languages & 0x4u) != 0, theme);
        ImGui.SameLine();
        DrawLanguage("F", ((uint)languages & 0x8u) != 0, theme);
        ImGui.PopStyleVar();
    }

    private string GetLanguageDescription(InfoProxyCommonList.CharacterData.LanguageMask languages)
    {
        var names = new List<string>();
        if (((uint)languages & 0x1u) != 0) names.Add("日本語");
        if (((uint)languages & 0x2u) != 0) names.Add("English");
        if (((uint)languages & 0x4u) != 0) names.Add("Deutsch");
        if (((uint)languages & 0x8u) != 0) names.Add("Français");
        return names.Count == 0 ? "Keine Sprache angegeben" : string.Join(", ", names);
    }

    private void DrawLanguage(string label, bool active, FriendListTheme theme)
    {
        ImGui.TextColored(active ? theme.Text : theme.MutedText, label);
    }

    internal void DrawRowCellTooltip(FriendListEntry entry, string location)
    {
        var column = ImGuiP.TableGetHoveredColumn();
        if (column is < 1 or > 4 || !ImGui.IsWindowHovered())
            return;

        var table = ImGuiP.GetCurrentTable();
        var mouseY = ImGui.GetMousePos().Y;
        var bottom = Math.Max(table.RowPosY2, ImGui.GetItemRectMax().Y + ImGui.GetStyle().CellPadding.Y);
        if (mouseY < table.RowPosY1 || mouseY >= bottom)
            return;

        ImGui.BeginTooltip();
        switch (column)
        {
            case 1:
                DrawClassDetails(entry);
                break;
            case 2:
                ImGui.TextUnformatted(location);
                break;
            case 3:
                DrawFreeCompanyDetails(entry);
                break;
            case 4:
                ImGui.TextUnformatted(GetLanguageDescription(entry.Languages));
                break;
        }
        ImGui.EndTooltip();
    }

    private void DrawClassDetails(FriendListEntry entry)
    {
        var job = entry.Job > 0 ? DataManager.GetExcelSheet<ClassJob>()?.GetRowOrDefault(entry.Job) : null;
        var company = entry.GrandCompany is >= 1 and <= 3 ? GetGrandCompanyName(entry.GrandCompany) : null;
        if (job is { } knownJob)
            ImGui.TextUnformatted($"Klasse: {knownJob.Name.ExtractText()}");
        if (entry.Level > 0)
            ImGui.TextUnformatted($"Stufe: {entry.Level}");
        if (company is { } companyName)
            ImGui.TextUnformatted($"Staatliche Gesellschaft: {companyName}");
        if (!job.HasValue && entry.Level == 0 && company is null)
            ImGui.TextUnformatted("Keine Klassendaten verfügbar.");
    }

    private void DrawFreeCompanyDetails(FriendListEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.FreeCompanyTag))
        {
            ImGui.TextUnformatted("Keine Freie Gesellschaft angegeben");
            return;
        }

        if (!string.IsNullOrWhiteSpace(entry.FreeCompanyName))
            ImGui.TextUnformatted($"Freie Gesellschaft: {entry.FreeCompanyName}");
        ImGui.TextUnformatted($"Kürzel: <{entry.FreeCompanyTag}>");
        if (entry.FreeCompanyGrandCompany is >= 1 and <= 3 &&
            GetGrandCompanyName(entry.FreeCompanyGrandCompany) is { } affiliation)
            ImGui.TextUnformatted($"Staatliche Gesellschaft der FG: {affiliation}");
    }

}
