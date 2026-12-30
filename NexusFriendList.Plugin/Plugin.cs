using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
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
        var version = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "unknown";
        Log.Information("NexusFriendList loaded. Version={Version}. Native Friend List overlay registered.", version);
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfig;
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

        var friendList = GameGui.GetAddonByName("FriendList");
        if (friendList == null || friendList.Address == nint.Zero)
            return;

        var addon = (AtkUnitBase*)friendList.Address;
        if (!addon->IsVisible)
            return;

        var position = new Vector2(addon->X + 16, addon->Y + 16);
        if (addon->RootNode != null)
            position = new Vector2(addon->RootNode->ScreenX + 16, addon->RootNode->ScreenY + 16);

        if (!snapshot.TryRefresh())
            return;

        var ordered = FriendListOrganizer.Order(snapshot.Entries, settings).ToArray();
        ImGui.SetNextWindowPos(position, ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(0, 0), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6));
        ImGui.Begin("##NexusFriendListOverlay", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoBackground);
        ImGui.TextColored(new Vector4(0.98f, 0.82f, 0.35f, 1f), "NexusFriendList");
        ImGui.SameLine();
        ImGui.TextDisabled($"{ordered.Length} friends");
        ImGui.SameLine();
        ImGui.TextDisabled($"{settings.Favorites.Count} favorites");
        ImGui.End();
        ImGui.PopStyleVar();

        if (showDiagnostics)
        {
            Log.Debug("FriendList PostDraw observed. SetupCount={SetupCount}; Entries={EntryCount}; Ordered={OrderedCount}", friendListSetupCount, snapshot.Entries.Count, ordered.Length);
        }
    }

    private void OnFriendListPreFinalize(AddonEvent type, AddonArgs args)
    {
        if (showDiagnostics)
            Log.Debug("FriendList finalized.");
    }

    private void ToggleConfig()
    {
        enabled = !enabled;
        showDiagnostics = !enabled;
        Log.Information("NexusFriendList overlay {State}.", enabled ? "enabled" : "disabled; diagnostics logging enabled");
    }
}
