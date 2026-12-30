using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Interface.Textures;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NexusFriendList;

/// <summary>
/// First vertical slice of NexusFriendList. It deliberately adds a small,
/// non-invasive overlay to the native Friend List. The overlay is registered
/// through AddonLifecycle and disappears with the native addon; no replacement
/// social window or external service is created.
/// </summary>
public sealed unsafe class Plugin : IDalamudPlugin
{
    [PluginService] private static IPluginLog Log { get; set; } = null!;
    [PluginService] private static IAddonLifecycle AddonLifecycle { get; set; } = null!;
    [PluginService] private static IDalamudPluginInterface PluginInterface { get; set; } = null!;
    [PluginService] private static IGameGui GameGui { get; set; } = null!;
    [PluginService] private static IDataManager DataManager { get; set; } = null!;
    [PluginService] private static ITextureProvider TextureProvider { get; set; } = null!;

    private bool enabled = true;
    private bool showDiagnostics;
    private bool showConfig;
    private int friendListSetupCount;
    private int lastDiagnosticsEntryCount = -1;
    private int lastDiagnosticsOrderedCount = -1;
    private string lastClipDiagnostics = string.Empty;
    private ulong groupEditorContentId;
    private string newGroupName = string.Empty;
    private readonly FriendListSnapshotService snapshot;
    private readonly FriendListSettings settings;
    private AtkComponentNode* hiddenListNode;
    private ushort friendListAddonId;

