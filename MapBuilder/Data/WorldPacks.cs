using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder.Api;
using Newtonsoft.Json;
using UnityEngine;

namespace MapBuilder;

internal readonly record struct PackIdentity(string PackId, string StationKey)
{
    internal static IEqualityComparer<PackIdentity> IgnoreCaseComparer { get; } = new OrdinalIgnoreCaseEqualityComparer();

    public override string ToString() => $"{PackId}/{StationKey}";

    private sealed class OrdinalIgnoreCaseEqualityComparer : IEqualityComparer<PackIdentity>
    {
        public bool Equals(PackIdentity x, PackIdentity y) =>
            string.Equals(x.PackId, y.PackId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.StationKey, y.StationKey, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(PackIdentity obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.PackId),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.StationKey));
    }
}

internal sealed record WorldPackStation(PackIdentity Identity, string Name, Guid? Airlock, Vector3? Position,
    float Yaw, float Radius, int Seed, Func<StationDraft> ReadPrefab);

/// <summary>Discovers installed World Packs and owns the editor's global placements.</summary>
internal sealed class WorldPacks(string pluginsDirectory, string configDirectory, Version mapBuilderVersion,
    Func<bool> enabled, Func<string> disabled, ManualLogSource log)
{
    private readonly string globalDirectory = Path.Combine(configDirectory, "GlobalStations");

    internal static string[] ModDirectories(string pluginsDirectory) => Directory.Exists(pluginsDirectory)
        ? Directory.GetDirectories(pluginsDirectory, "MapBuilder", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        }).OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ThenBy(path => path, StringComparer.Ordinal).ToArray()
        : [];

    internal static string[] Files(string directory, string extension) => Directory.Exists(directory)
        ? Directory.EnumerateFiles(directory)
            .Where(path => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ThenBy(path => path, StringComparer.Ordinal).ToArray()
        : [];

    /// <summary>
    /// Find prefab files in both legacy flat layout (<c>Prefabs/*.station.json</c>) and per-station folders
    /// (<c>Prefabs/&lt;Station&gt;/*.station.json</c>). See docs/station-prefabs.md.
    /// </summary>
    internal static string[] PrefabFiles(string directory)
    {
        if (!Directory.Exists(directory)) return [];
        var paths = new List<string>();
        foreach (string file in Directory.EnumerateFiles(directory))
        {
            if (file.EndsWith(StationFile.Extension, StringComparison.OrdinalIgnoreCase)) paths.Add(file);
        }
        foreach (string sub in Directory.EnumerateDirectories(directory))
        {
            try
            {
                foreach (string file in Directory.EnumerateFiles(sub))
                {
                    if (file.EndsWith(StationFile.Extension, StringComparison.OrdinalIgnoreCase)) paths.Add(file);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return paths
            .OrderBy(StationLibrary.FileLabel, StringComparer.OrdinalIgnoreCase)
            .ThenBy(StationLibrary.FileLabel, StringComparer.Ordinal)
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    internal IEnumerable<WorldPackStation> Stations(IReadOnlyList<StockAsset> catalog)
    {
        if (!enabled()) yield break;
        var disabledIds = new HashSet<string>(disabled().Split(',').Select(id => id.Trim()), StringComparer.OrdinalIgnoreCase);
        var packIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> directories = [globalDirectory, .. ModDirectories(pluginsDirectory).Select(path => Path.Combine(path, "Packs"))];
        foreach (string directory in directories)
        {
            string[] manifests;
            try { manifests = Files(directory, StationPack.Extension); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                log.LogWarning($"[world packs] Could not list '{directory}': {error.Message}");
                continue;
            }
            foreach (string path in manifests)
            {
                StationPack pack;
                try { pack = StationPack.Read(path); }
                catch (Exception error)
                {
                    log.LogWarning($"[world packs] Could not read '{path}': {error.Message}");
                    continue;
                }
                if (disabledIds.Contains(pack.Id)) continue;
                if (pack.MinimumVersion > mapBuilderVersion)
                {
                    log.LogInfo($"[world packs] Skipped '{pack.Id}' from '{path}'. It requires Map Builder {pack.MinimumVersion}.");
                    continue;
                }
                if (!packIds.Add(pack.Id))
                {
                    log.LogWarning($"[world packs] Duplicate packId '{pack.Id}' in '{path}'. The first eligible manifest owns this ID.");
                    continue;
                }
                foreach (PackStation station in pack.Stations)
                    yield return new WorldPackStation(new PackIdentity(pack.Id, station.Key), station.Name, station.Airlock,
                        station.Position, station.Yaw, station.AutoRadius, station.Seed,
                        () => StationFile.Read(PrefabPath(directory, station.PrefabFile), catalog));
            }
        }

        foreach (var (spec, prefab) in MapBuilderApi.RegisteredStations())
        {
            if (disabledIds.Contains(spec.PackId)) continue;
            if (packIds.Contains(spec.PackId))
            {
                log.LogWarning($"[world packs] Skipped API station '{spec.PackId}/{spec.StationKey}'. A manifest owns this packId.");
                continue;
            }
            Vector3? position = spec.WorldX is { } x ? new Vector3(x, 0f, spec.WorldZ.GetValueOrDefault()) : (Vector3?)null;
            yield return new WorldPackStation(new PackIdentity(spec.PackId, spec.StationKey), spec.Name, spec.Airlock,
                position, spec.Yaw, spec.Radius, spec.Seed, prefab.Snapshot.Clone);
        }
    }

    internal static string PrefabPath(string manifestDirectory, string relativePath)
    {
        string scope = Path.GetFullPath(Path.Combine(manifestDirectory, "..")) + Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(manifestDirectory, relativePath.Replace('\\', '/')));
        StringComparison comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!path.StartsWith(scope, comparison))
            throw new InvalidDataException($"World Pack prefab '{relativePath}' must stay inside its MapBuilder directory.");
        return path;
    }

    internal void PlaceGlobally(StationDraft draft, Guid airlock, string name, Vector3 position, float yaw,
        Action<PackIdentity> place)
    {
        string id = $"global.{Guid.NewGuid():N}";
        string prefab = id + StationFile.Extension;
        string prefabPath = Path.Combine(globalDirectory, prefab);
        string manifestPath = Path.Combine(globalDirectory, id + StationPack.Extension);
        StationFile.WriteJson(prefabPath, StationFile.Record(draft, draft.Name), replace: false);
        bool manifestWritten = false;
        try
        {
            StationFile.WriteJson(manifestPath, StationPack.GlobalManifest(id, prefab, name, airlock, position, yaw),
                replace: false, formatting: Formatting.Indented);
            manifestWritten = true;
            place(new PackIdentity(id, "station"));
        }
        catch
        {
            if (manifestWritten) DeleteAfterFailedPlacement(manifestPath);
            DeleteAfterFailedPlacement(prefabPath);
            throw;
        }
    }

    private void DeleteAfterFailedPlacement(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) { log.LogWarning($"[world packs] Could not clean up '{path}': {error.Message}"); }
    }
}
