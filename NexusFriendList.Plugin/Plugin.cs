using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System.Numerics;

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

    private bool enabled = true;
    private bool showDiagnostics;
    private bool showConfig;
    private int friendListSetupCount;
    private readonly FriendListSnapshotService snapshot;
    private readonly FriendListSettings settings;

    public Plugin()
    {
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "FriendList", OnFriendListPostSetup);
        AddonLifecycle.RegisterListener(AddonEvent.PostDraw, "FriendList", OnFriendListPostDraw);
        AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, "FriendList", OnFriendListPreFinalize);
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfig;
        settings = PluginInterface.GetPluginConfig() as FriendListSettings ?? new FriendListSettings();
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
            Log.Debug("FriendList PostDraw observed. SetupCount={SetupCount}; Entries={EntryCount}; Ordered={OrderedCount}", friendListSetupCount, snapshot.Entries.Count, ordered.Length);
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

        var position = new Vector2(addon->X + 16, addon->Y + 16);
        if (addon->RootNode != null)
            position = new Vector2(addon->RootNode->ScreenX + 16, addon->RootNode->ScreenY + 16);

        var ordered = FriendListOrganizer.Order(snapshot.Entries, settings).ToArray();
        ImGui.SetNextWindowPos(position, ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(0, 0), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6));
        ImGui.Begin("##NexusFriendListOverlay", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoBringToFrontOnFocus);
        ImGui.TextColored(new Vector4(0.98f, 0.82f, 0.35f, 1f), "NexusFriendList");
        ImGui.SameLine();
        ImGui.TextDisabled($"{ordered.Length} friends");
        ImGui.SameLine();
        ImGui.TextDisabled($"{settings.Favorites.Count} favorites");
        ImGui.End();
        ImGui.PopStyleVar();

        DrawFavoriteMarkers(friendList.Address);
    }

    private void DrawFavoriteMarkers(nint address)
    {
        var social = (AddonSocial*)address;
        if (!social->IsFullyLoaded())
            return;

        var listNode = (AtkComponentNode*)social->GetNodeById(14);
        if (listNode == null || listNode->Component == null)
            return;

        var list = (AtkComponentList*)listNode->Component;
        var proxy = InfoProxyFriendList.Instance();
        if (proxy == null)
            return;

        foreach (var nodeId in Enumerable.Range(41001, 17).Prepend(4))
        {
            var rendererNode = (AtkComponentNode*)list->UldManager.SearchNodeById((uint)nodeId);
            if (rendererNode == null || rendererNode->Component == null)
                continue;

            var renderer = (AtkComponentListItemRenderer*)rendererNode->Component;
            var entry = proxy->GetEntry((uint)renderer->ListItemIndex);
            if (entry == null)
                continue;

            var textNode = GetVisibleNameNode(renderer);
            if (textNode == null)
                continue;

            var favorite = settings.Favorites.Contains(entry->ContentId);
            ImGui.SetNextWindowPos(new Vector2(textNode->ScreenX - 26, textNode->ScreenY - 2), ImGuiCond.Always);
            ImGui.SetNextWindowSize(new Vector2(24, 24), ImGuiCond.Always);
            var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav;
            ImGui.Begin($"##NexusFriendListFavoriteMarker{entry->ContentId}", flags);
            if (ImGui.SmallButton(favorite ? "★" : "☆"))
            {
                settings.ToggleFavorite(entry->ContentId);
                PluginInterface.SavePluginConfig(settings);
            }

            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(favorite ? "Remove from favorites" : "Pin as favorite");
            ImGui.End();
        }
    }

    private static AtkTextNode* GetVisibleNameNode(AtkComponentListItemRenderer* renderer)
    {
        var first = renderer->GetTextNodeById(10);
        if (first != null && (first->NodeFlags & NodeFlags.Visible) != 0)
            return first;

        var second = renderer->GetTextNodeById(8);
        return second != null && (second->NodeFlags & NodeFlags.Visible) != 0 ? second : null;
    }

    private void OnFriendListPreFinalize(AddonEvent type, AddonArgs args)
    {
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

        if (!showConfig)
            return;

        var version = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "unknown";
        ImGui.SetNextWindowSize(new Vector2(420, 260), ImGuiCond.FirstUseEver);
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
        ImGui.TextDisabled("Click the star beside a friend to pin or unpin it.");
        ImGui.End();
    }
}
