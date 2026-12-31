using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using ActionCallback = System.Action;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using NexusFriendList.Configuration;
using NexusFriendList.Models;
using NexusFriendList.Services;
using NexusFriendList.UI.Settings;
using NexusFriendList.UI.Theme;
using System.Numerics;
using Bounds = FFXIVClientStructs.FFXIV.Common.Math.Bounds;

namespace NexusFriendList.UI;

internal sealed unsafe class FriendListOverlayRenderer(IGameGui gameGui, IDataManager dataManager, ITextureProvider textureProvider,
    IPluginLog log, FriendListSnapshotService snapshot, FriendListSettings settings, NativeFriendGroupController groupChanges,
    Func<bool> diagnosticsEnabled, ActionCallback saveSettings, ActionCallback openSettings)
{
    private readonly FriendListCellRenderer cells = new(dataManager, textureProvider);
    private AtkComponentNode* hiddenListNode;
    private ushort friendListAddonId;
    private string lastClipDiagnostics = string.Empty;
    private ulong groupEditorContentId;
    private string friendSearch = string.Empty;
    private IGameGui GameGui { get; } = gameGui;
    private IPluginLog Log { get; } = log;
    private FriendListSnapshotService Snapshot { get; } = snapshot;
    private FriendListSettings Settings { get; } = settings;
    private NativeFriendGroupController GroupChanges { get; } = groupChanges;
    private Func<bool> DiagnosticsEnabled { get; } = diagnosticsEnabled;
    private ActionCallback SaveSettings { get; } = saveSettings;
    private ActionCallback OpenSettings { get; } = openSettings;

    internal void Draw(FriendListTheme theme)
    {
        var friendList = GameGui.GetAddonByName("FriendList");
        if (friendList == null || friendList.Address == nint.Zero)
            return;

        var addon = (AddonFriendList*)friendList.Address;
        if (!addon->IsVisible || !Snapshot.TryRefresh())
            return;

        if (!addon->IsFullyLoaded())
            return;

        friendListAddonId = addon->Id;

        var listNode = (AtkComponentNode*)addon->GetNodeById(14);
        if (listNode == null || listNode->Component == null)
            return;

        hiddenListNode = listNode;

        const float nativeControlGap = 4f;
        var top = listNode->ScreenY - 30f;
        var social = (AddonSocial*)GameGui.GetAddonByName("Social").Address;
        if (social != null && social->IsVisible && social->IsReady && social->FriendListRadioButton != null)
        {
            var tab = social->FriendListRadioButton->OwnerNode;
            if (tab != null && tab->IsVisible())
            {
                Bounds tabBounds;
                tab->GetBounds(&tabBounds);
                var belowTabs = tabBounds.Pos2.Y + nativeControlGap;
                if (tabBounds.Height > 0 && belowTabs <= listNode->ScreenY)
                    top = belowTabs;
            }
        }

        var bottom = listNode->ScreenY + Math.Max(listNode->Height, (ushort)320);
        var friendCount = addon->CurrentFriendCountTextNode;
        if (friendCount != null && friendCount->IsVisible())
        {
            Bounds countBounds;
            friendCount->GetBounds(&countBounds);
            var aboveCount = countBounds.Pos1.Y - nativeControlGap;
            if (countBounds.Height > 0 && aboveCount > listNode->ScreenY)
                bottom = aboveCount;
        }

        var position = new Vector2(listNode->ScreenX, top);
        var size = new Vector2(Math.Max(listNode->Width, (ushort)560), bottom - top);

        hiddenListNode->NodeFlags &= ~NodeFlags.Visible;
        var hasNativeClip = TryGetNativeOverlapClip(position, size, out var nativeClipMin, out var nativeClipMax);
        if (hiddenListNode == null)
            return;
        if (hasNativeClip)
            ImGui.PushClipRect(nativeClipMin, nativeClipMax, true);

        ImGui.SetNextWindowPos(position, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus;
        using var colors = theme.Push();
        ImGui.Begin("##NexusFriendListCustomList", flags);

        const string settingsLabel = "Einstellungen";
        var style = ImGui.GetStyle();
        var settingsWidth = ImGui.CalcTextSize(settingsLabel).X + 2f * style.FramePadding.X;
        ImGui.SetNextItemWidth(Math.Max(1f, ImGui.GetContentRegionAvail().X - settingsWidth - style.ItemSpacing.X));
        var searchChanged = ImGui.InputTextWithHint("##FriendSearch", "Spielername suchen...", ref friendSearch, 128);
        ImGui.SameLine();
        if (ImGui.Button(settingsLabel, new Vector2(settingsWidth, 0f)))
            OpenSettings();

        var query = friendSearch.Trim();
        var searching = query.Length > 0;
        var entries = Snapshot.Entries.Select(Snapshot.WithCachedPlayerInfo);
        if (searching)
            entries = entries.Where(entry => entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
        var ordered = FriendListOrganizer.Order(entries, Settings).ToArray();

        ImGui.BeginChild("##NexusFriendListRows", new Vector2(-1, -1), false, ImGuiWindowFlags.NoBackground);
        if (ImGui.BeginTable("##NexusFriendListTable", 5,
                ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.PadOuterX |
                ImGuiTableFlags.Resizable | ImGuiTableFlags.Reorderable |
                ImGuiTableFlags.Hideable | ImGuiTableFlags.ScrollY |
                ImGuiTableFlags.SizingFixedFit))
        {
            if (searchChanged)
                ImGui.SetScrollY(0f);

            cells.SetupColumns(Settings);
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableHeadersRow();

            if (searching && ordered.Length == 0)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextDisabled("Keine Spieler gefunden.");
            }

            var groupCounts = ordered
                .GroupBy(Settings.ResolveGroup)
                .ToDictionary(
                    group => group.Key,
                    group => (Total: group.Count(), Online: group.Count(entry => entry.OnlineStatus.HasFlag(InfoProxyCommonList.CharacterData.OnlineStatus.Online))),
                    EqualityComparer<Guid>.Default);
            Guid? currentGroup = null;
            foreach (var entry in ordered)
            {
                var groupId = Settings.ResolveGroup(entry);
                var groupName = FriendGroupPresentation.Label(Settings.GroupDefinitions.FirstOrDefault(group => group.Id == groupId));
                if (currentGroup != groupId)
                {
                    ImGui.TableNextRow();
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.ColorConvertFloat4ToU32(theme.GroupBackground));
                    ImGui.TableNextColumn();
                    var collapsed = !searching && Settings.FoldedGroupIds.Contains(groupId);
                    var counts = groupCounts[groupId];
                    ImGui.PushStyleColor(ImGuiCol.Text, theme.Accent);
                    var caption = $"{groupName}  ({counts.Total} gesamt, {counts.Online} online)";
                    if (searching)
                        ImGui.TextUnformatted(caption);
                    else if (ImGui.Selectable($"{(collapsed ? "▸" : "▾")}  {caption}###group-{groupId:N}", false, ImGuiSelectableFlags.SpanAllColumns))
                    {
                        Settings.ToggleCollapsed(groupId);
                        SaveSettings();
                    }
                    ImGui.PopStyleColor();
                    ImGui.TableNextColumn();
                    ImGui.TableNextColumn();
                    ImGui.TableNextColumn();
                    ImGui.TableNextColumn();
                    currentGroup = groupId;
                }
                if (!searching && Settings.FoldedGroupIds.Contains(groupId))
                    continue;

                var online = entry.OnlineStatus.HasFlag(InfoProxyCommonList.CharacterData.OnlineStatus.Online);
                ImGui.TableNextRow();
                ImGui.PushID((int)(entry.ContentId & 0x7fffffff));
                ImGui.TableNextColumn();
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 8f);
                ImGui.PushStyleColor(ImGuiCol.Text, online ? theme.Text : theme.MutedText);
                cells.DrawOnlineStatus(entry, online);
                ImGui.SameLine();
                var (relationshipIcon, relationshipColor, relationshipTooltip) = entry.Relationship switch
                {
                    FriendRelationshipState.Confirmed => ("✓", theme.Success, "Freundschaft bestätigt"),
                    FriendRelationshipState.PendingApproval => ("…", theme.Warning, "Freundschaft ausstehend"),
                    _ => ("?", theme.MutedText, "Freundschaftsstatus unbekannt"),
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
                    ImGui.TextColored(theme.Danger, "⚠");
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
                cells.DrawClassCell(entry);
                ImGui.TableNextColumn();
                var location = cells.GetLocationOrWorld(entry);
                ImGui.TextDisabled(location);
                ImGui.TableNextColumn();
                cells.DrawFreeCompanyCell(entry);
                ImGui.TableNextColumn();
                cells.DrawLanguages(entry.Languages, theme);
                cells.DrawRowCellTooltip(entry, location);
                ImGui.PopStyleColor();
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        ImGui.EndChild();
        ImGui.End();
        if (hasNativeClip)
            ImGui.PopClipRect();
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
            if (DiagnosticsEnabled())
                clipDiagnostics.Append($"{unit->NameString}[D{unit->DepthLayer}]@{nativeMin.X:0},{nativeMin.Y:0} {root->Width}x{root->Height};");
            if (area > bestArea)
            {
                bestArea = area;
                bestMin = intersectionMin;
                bestMax = intersectionMax;
            }
        }

        if (DiagnosticsEnabled())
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

    private void DrawFriendActionsPopup(FriendListEntry entry, ushort ownerAddonId)
    {
        if (!ImGui.BeginPopup($"FriendActions##{entry.ContentId:X}"))
            return;

        ImGui.Text(entry.Name);
        ImGui.Separator();
        if (GroupChanges.Error is not null)
            ImGui.TextWrapped(GroupChanges.Error);

        if (groupEditorContentId == entry.ContentId)
        {
            var currentId = Settings.ResolveGroup(entry);
            ImGui.SetNextItemWidth(200f);
            if (ImGui.BeginCombo("Gruppe", FriendGroupPresentation.Label(Settings.GroupDefinitions.FirstOrDefault(group => group.Id == currentId))))
            {
                if (ImGui.Selectable("Ohne Gruppe", currentId == Guid.Empty))
                    GroupChanges.Assign(entry, null);

                foreach (var group in Settings.GroupDefinitions)
                {
                    ImGui.PushID(group.Id.ToString("N"));
                    if (ImGui.Selectable(FriendGroupPresentation.Label(group), group.Id == currentId))
                        GroupChanges.Assign(entry, group);
                    ImGui.PopID();
                }

                ImGui.EndCombo();
            }
        }

        if (ImGui.MenuItem("Native Aktionen öffnen"))
        {
            OpenNativeContextMenu(entry.ContentId, ownerAddonId);
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private void OpenNativeContextMenu(ulong contentId, ushort ownerAddonId)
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

    internal void RestoreNativeList()
    {
        if (hiddenListNode != null)
            hiddenListNode->NodeFlags |= NodeFlags.Visible;
        hiddenListNode = null;
    }


}
