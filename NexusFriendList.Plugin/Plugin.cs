using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using NexusFriendList.Configuration;
using NexusFriendList.Services;
using NexusFriendList.UI;
using NexusFriendList.UI.Settings;
using NexusFriendList.UI.Theme;

namespace NexusFriendList;

/// <summary>Registers Dalamud services and connects the plugin's lifecycle to its components.</summary>
public sealed class Plugin : IDalamudPlugin
{
    [PluginService] private static IPluginLog Log { get; set; } = null!;
    [PluginService] private static IAddonLifecycle AddonLifecycle { get; set; } = null!;
    [PluginService] private static IDalamudPluginInterface PluginInterface { get; set; } = null!;
    [PluginService] private static IGameGui GameGui { get; set; } = null!;
    [PluginService] private static IGameConfig GameConfig { get; set; } = null!;
    [PluginService] private static IDataManager DataManager { get; set; } = null!;
    [PluginService] private static ITextureProvider TextureProvider { get; set; } = null!;
    [PluginService] private static ISigScanner SigScanner { get; set; } = null!;
    [PluginService] private static IGameInteropProvider Interop { get; set; } = null!;
    [PluginService] private static IObjectTable ObjectTable { get; set; } = null!;

    private readonly FriendListSettings settings;
    private readonly FriendListSnapshotService snapshot;
    private readonly FriendListSettingsWindow settingsWindow;
    private readonly NativeFriendGroupController groupChanges;
    private readonly FriendListOverlayRenderer overlay;
    private FriendListTheme? activeTheme;
    private string? lastNativeThemeId;
    private int setupCount;
    private int lastEntryCount = -1;
    private int lastOrderedCount = -1;

    public Plugin()
    {
        settings = PluginInterface.GetPluginConfig() as FriendListSettings ?? new FriendListSettings();
        settings.NormalizeGroups();
        settings.NormalizeThemes();
        snapshot = new FriendListSnapshotService(Log, Interop, ObjectTable, PluginInterface.GetPluginConfigDirectory());
        settingsWindow = new FriendListSettingsWindow(settings, snapshot, SaveSettings);
        groupChanges = new NativeFriendGroupController(SigScanner, snapshot, settings, PluginInterface, Log);
        overlay = new FriendListOverlayRenderer(GameGui, DataManager, TextureProvider, Log, snapshot, settings,
            groupChanges, () => settingsWindow.DiagnosticsEnabled, SaveSettings, settingsWindow.Open);

        RegisterListeners();
        PluginInterface.UiBuilder.Draw += DrawUi;
        PluginInterface.UiBuilder.OpenConfigUi += settingsWindow.Open;
        PluginInterface.UiBuilder.OpenMainUi += settingsWindow.Open;
        Log.Information("NexusFriendList loaded. Version={Version}. Native Friend List overlay registered.",
            typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "unknown");
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= DrawUi;
        PluginInterface.UiBuilder.OpenConfigUi -= settingsWindow.Open;
        PluginInterface.UiBuilder.OpenMainUi -= settingsWindow.Open;
        UnregisterListeners();
        overlay.RestoreNativeList();
        snapshot.Dispose();
        SaveSettings();
    }

    private void RegisterListeners()
    {
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "FriendList", OnFriendListPostSetup);
        AddonLifecycle.RegisterListener(AddonEvent.PostDraw, "FriendList", OnFriendListPostDraw);
        AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, "FriendList", OnFriendListPreFinalize);
        AddonLifecycle.RegisterListener(AddonEvent.PostDraw, "FreeCompanyProfile", OnFreeCompanyProfilePostDraw);
    }

    private void UnregisterListeners()
    {
        AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, "FriendList", OnFriendListPostSetup);
        AddonLifecycle.UnregisterListener(AddonEvent.PostDraw, "FriendList", OnFriendListPostDraw);
        AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, "FriendList", OnFriendListPreFinalize);
        AddonLifecycle.UnregisterListener(AddonEvent.PostDraw, "FreeCompanyProfile", OnFreeCompanyProfilePostDraw);
    }

    private void OnFriendListPostSetup(AddonEvent type, AddonArgs args)
    {
        setupCount++;
        Log.Debug("FriendList setup observed. SetupCount={SetupCount}", setupCount);
    }

    private void OnFreeCompanyProfilePostDraw(AddonEvent type, AddonArgs args) => snapshot.ReadFreeCompanyProfile();

    private void OnFriendListPostDraw(AddonEvent type, AddonArgs args)
    {
        if (!settingsWindow.OverlayEnabled || !settingsWindow.DiagnosticsEnabled)
            return;

        snapshot.TryRefresh();
        var orderedCount = FriendListOrganizer.Order(snapshot.Entries, settings).Count();
        if (snapshot.Entries.Count == lastEntryCount && orderedCount == lastOrderedCount)
            return;

        lastEntryCount = snapshot.Entries.Count;
        lastOrderedCount = orderedCount;
        Log.Debug("FriendList PostDraw observed. SetupCount={SetupCount}; Entries={EntryCount}; Ordered={OrderedCount}",
            setupCount, lastEntryCount, lastOrderedCount);
    }

    private void OnFriendListPreFinalize(AddonEvent type, AddonArgs args)
    {
        overlay.RestoreNativeList();
        if (settingsWindow.DiagnosticsEnabled)
            Log.Debug("FriendList finalized.");
    }

    private void DrawUi()
    {
        settingsWindow.FlushDeferredSave();
        groupChanges.AdvanceNativeGroupChange();
        if (!settingsWindow.OverlayEnabled)
            overlay.RestoreNativeList();
        if (!settingsWindow.OverlayEnabled && !settingsWindow.IsOpen)
            return;

        var nativeTheme = FriendListTheme.ReadNativePreset(GameConfig);
        if (settingsWindow.DiagnosticsEnabled && lastNativeThemeId != nativeTheme.Id)
        {
            lastNativeThemeId = nativeTheme.Id;
            Log.Debug("NexusFriendList native UI theme: {Theme}.", nativeTheme.Name);
        }

        var colors = settings.SelectedCustomTheme?.Colors ?? settings.SelectedPreset?.Colors ?? nativeTheme.Colors;
        if (activeTheme is null || activeTheme.Colors != colors)
            activeTheme = new FriendListTheme(colors);

        if (settingsWindow.OverlayEnabled)
            overlay.Draw(activeTheme);
        if (settingsWindow.IsOpen)
            settingsWindow.Draw(activeTheme, nativeTheme);
    }

    private void SaveSettings() => PluginInterface.SavePluginConfig(settings);
}