    public Plugin()
    {
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "FriendList", OnFriendListPostSetup);
        AddonLifecycle.RegisterListener(AddonEvent.PostDraw, "FriendList", OnFriendListPostDraw);
        AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, "FriendList", OnFriendListPreFinalize);
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfig;
        settings = PluginInterface.GetPluginConfig() as FriendListSettings ?? new FriendListSettings();
        settings.NormalizeGroups();
        enabled = settings.OverlayEnabled;
        showDiagnostics = settings.DiagnosticsEnabled;
        snapshot = new FriendListSnapshotService(Log);
        PluginInterface.UiBuilder.Draw += DrawUi;
        PluginInterface.UiBuilder.OpenMainUi += ToggleConfig;
        var version = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "unknown";
        Log.Information("NexusFriendList loaded. Version={Version}. Native Friend List overlay registered.", version);
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfig;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleConfig;
        PluginInterface.UiBuilder.Draw -= DrawUi;
        RestoreNativeList();
        AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, "FriendList", OnFriendListPostSetup);
        AddonLifecycle.UnregisterListener(AddonEvent.PostDraw, "FriendList", OnFriendListPostDraw);
        AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, "FriendList", OnFriendListPreFinalize);
        settings.OverlayEnabled = enabled;
        settings.DiagnosticsEnabled = showDiagnostics;
        PluginInterface.SavePluginConfig(settings);
    }

    private void OnFriendListPostSetup(AddonEvent type, AddonArgs args)
    {
        friendListSetupCount++;
        Log.Debug("FriendList setup observed. SetupCount={SetupCount}", friendListSetupCount);
    }

    private void OnFriendListPostDraw(AddonEvent type, AddonArgs args)
    {
        if (!enabled)
            return;

        if (showDiagnostics)
        {
            snapshot.TryRefresh();
            var ordered = FriendListOrganizer.Order(snapshot.Entries, settings).ToArray();
            if (snapshot.Entries.Count != lastDiagnosticsEntryCount || ordered.Length != lastDiagnosticsOrderedCount)
            {
                lastDiagnosticsEntryCount = snapshot.Entries.Count;
                lastDiagnosticsOrderedCount = ordered.Length;
                Log.Debug("FriendList PostDraw observed. SetupCount={SetupCount}; Entries={EntryCount}; Ordered={OrderedCount}", friendListSetupCount, snapshot.Entries.Count, ordered.Length);
            }
        }
    }

    private void DrawFriendListOverlay()
    {
        var friendList = GameGui.GetAddonByName("FriendList");
        if (friendList == null || friendList.Address == nint.Zero)
            return;

        var addon = (AtkUnitBase*)friendList.Address;
        if (!addon->IsVisible || !snapshot.TryRefresh())
            return;

        var social = (AddonSocial*)friendList.Address;
        if (!social->IsFullyLoaded())
            return;

        friendListAddonId = addon->Id;

        var listNode = (AtkComponentNode*)social->GetNodeById(14);
        if (listNode == null || listNode->Component == null)
            return;

        hiddenListNode = listNode;

        var position = new Vector2(listNode->ScreenX, listNode->ScreenY - 30);
        var size = new Vector2(Math.Max(listNode->Width, (ushort)560), Math.Max(listNode->Height, (ushort)320) + 30);

        hiddenListNode->NodeFlags &= ~NodeFlags.Visible;
        var ordered = FriendListOrganizer.Order(snapshot.Entries, settings).ToArray();

        var hasNativeClip = TryGetNativeOverlapClip(position, size, out var nativeClipMin, out var nativeClipMax);
        if (hiddenListNode == null)
            return;
        if (hasNativeClip)
            ImGui.PushClipRect(nativeClipMin, nativeClipMax, true);

        ImGui.SetNextWindowPos(position, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus;
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.12f, 0.13f, 0.14f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TableRowBg, new Vector4(0.14f, 0.15f, 0.16f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt, new Vector4(0.19f, 0.20f, 0.21f, 1f));
        ImGui.Begin("##NexusFriendListCustomList", flags);
        ImGui.BeginChild("##NexusFriendListRows", new Vector2(-1, -1), false, ImGuiWindowFlags.NoBackground);
        if (ImGui.BeginTable("##NexusFriendListTable", 6,
                ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV |
                ImGuiTableFlags.Resizable | ImGuiTableFlags.Reorderable |
                ImGuiTableFlags.Hideable | ImGuiTableFlags.ScrollY |
                ImGuiTableFlags.SizingFixedFit))
        {
            SetupFriendListColumns();
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.82f, 0.78f, 0.68f, 1f));
            ImGui.PushStyleColor(ImGuiCol.TableHeaderBg, new Vector4(0.24f, 0.25f, 0.26f, 1f));
            ImGui.TableHeadersRow();
            ImGui.PopStyleColor(2);

            string? currentGroup = null;
            foreach (var entry in ordered)
            {
                var group = settings.Groups.TryGetValue(entry.ContentId, out var configuredGroup) && !string.IsNullOrWhiteSpace(configuredGroup)
                    ? configuredGroup
                    : "Ungrouped";
                if (!string.Equals(currentGroup, group, StringComparison.Ordinal))
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextDisabled($"— {group} —");
                    ImGui.TableNextColumn();
                    ImGui.TableNextColumn();
                    ImGui.TableNextColumn();
                    ImGui.TableNextColumn();
                    ImGui.TableNextColumn();
                    currentGroup = group;
                }

                var favorite = settings.Favorites.Contains(entry.ContentId);
                var online = entry.OnlineStatus.HasFlag(InfoProxyCommonList.CharacterData.OnlineStatus.Online);
                ImGui.TableNextRow();
                ImGui.PushID((int)(entry.ContentId & 0x7fffffff));
                ImGui.TableNextColumn();
                ImGui.PushStyleColor(ImGuiCol.Text, online ? new Vector4(0.95f, 0.95f, 0.95f, 1f) : new Vector4(0.55f, 0.55f, 0.55f, 1f));
                if (ImGui.SmallButton(favorite ? "★" : "☆"))
                {
                    settings.ToggleFavorite(entry.ContentId);
                    PluginInterface.SavePluginConfig(settings);
                }
                ImGui.SameLine();
                var (relationshipIcon, relationshipColor, relationshipTooltip) = entry.Relationship switch
                {
                    FriendRelationshipState.Confirmed => ("✓", new Vector4(0.35f, 0.9f, 0.55f, 1f), "Freundschaft bestätigt"),
                    FriendRelationshipState.PendingApproval => ("…", new Vector4(0.95f, 0.78f, 0.25f, 1f), "Freundschaft ausstehend"),
                    _ => ("?", new Vector4(0.65f, 0.68f, 0.72f, 1f), "Freundschaftsstatus unbekannt"),
                };
                ImGui.TextColored(relationshipColor, relationshipIcon);
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.Text(relationshipTooltip);
                    ImGui.EndTooltip();
                }
                if (entry.LocalBlock != LocalBlockState.None)
                {
                    ImGui.SameLine();
                    ImGui.TextColored(new Vector4(0.95f, 0.45f, 0.25f, 1f), "⚠");
                    if (ImGui.IsItemHovered())
                    {
                        ImGui.BeginTooltip();
                        ImGui.Text(entry.LocalBlock == LocalBlockState.Account
                            ? "Lokale Kontosperre"
                            : "Lokale Charaktersperre");
                        ImGui.EndTooltip();
                    }
                }
                ImGui.SameLine();
                ImGui.Text(entry.Name);
                if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                {
                    groupEditorContentId = entry.ContentId;
                    ImGui.OpenPopup($"FriendActions##{entry.ContentId:X}");
                }
                DrawFriendActionsPopup(entry, addon->Id);
                ImGui.TableNextColumn();
                var jobCellMin = ImGui.GetCursorScreenPos();
                DrawJob(entry.Job);
                DrawCellTooltip(jobCellMin, GetJobName(entry.Job));
                ImGui.TableNextColumn();
                var locationCellMin = ImGui.GetCursorScreenPos();
                var location = GetLocationOrWorld(entry);
                ImGui.TextDisabled(location);
                DrawCellTooltip(locationCellMin, location);
                ImGui.TableNextColumn();
                var freeCompanyCellMin = ImGui.GetCursorScreenPos();
                var freeCompany = string.IsNullOrWhiteSpace(entry.FreeCompanyTag) ? "—" : $"<{entry.FreeCompanyTag}>";
                ImGui.TextDisabled(freeCompany);
                DrawCellTooltip(freeCompanyCellMin, string.IsNullOrWhiteSpace(entry.FreeCompanyTag)
                    ? "Keine Freie Gesellschaft angegeben"
                    : $"Freie Gesellschaft: {freeCompany}");
                ImGui.TableNextColumn();
                var grandCompanyCellMin = ImGui.GetCursorScreenPos();
                DrawGrandCompany(entry.GrandCompany);
                DrawCellTooltip(grandCompanyCellMin, GetGrandCompanyName(entry.GrandCompany));
                ImGui.TableNextColumn();
                var languageCellMin = ImGui.GetCursorScreenPos();
                DrawLanguages(entry.Languages);
                DrawCellTooltip(languageCellMin, GetLanguageDescription(entry.Languages));
                ImGui.PopStyleColor();
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        ImGui.EndChild();
        ImGui.End();
        if (hasNativeClip)
            ImGui.PopClipRect();
        ImGui.PopStyleColor(3);
    }

    private unsafe bool TryGetNativeOverlapClip(Vector2 overlayPosition, Vector2 overlaySize, out Vector2 clipMin, out Vector2 clipMax)
    {
        clipMin = overlayPosition;
        clipMax = overlayPosition + overlaySize;

        var stage = AtkStage.Instance();
        if (stage == null || stage->RaptureAtkUnitManager == null)
            return false;

        var overlayMax = overlayPosition + overlaySize;
        var bestArea = 0f;
        Vector2 bestMin = default;
        Vector2 bestMax = default;

        // Use the canonical loaded-unit list and the addon's own DepthLayer.
        // This also covers the auxiliary lists used by context menus and
        // transient windows; enumerating only the 13 depth lists misses them.
        var unitManager = &stage->RaptureAtkUnitManager->AtkUnitManager;
        var units = unitManager->AllLoadedUnitsList.Entries;
        uint friendLayer = uint.MaxValue;
        var friendOrder = -1;
        for (var listIndex = 0; listIndex < 18; listIndex++)
        {
            var list = (&unitManager->DepthLayerOneList)[listIndex];
            var listEntries = list.Entries;
            var listCount = Math.Min((int)list.Count, listEntries.Length);
            for (var index = 0; index < listCount; index++)
            {
                var unit = listEntries[index].Value;
                if (unit != null && unit->Id == friendListAddonId)
                    friendOrder = listIndex * 1000 + index;
            }
        }

        for (var index = 0; index < units.Length; index++)
        {
            var unit = units[index].Value;
            if (unit != null && unit->Id == friendListAddonId)
            {
                friendLayer = unit->DepthLayer;
                break;
            }
        }

        if (friendLayer == uint.MaxValue)
            return false;

        var clipDiagnostics = new System.Text.StringBuilder();
        for (var index = 0; index < units.Length; index++)
        {
            var unit = units[index].Value;
            if (unit == null || !unit->IsVisible || unit->Id == friendListAddonId)
                continue;

            var candidateOrder = -1;
            for (var listIndex = 0; listIndex < 18 && candidateOrder < 0; listIndex++)
            {
                var list = (&unitManager->DepthLayerOneList)[listIndex];
                var listEntries = list.Entries;
                var listCount = Math.Min((int)list.Count, listEntries.Length);
                for (var entryIndex = 0; entryIndex < listCount; entryIndex++)
                {
                    if (listEntries[entryIndex].Value == unit)
                    {
                        candidateOrder = listIndex * 1000 + entryIndex;
                        break;
                    }
                }
            }

            // Native windows can share a depth layer with FriendList. The
            // inventory is one such window, so only lower layers are ignored.
            if (unit->DepthLayer < friendLayer)
                continue;

            var root = unit->RootNode;
            if (root == null || !root->IsVisible())
                continue;

            // Fullscreen HUD roots are not popups and would otherwise
            // make the whole replacement list appear covered.
            if (root->Width > 1400 || root->Height > 900)
                continue;

            var nativeMin = new Vector2(root->ScreenX, root->ScreenY);
            var nativeMax = nativeMin + new Vector2(root->Width, root->Height);

            // The native Social container is the shell that we replace. Its
            // root starts below the replacement title bar, so it is normally
            // the same width and ends at the same bottom edge as the overlay
            // while being about 30 px shorter. Do not treat it as an external
            // obstruction.
            if (Math.Abs(nativeMin.X - overlayPosition.X) <= 4f &&
                Math.Abs(nativeMax.X - overlayMax.X) <= 4f &&
                nativeMin.Y >= overlayPosition.Y - 2f &&
                nativeMin.Y - overlayPosition.Y <= 40f &&
                Math.Abs(nativeMax.Y - overlayMax.Y) <= 4f)
                continue;

            var intersectionMin = Vector2.Max(overlayPosition, nativeMin);
            var intersectionMax = Vector2.Min(overlayMax, nativeMax);
            if (intersectionMax.X <= intersectionMin.X || intersectionMax.Y <= intersectionMin.Y)
                continue;

            var area = (intersectionMax.X - intersectionMin.X) * (intersectionMax.Y - intersectionMin.Y);
            if (showDiagnostics)
                clipDiagnostics.Append($"{unit->NameString}[D{unit->DepthLayer}]@{nativeMin.X:0},{nativeMin.Y:0} {root->Width}x{root->Height};");
            if (area > bestArea)
            {
                bestArea = area;
                bestMin = intersectionMin;
                bestMax = intersectionMax;
            }
        }

        if (showDiagnostics)
        {
            var diagnosticText = $"Friend[D{friendLayer},O{friendOrder}] candidates={clipDiagnostics}";
            if (diagnosticText != lastClipDiagnostics)
            {
                lastClipDiagnostics = diagnosticText;
                Log.Debug("Native clipping scan: {Details}", diagnosticText);
            }
        }

        if (bestArea <= 0f)
            return false;

        // For edge overlap, retain the larger unobstructed rectangle.
        var leftArea = Math.Max(0f, bestMin.X - overlayPosition.X) * overlaySize.Y;
        var rightArea = Math.Max(0f, overlayMax.X - bestMax.X) * overlaySize.Y;
        var topArea = overlaySize.X * Math.Max(0f, bestMin.Y - overlayPosition.Y);
        var bottomArea = overlaySize.X * Math.Max(0f, overlayMax.Y - bestMax.Y);
        var maxArea = Math.Max(Math.Max(leftArea, rightArea), Math.Max(topArea, bottomArea));
        if (maxArea <= 0f)
            return false;

        if (maxArea == leftArea)
            clipMax = new Vector2(bestMin.X, overlayMax.Y);
        else if (maxArea == rightArea)
            clipMin = new Vector2(bestMax.X, overlayPosition.Y);
        else if (maxArea == topArea)
            clipMax = new Vector2(overlayMax.X, bestMin.Y);
        else
            clipMin = new Vector2(overlayPosition.X, bestMax.Y);

        return clipMax.X > clipMin.X && clipMax.Y > clipMin.Y;
    }

    private void SetupFriendListColumns()
    {
        // Fixed widths are shared by the header and scrollable body. This
        // avoids the scrollbar changing the stretch calculation only in the
        // body table and shifting the column separators.
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, settings.NameColumnWidth);
        ImGui.TableSetupColumn("Klasse", ImGuiTableColumnFlags.WidthFixed, settings.JobColumnWidth);
        ImGui.TableSetupColumn("Ort", ImGuiTableColumnFlags.WidthFixed, settings.LocationColumnWidth);
        ImGui.TableSetupColumn("FG", ImGuiTableColumnFlags.WidthFixed, settings.FreeCompanyColumnWidth);
        ImGui.TableSetupColumn("GC", ImGuiTableColumnFlags.WidthFixed, settings.GrandCompanyColumnWidth);
        ImGui.TableSetupColumn("Sprache", ImGuiTableColumnFlags.WidthFixed, settings.LanguageColumnWidth);
    }

    private static void DrawJob(byte jobId)
    {
        if (jobId == 0)
        {
            ImGui.TextDisabled("—");
            return;
        }

        var job = DataManager.GetExcelSheet<ClassJob>()?.GetRowOrDefault(jobId);
        if (job is null)
        {
            ImGui.TextDisabled("—");
            return;
        }

        // FFXIV keeps the framed class/job icon set at 62100 + ClassJob row id.
        // Using the game icon set keeps the result consistent with the native list.
        var icon = TextureProvider.GetFromGameIcon(new GameIconLookup(62100u + job.Value.RowId)).GetWrapOrDefault();
        if (icon is not null && icon.Handle != 0)
        {
            ImGui.Image(icon.Handle, new Vector2(18, 18));
            ImGui.SameLine(0, 3);
        }

        ImGui.TextDisabled(job.Value.Abbreviation.ExtractText());
    }

    private static string GetJobName(byte jobId)
    {
        if (jobId == 0)
            return "Keine Klasse";
        return DataManager.GetExcelSheet<ClassJob>()?.GetRowOrDefault(jobId)?.Name.ExtractText() ?? "Unbekannte Klasse";
    }

    private void DrawGrandCompany(byte grandCompany)
    {
        if (grandCompany == 0)
        {
            ImGui.TextDisabled("—");
            return;
        }

        var icon = TextureProvider.GetFromGameIcon(new GameIconLookup(61400u + grandCompany)).GetWrapOrDefault();
        if (icon is not null && icon.Handle != 0)
            ImGui.Image(icon.Handle, new Vector2(18, 18));
        else
            ImGui.TextColored(new Vector4(0.82f, 0.78f, 0.68f, 1f), GetGrandCompanyShortName(grandCompany));
    }

    private static string GetGrandCompanyShortName(byte grandCompany) => grandCompany switch
    {
        1 => "ZA",
        2 => "IF",
        3 => "MS",
        _ => "?",
    };

    private static string GetGrandCompanyName(byte grandCompany) => grandCompany switch
    {
        1 => "Bruderschaft der Morgenviper",
        2 => "Legion der Unsterblichen",
        3 => "Mahlstrom",
        _ => "Staatliche Gesellschaft unbekannt",
    };

    private static string GetLocationOrWorld(FriendListEntry entry)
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

    private static void DrawLanguages(InfoProxyCommonList.CharacterData.LanguageMask languages)
    {
        if (languages == InfoProxyCommonList.CharacterData.LanguageMask.None)
        {
            ImGui.TextDisabled("—");
            return;
        }

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(1, 0));
        DrawLanguage("J", ((uint)languages & 0x1u) != 0);
        ImGui.SameLine();
        DrawLanguage("E", ((uint)languages & 0x2u) != 0);
        ImGui.SameLine();
        DrawLanguage("D", ((uint)languages & 0x4u) != 0);
        ImGui.SameLine();
        DrawLanguage("F", ((uint)languages & 0x8u) != 0);
        ImGui.PopStyleVar();
    }

    private static string GetLanguageDescription(InfoProxyCommonList.CharacterData.LanguageMask languages)
    {
        var names = new List<string>();
        if (((uint)languages & 0x1u) != 0) names.Add("日本語");
        if (((uint)languages & 0x2u) != 0) names.Add("English");
        if (((uint)languages & 0x4u) != 0) names.Add("Deutsch");
        if (((uint)languages & 0x8u) != 0) names.Add("Français");
        return names.Count == 0 ? "Keine Sprache angegeben" : string.Join(", ", names);
    }

    private static void DrawLanguage(string label, bool active)
    {
        ImGui.TextColored(active ? new Vector4(0.92f, 0.88f, 0.72f, 1f) : new Vector4(0.34f, 0.35f, 0.37f, 1f), label);
    }

    private static void DrawCellTooltip(Vector2 cellMin, string text)
    {
        var cellMax = cellMin + new Vector2(ImGui.GetColumnWidth(), ImGui.GetFrameHeight());
        if (!ImGui.IsMouseHoveringRect(cellMin, cellMax))
            return;

        ImGui.BeginTooltip();
        ImGui.Text(text);
        ImGui.EndTooltip();
    }

    private void DrawFriendActionsPopup(FriendListEntry entry, ushort ownerAddonId)
    {
        if (!ImGui.BeginPopup($"FriendActions##{entry.ContentId:X}"))
            return;

        ImGui.Text(entry.Name);
        ImGui.Separator();

        var favorite = settings.Favorites.Contains(entry.ContentId);
        if (ImGui.MenuItem(favorite ? "Favorit entfernen" : "Als Favorit markieren"))
        {
            settings.ToggleFavorite(entry.ContentId);
            PluginInterface.SavePluginConfig(settings);
        }

        if (groupEditorContentId == entry.ContentId)
        {
            var currentGroup = settings.Groups.TryGetValue(entry.ContentId, out var assignedGroup)
                ? assignedGroup
                : string.Empty;
            ImGui.SetNextItemWidth(180f);
            if (ImGui.BeginCombo("Gruppe", currentGroup.Length == 0 ? "Ungrouped" : currentGroup))
            {
                foreach (var group in settings.GroupNames.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
                {
                    var selected = string.Equals(currentGroup, group, StringComparison.OrdinalIgnoreCase);
                    if (ImGui.Selectable(group, selected))
                    {
                        settings.SetGroup(entry.ContentId, group);
                        PluginInterface.SavePluginConfig(settings);
                    }
                    if (selected)
                        ImGui.SetItemDefaultFocus();
                }
                ImGui.EndCombo();
            }
            if (ImGui.Button("Zuordnung entfernen"))
            {
                settings.SetGroup(entry.ContentId, null);
                PluginInterface.SavePluginConfig(settings);
                ImGui.CloseCurrentPopup();
            }
        }

        if (ImGui.MenuItem("Native Aktionen öffnen"))
        {
            OpenNativeContextMenu(entry.ContentId, ownerAddonId);
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private static void OpenNativeContextMenu(ulong contentId, ushort ownerAddonId)
    {
        var proxy = InfoProxyFriendList.Instance();
        var context = AgentContext.Instance();
        if (proxy == null || context == null)
            return;

        for (uint index = 0; index < proxy->CharDataSpan.Length; index++)
        {
            var character = proxy->GetEntry(index);
            if (character == null || character->ContentId != contentId)
                continue;

            // These are the same target fields populated by the native list
            // before it calls AgentContext.OpenContextMenu.
            context->ContextMenuTarget = *character;
            context->CurrentContextMenuTarget = character;
            fixed (byte* name = character->Name)
                context->TargetName.SetString(name);
            context->TargetContentId = character->ContentId;
            context->TargetHomeWorldId = (short)character->HomeWorld;
            context->OwnerAddon = ownerAddonId;
            context->SetPosition((int)ImGui.GetMousePos().X, (int)ImGui.GetMousePos().Y);
            context->OpenContextMenuForAddon(ownerAddonId, true);
            return;
        }
    }

    private void RestoreNativeList()
    {
        if (hiddenListNode != null)
            hiddenListNode->NodeFlags |= NodeFlags.Visible;
        hiddenListNode = null;
    }

    private void OnFriendListPreFinalize(AddonEvent type, AddonArgs args)
    {
        RestoreNativeList();
        if (showDiagnostics)
            Log.Debug("FriendList finalized.");
    }

    private void ToggleConfig()
    {
        showConfig = true;
    }

    private void DrawUi()
    {
        if (enabled)
            DrawFriendListOverlay();
        else
            RestoreNativeList();

        if (!showConfig)
            return;

        var version = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "unknown";
        ImGui.SetNextWindowSize(new Vector2(420, 380), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin("NexusFriendList settings", ref showConfig))
        {
            ImGui.End();
            return;
        }

        ImGui.Text("NexusFriendList");
        ImGui.TextDisabled($"Version {version}");
        ImGui.Separator();

        if (ImGui.Checkbox("Enable friend-list overlay", ref enabled))
            Log.Information("NexusFriendList overlay {State}.", enabled ? "enabled" : "disabled");
        if (ImGui.Checkbox("Enable diagnostics logging", ref showDiagnostics))
            Log.Information("NexusFriendList diagnostics {State}.", showDiagnostics ? "enabled" : "disabled");

        var sortMode = (int)settings.SortMode;
        var sortModes = new[] { "Favorites, online, then group", "Alphabetical", "Home world", "Current world" };
        if (ImGui.Combo("Sort mode", ref sortMode, sortModes, sortModes.Length))
        {
            settings.SortMode = (FriendSortMode)sortMode;
            PluginInterface.SavePluginConfig(settings);
        }

        ImGui.Separator();
        ImGui.Text($"Loaded friends: {snapshot.Entries.Count}");
        ImGui.Text($"Favorites: {settings.Favorites.Count}");
        ImGui.Text($"Groups: {settings.GroupNames.Count}");
        ImGui.TextDisabled("Click the star to favorite a friend; right-click a name for groups and native actions.");

        ImGui.Separator();
        ImGui.Text("Reusable groups");
        ImGui.SetNextItemWidth(220f);
        ImGui.InputText("##NewGroupName", ref newGroupName, 64);
        ImGui.SameLine();
        if (ImGui.Button("Create") && settings.CreateGroup(newGroupName))
        {
            newGroupName = string.Empty;
            PluginInterface.SavePluginConfig(settings);
        }

        foreach (var group in settings.GroupNames.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray())
        {
            ImGui.Text(group);
            ImGui.SameLine(260f);
            if (ImGui.SmallButton($"Delete##{group}"))
            {
                settings.DeleteGroup(group);
                PluginInterface.SavePluginConfig(settings);
            }
        }
        ImGui.End();
    }

}
