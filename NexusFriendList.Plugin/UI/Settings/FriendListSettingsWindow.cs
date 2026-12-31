using Dalamud.Bindings.ImGui;
using NexusFriendList.Configuration;
using NexusFriendList.Services;
using NexusFriendList.UI;
using NexusFriendList.UI.Theme;
using System.Numerics;

namespace NexusFriendList.UI.Settings;

internal sealed class FriendListSettingsWindow(FriendListSettings settings, FriendListSnapshotService snapshot, Action saveSettings)
{
    private readonly FriendListSettings settings = settings;
    private readonly FriendListSnapshotService snapshot = snapshot;
    private readonly Action saveSettings = saveSettings;
    private bool enabled = settings.OverlayEnabled;
    private bool showDiagnostics = settings.DiagnosticsEnabled;
    private bool showConfig;
    private bool focusConfig;
    private long themeSaveAt;
    private string newGroupName = string.Empty;

    internal bool OverlayEnabled => enabled;
    internal bool DiagnosticsEnabled => showDiagnostics;
    internal bool IsOpen => showConfig;

    internal void Open()
    {
        showConfig = true;
        focusConfig = true;
    }

    internal void FlushDeferredSave()
    {
        if (themeSaveAt == 0 || Environment.TickCount64 < themeSaveAt) return;
        themeSaveAt = 0;
        saveSettings();
    }

    internal void Draw(FriendListTheme theme, FriendListTheme.Preset native)
    {
        using var colors = theme.Push();
        ImGui.SetNextWindowSize(new Vector2(500, 530), ImGuiCond.FirstUseEver);
        if (focusConfig)
        {
            ImGui.SetNextWindowFocus();
            focusConfig = false;
        }

        if (ImGui.Begin("NexusFriendList settings", ref showConfig) &&
            ImGui.BeginTabBar("##FriendListSettingsTabs"))
        {
            if (ImGui.BeginTabItem("Freundesliste"))
            {
                DrawListSettings();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Gruppen"))
            {
                DrawGroupSettings();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Design"))
            {
                if (FriendListThemeEditor.Draw(settings, native))
                    themeSaveAt = Environment.TickCount64 + 400;
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Diagnose"))
            {
                DrawDiagnosticsSettings(native);
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }
        ImGui.End();
    }

    private void DrawListSettings()
    {
        if (ImGui.Checkbox("Overlay anzeigen", ref enabled))
        {
            settings.OverlayEnabled = enabled;
            saveSettings();
        }

        var sortMode = (int)settings.SortMode;
        string[] sortModes = ["Standard", "Alphabetisch", "Heimatwelt", "Aktuelle Welt"];
        if (ImGui.Combo("Sortierung", ref sortMode, sortModes, sortModes.Length))
        {
            settings.SortMode = (FriendSortMode)sortMode;
            saveSettings();
        }
    }

    private void DrawDiagnosticsSettings(FriendListTheme.Preset native)
    {
        if (ImGui.Checkbox("Diagnoseprotokoll aktivieren", ref showDiagnostics))
        {
            settings.DiagnosticsEnabled = showDiagnostics;
            saveSettings();
        }

        var version = typeof(FriendListSettingsWindow).Assembly.GetName().Version?.ToString() ?? "unbekannt";
        ImGui.TextDisabled($"Version {version}");
        ImGui.TextUnformatted($"FF14-Theme: {native.Name}");
        ImGui.TextUnformatted($"Geladene Freunde: {snapshot.Entries.Count}");
    }

    private void DrawGroupSettings()
    {
        ImGui.TextDisabled("Mit ↑ und ↓ die Gruppen sortieren.");
        ImGui.SetNextItemWidth(220f);
        ImGui.InputTextWithHint("##NewGroupName", "Neuer Gruppenname", ref newGroupName, 64);
        ImGui.SameLine();
        if (ImGui.Button("Erstellen") && settings.CreateGroup(newGroupName))
        {
            newGroupName = string.Empty;
            saveSettings();
        }

        foreach (var group in settings.GroupDefinitions.ToArray())
        {
            ImGui.PushID(group.Id.ToString("N"));
            if (group.NativeSymbol is >= 2 and <= 7)
            {
                ImGui.TextUnformatted(FriendGroupPresentation.Icon(group.NativeSymbol.Value));
                ImGui.SameLine();
                ImGui.SetNextItemWidth(175f);
                var alias = group.Name;
                if (ImGui.InputTextWithHint("##alias", "Optionaler Gruppenname", ref alias, 64))
                {
                    group.Name = alias;
                    saveSettings();
                }
            }
            else
                ImGui.TextUnformatted(FriendGroupPresentation.Label(group));

            ImGui.SameLine(240f);
            if (ImGui.SmallButton("↑"))
            {
                settings.MoveGroup(group.Id, -1);
                saveSettings();
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("↓"))
            {
                settings.MoveGroup(group.Id, 1);
                saveSettings();
            }
            if (group.NativeSymbol is null)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton("Löschen"))
                {
                    settings.DeleteGroup(group.Id);
                    saveSettings();
                }
            }
            ImGui.PopID();
        }
    }
}
