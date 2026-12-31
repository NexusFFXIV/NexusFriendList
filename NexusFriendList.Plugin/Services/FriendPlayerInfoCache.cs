using Dalamud.Plugin.Services;
using System.Text.Json;
using LanguageMask = FFXIVClientStructs.FFXIV.Client.UI.Info.InfoProxyCommonList.CharacterData.LanguageMask;
using OnlineStatus = FFXIVClientStructs.FFXIV.Client.UI.Info.InfoProxyCommonList.CharacterData.OnlineStatus;

using NexusFriendList.Models;

namespace NexusFriendList.Services;

internal sealed class FriendPlayerInfoCache
{
    private sealed record PlayerInfo(
        byte Job = 0,
        ushort Level = 0,
        byte GrandCompany = 0,
        string? FreeCompanyTag = null,
        string? FreeCompanyName = null,
        byte FreeCompanyGrandCompany = 0,
        string? Name = null,
        ushort HomeWorld = 0,
        ushort CurrentWorld = 0,
        ushort Location = 0,
        LanguageMask Languages = LanguageMask.None);

    private sealed record CacheDocument(Dictionary<ulong, PlayerInfo>? Players);

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly IPluginLog log;
    private readonly string path;
    private readonly Dictionary<ulong, PlayerInfo> players = new();
    private long nextSaveAt;
    private bool dirty;

    public FriendPlayerInfoCache(IPluginLog log, string directory)
    {
        this.log = log;
        path = Path.Combine(directory, "player-info-cache.json");
        try
        {
            var document = File.Exists(path) ? JsonSerializer.Deserialize<CacheDocument>(File.ReadAllText(path)) : null;
            if (document?.Players is { } savedPlayers)
                players = savedPlayers;
            else
                dirty = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning(ex, "NexusFriendList could not load its player info cache.");
        }
    }

    public void Observe(FriendListEntry entry)
    {
        if (entry.ContentId == 0 || !entry.OnlineStatus.HasFlag(OnlineStatus.Online))
            return;

        var old = players.GetValueOrDefault(entry.ContentId) ?? new();
        var job = entry.Job != 0 ? entry.Job : old.Job;
        var level = entry.Job != 0 && entry.Level > 0 ? entry.Level : job == old.Job ? old.Level : (ushort)0;
        var tag = PreferText(entry.FreeCompanyTag, old.FreeCompanyTag);
        var companyName = PreferText(entry.FreeCompanyName, tag == old.FreeCompanyTag ? old.FreeCompanyName : null);
        var sameCompany = tag == old.FreeCompanyTag && companyName == old.FreeCompanyName;
        var currentWorld = entry.CurrentWorld != 0 ? entry.CurrentWorld : old.CurrentWorld;
        var updated = new PlayerInfo(
            Job: job,
            Level: level,
            GrandCompany: entry.GrandCompany is >= 1 and <= 3 ? entry.GrandCompany : old.GrandCompany,
            FreeCompanyTag: tag,
            FreeCompanyName: companyName,
            FreeCompanyGrandCompany: entry.FreeCompanyGrandCompany is >= 1 and <= 3
                ? entry.FreeCompanyGrandCompany : sameCompany ? old.FreeCompanyGrandCompany : (byte)0,
            Name: entry.HasKnownName ? entry.Name : old.Name,
            HomeWorld: entry.HomeWorld != 0 ? entry.HomeWorld : old.HomeWorld,
            CurrentWorld: currentWorld,
            Location: entry.Location != 0 ? entry.Location : currentWorld == old.CurrentWorld ? old.Location : (ushort)0,
            Languages: entry.Languages != LanguageMask.None ? entry.Languages : old.Languages);
        if (updated == old)
            return;

        players[entry.ContentId] = updated;
        dirty = true;
    }

    public FriendListEntry FillMissing(FriendListEntry entry)
    {
        if (!players.TryGetValue(entry.ContentId, out var saved))
            return entry;

        var job = entry.Job != 0 ? entry.Job : saved.Job;
        var tag = PreferText(entry.FreeCompanyTag, saved.FreeCompanyTag) ?? string.Empty;
        var sameCompany = tag.Length > 0 && tag == saved.FreeCompanyTag &&
            (string.IsNullOrWhiteSpace(entry.FreeCompanyName) || entry.FreeCompanyName == saved.FreeCompanyName);
        var currentWorld = entry.CurrentWorld != 0 ? entry.CurrentWorld : saved.CurrentWorld;
        return entry with
        {
            Name = entry.HasKnownName ? entry.Name : saved.Name ?? entry.Name,
            Job = job,
            Level = entry.Level == 0 && job == saved.Job ? saved.Level : entry.Level,
            GrandCompany = entry.GrandCompany is >= 1 and <= 3 ? entry.GrandCompany : saved.GrandCompany,
            HomeWorld = entry.HomeWorld != 0 ? entry.HomeWorld : saved.HomeWorld,
            CurrentWorld = currentWorld,
            Location = entry.Location == 0 && currentWorld == saved.CurrentWorld ? saved.Location : entry.Location,
            Languages = entry.Languages == LanguageMask.None ? saved.Languages : entry.Languages,
            FreeCompanyTag = tag,
            FreeCompanyName = PreferText(entry.FreeCompanyName, sameCompany ? saved.FreeCompanyName : null),
            FreeCompanyGrandCompany = entry.FreeCompanyGrandCompany is >= 1 and <= 3
                ? entry.FreeCompanyGrandCompany : sameCompany ? saved.FreeCompanyGrandCompany : (byte)0,
        };
    }

    private static string? PreferText(string? value, string? fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value;

    public void Save(bool force = false)
    {
        var now = Environment.TickCount64;
        if (!dirty || (!force && now < nextSaveAt))
            return;

        nextSaveAt = now + 5000;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporaryPath = path + ".tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(new CacheDocument(players), JsonOptions));
            File.Move(temporaryPath, path, overwrite: true);
            dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning(ex, "NexusFriendList could not save its player info cache.");
            nextSaveAt = now + 60000;
        }
    }
}
