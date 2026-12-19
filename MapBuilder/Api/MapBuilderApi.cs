using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using Newtonsoft.Json.Linq;

namespace MapBuilder.Api;

/// <summary>Registers schema 1 prefab snapshots and campaign stations for the current process.</summary>
public static class MapBuilderApi
{
    private static readonly Lazy<StockAsset[]> Catalog = new(StockCatalog.Read);
    private static readonly object Sync = new();
    private static readonly Dictionary<string, RegisteredPrefab> Prefabs = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Dictionary<string, CampaignStationSpec>> Packs = new(StringComparer.OrdinalIgnoreCase);

    public static Version ApiVersion { get; } = new(1, 0, 0);
    public static int CatalogRevision => StockCatalog.Revision;

    /// <summary>Runs on the Unity thread after saved stations and enabled World Packs have been processed.</summary>
    public static event Action? OnCampaignStationsRestored;

    /// <summary>Runs on the Unity thread after a new station is added to the active campaign save state.</summary>
    public static event Action<CampaignStationPlacement>? OnStationPlaced;

    /// <summary>Read, validate and register a prefab file. The file is read only during registration.</summary>
    public static void RegisterPrefab(string prefabId, string prefabFile)
    {
        using var reader = File.OpenText(prefabFile);
        Register(prefabId, StationFile.ReadJson(reader));
    }

    /// <summary>Validate and register a schema 1 prefab JSON string.</summary>
    public static void RegisterPrefabJson(string prefabId, string json)
    {
        using var reader = new StringReader(json);
        Register(prefabId, StationFile.ReadJson(reader));
    }

    /// <summary>Queue a station for subsequent campaign loads. Register its prefab first.</summary>
    public static void RegisterCampaignStation(CampaignStationSpec spec)
    {
        if (spec == null) throw new ArgumentNullException(nameof(spec));
        lock (Sync)
        {
            if (!Prefabs.ContainsKey(spec.PrefabId))
                throw new KeyNotFoundException($"Register prefab '{spec.PrefabId}' before adding a campaign station.");
            if (!Packs.TryGetValue(spec.PackId, out Dictionary<string, CampaignStationSpec>? stations))
            {
                stations = new(StringComparer.OrdinalIgnoreCase);
                Packs.Add(spec.PackId, stations);
            }
            if (!stations.TryAdd(spec.StationKey, spec))
                throw new InvalidOperationException($"Station '{spec.PackId}/{spec.StationKey}' is already registered.");
        }
    }

    private static void Register(string prefabId, JObject json)
    {
        StationPack.Identifier(prefabId ?? throw new ArgumentNullException(nameof(prefabId)), nameof(prefabId));
        StationDraft draft = StationFile.Read(json, Catalog.Value);
        lock (Sync)
        {
            if (!Prefabs.TryAdd(prefabId, new RegisteredPrefab(prefabId, draft.Name, json)))
                throw new InvalidOperationException($"Prefab '{prefabId}' is already registered.");
        }
    }

    internal sealed record RegisteredPrefab(string Id, string Name, JObject Json);

    internal static RegisteredPrefab[] RegisteredPrefabs()
    {
        lock (Sync)
        {
            return Prefabs.Values.OrderBy(prefab => prefab.Id, StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }

    internal static (CampaignStationSpec Spec, RegisteredPrefab Prefab)[] RegisteredStations()
    {
        lock (Sync)
        {
            return Packs.Values.SelectMany(stations => stations.Values)
                .Select(spec => (spec, Prefabs[spec.PrefabId])).ToArray();
        }
    }

    internal static void NotifyRestored(ManualLogSource log)
    {
        if (OnCampaignStationsRestored is not { } handlers) return;
        foreach (Action handler in handlers.GetInvocationList())
        {
            try { handler(); }
            catch (Exception error) { log.LogWarning($"[api] OnCampaignStationsRestored subscriber failed: {error}"); }
        }
    }

    internal static void NotifyPlaced(CampaignStationPlacement station, ManualLogSource log)
    {
        if (OnStationPlaced is not { } handlers) return;
        foreach (Action<CampaignStationPlacement> handler in handlers.GetInvocationList())
        {
            try { handler(station); }
            catch (Exception error) { log.LogWarning($"[api] OnStationPlaced subscriber failed: {error}"); }
        }
    }
}
