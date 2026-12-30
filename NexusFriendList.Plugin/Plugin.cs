using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System.Numerics;

namespace NexusFriendList;

/// <summary>
/// First vertical slice of NexusFriendList. It deliberately adds a small,
/// non-invasive overlay to the native Friend List. The overlay is registered
/// through AddonLifecycle and disappears with the native addon; no replacement
/// social window or external service is created.
/// </summary>
public sealed class Plugin : IDalamudPlugin
{
    [PluginService] private static IPluginLog Log { get; set; } = null!;
    [PluginService] private static IAddonLifecycle AddonLifecycle { get; set; } = null!;
    [PluginService] private static IDalamudPluginInterface PluginInterface { get; set; } = null!;

    private bool enabled = true;
    private bool showDiagnostics;
    private int friendListSetupCount;
    private readonly FriendListSnapshotService snapshot;

    public Plugin()
    {
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "FriendList", OnFriendListPostSetup);
        AddonLifecycle.RegisterListener(AddonEvent.PostDraw, "FriendList", OnFriendListPostDraw);
        AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, "FriendList", OnFriendListPreFinalize);
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfig;
        snapshot = new FriendListSnapshotService(Log);
        Log.Information("NexusFriendList loaded. Native Friend List overlay registered.");
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfig;
        AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, "FriendList", OnFriendListPostSetup);
        AddonLifecycle.UnregisterListener(AddonEvent.PostDraw, "FriendList", OnFriendListPostDraw);
        AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, "FriendList", OnFriendListPreFinalize);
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

        ImGui.SetNextWindowPos(new Vector2(0, 0), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(0, 0), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6));
        ImGui.Begin("##NexusFriendListOverlay", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoBackground);
        ImGui.TextColored(new Vector4(0.98f, 0.82f, 0.35f, 1f), "NexusFriendList");
        ImGui.SameLine();
        ImGui.TextDisabled("local enhancement active");
        ImGui.End();
        ImGui.PopStyleVar();

        if (showDiagnostics)
        {
            if (snapshot.TryRefresh())
                Log.Debug("FriendList PostDraw observed. SetupCount={SetupCount}; Entries={EntryCount}", friendListSetupCount, snapshot.Entries.Count);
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
