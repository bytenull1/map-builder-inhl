using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using Newtonsoft.Json;

namespace MapBuilder;

internal sealed class AssetLibraryHistory
{
    private const int RecentLimit = 24;
    private readonly ConfigEntry<string> setting;
    private readonly ManualLogSource log;
    private readonly HashSet<string> favorites = new(StringComparer.Ordinal);
    private readonly List<string> recent = [];
    private bool warned;

    private sealed record Saved(string[]? Favorites, string[]? Recent);

    internal AssetLibraryHistory(ConfigEntry<string> setting, ManualLogSource log)
    {
        this.setting = setting;
        this.log = log;
        try
        {
            Saved? saved = JsonConvert.DeserializeObject<Saved>(setting.Value);
            favorites.UnionWith(AssetIds(saved?.Favorites));
            recent.AddRange(AssetIds(saved?.Recent).Take(RecentLimit));
        }
        catch (JsonException error)
        {
            log.LogWarning($"Could not read asset library history: {error.Message}");
        }
    }

    internal IReadOnlyList<string> Recent => recent;
    internal bool IsFavorite(string id) => favorites.Contains(id);

    internal void ToggleFavorite(string id)
    {
        if (!favorites.Remove(id)) favorites.Add(id);
        Save();
    }

    internal bool RecordRecent(string id)
    {
        if (recent.Count > 0 && recent[0] == id) return false;
        recent.Remove(id);
        recent.Insert(0, id);
        if (recent.Count > RecentLimit) recent.RemoveAt(RecentLimit);
        Save();
        return true;
    }

    private static IEnumerable<string> AssetIds(string[]? ids) =>
        (ids ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal);

    private void Save()
    {
        try
        {
            setting.Value = JsonConvert.SerializeObject(new Saved([.. favorites], [.. recent]));
            warned = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (!warned) log.LogWarning($"Could not save asset library history: {error.Message}");
            warned = true;
        }
    }
}
