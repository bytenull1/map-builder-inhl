using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder.Api;
using Space.Data;
using UnityEngine;
using static MapBuilder.StationAssembly;
using StationSources = System.Collections.Generic.Dictionary<string,
    (MapBuilder.StockAsset Asset, UnityEngine.Transform Source, MapBuilder.StockGeometry Geometry)>;

using static MapBuilder.CampaignDocking;
using static MapBuilder.CampaignFlightMap;
using static MapBuilder.CampaignStationRecords;
using static MapBuilder.StationGeometryBounds;

namespace MapBuilder;

/// <summary>Places saved prefab snapshots into the campaign's moving world frame.</summary>
internal sealed class CampaignStations(IReadOnlyList<StockAsset> catalog, ManualLogSource log, WorldPacks? worldPacks = null)
{
    internal void Place(GameManager game, StationDraft draft, Guid airlock, string name, Vector3 position, float yaw,
        bool global = false)
    {
        var (dock, _) = FindAirlock(draft, airlock);
        if (!float.IsFinite(position.x) || !float.IsFinite(position.z) || position.y != 0f ||
            !float.IsFinite(yaw))
            throw new InvalidDataException("Choose a point on the flight map and enter a finite station yaw.");
        var sources = Resolve(game.gameObject.scene, draft, catalog);
        Bounds footprint = Footprint(draft, id => sources[id].Geometry);
        if (PlacementProblem(game, name, MapPoint(position), CampaignFlightMap.Radius(dock, footprint), ReadMap(game)) is { } problem)
            throw new InvalidDataException(problem);

        if (global)
        {
            if (worldPacks == null) throw new InvalidOperationException("Global World Pack storage is unavailable.");
            worldPacks.PlaceGlobally(draft, airlock, name, position, yaw,
                identity => CommitPlacement(game, draft, sources, airlock, name, position, yaw, identity));
        }
        else CommitPlacement(game, draft, sources, airlock, name, position, yaw, null);
    }

    private void CommitPlacement(GameManager game, StationDraft draft, StationSources sources, Guid airlock, string name,
        Vector3 position, float yaw, PackIdentity? pack, CampaignSceneIds? sceneIds = null)
    {
        SaveData save = SceneLoader.Instance.SaveData;
        var (records, placement, stationId, atmosphereId, roomIds) =
            CampaignStationRecords.Prepare(save, draft, airlock, name, position, yaw, pack);
        CampaignStationAssembly.Build(log, game, draft, sources, airlock, name, position, yaw, stationId, atmosphereId, roomIds,
            alignFlightPlane: true, placement, sceneIds: sceneIds);
        records.Stations.Add(placement);
        log.LogInfo($"[campaign] Placed '{name}' ({stationId}, prefab {draft.Id}) at {position.ToString("F3", CultureInfo.InvariantCulture)}, yaw {yaw.ToString(CultureInfo.InvariantCulture)}.");
        MapBuilderApi.NotifyPlaced(new CampaignStationPlacement(name, draft.Id, stationId, airlock,
            position.x, position.y, position.z, yaw, pack?.PackId, pack?.StationKey), log);
    }

    internal void Restore(GameManager game)
    {
        SaveData save = SceneLoader.Instance.SaveData;
        if (SavedPlacements(save) is { PendingRemovalChecked: false } pendingRecords)
        {
            CampaignStationRemoval.FinishPending(save, message => log.LogInfo(message), message => log.LogWarning(message));
            pendingRecords.PendingRemovalChecked = true;
        }
        var present = new HashSet<PackIdentity>(CampaignStationRemoval.SuppressedPacks(SavedPlacements(save)),
            PackIdentity.IgnoreCaseComparer);
        var restoredItems = new List<Grabbable>();
        var restoredFurniture = new List<Furniture>();
        CampaignSceneIds? sceneIds = null;
        var sourceCache = new Dictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)?>(StringComparer.Ordinal);
        if (SavedPlacements(save) is { Stations.Count: > 0 } records)
        {
            sceneIds = CampaignSceneIds.Capture(game);
            foreach (CampaignPlacementRecord placement in records.Stations)
            {
                if (placement.SourcePack is { } identity)
                    present.Add(identity);
                RestoreSaved(game, save, placement, restoredItems, restoredFurniture, sceneIds, sourceCache);
            }
        }

        CampaignSaveBindings.RestoreCampaignItemParents(save, restoredItems);
        StationPropBindings.ApplyCampaignFurniture(restoredFurniture, log);
        if (worldPacks != null)
        {
            try { RestorePacks(game, save, present, worldPacks, sceneIds, sourceCache); }
            catch (Exception error) { log.LogError($"[world packs] Could not discover World Packs: {error}"); }
        }
        MapBuilderApi.NotifyRestored(log);
    }

    private void RestoreSaved(GameManager game, SaveData save, CampaignPlacementRecord placement, List<Grabbable> restoredItems,
        List<Furniture> restoredFurniture, CampaignSceneIds sceneIds,
        Dictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)?> sourceCache)
    {
        string? name = null;
        try
        {
            if (placement.RawFallback != null || placement.Name == null)
                throw new InvalidDataException("Missing destination name.");
            name = placement.Name;
            if (!CampaignPlacement.ValidName(name)) throw new InvalidDataException($"Invalid destination name '{name}'.");
            CheckName(game, name);
            var (draft, position, yaw, airlock, id, atmosphere, rooms) =
                CampaignStationRecords.ReadPlacement(game, save, placement, catalog, sceneHasId: sceneIds.Contains);
            StationSources sources = Resolve(game.gameObject.scene, draft, catalog, allowMissing: true, cache: sourceCache);
            CampaignStationAssembly.Build(log, game, draft, sources, airlock, name, position, yaw, id, atmosphere, rooms,
                alignFlightPlane: placement.AlignFlightPlane, placement, restoredItems, sceneIds, restoredFurniture);
            ReportMissingModules(draft, sources, name);
            log.LogInfo($"[campaign] Restored '{name}' ({id}, prefab {draft.Id}) at {position.ToString("F3", CultureInfo.InvariantCulture)}, yaw {yaw.ToString(CultureInfo.InvariantCulture)}.");
        }
        catch (Exception error)
        {
            log.LogError($"[campaign] Could not restore station '{name ?? "<unnamed>"}': {error}");
        }
    }

    private void RestorePacks(GameManager game, SaveData save, HashSet<PackIdentity> present, WorldPacks packs,
        CampaignSceneIds? sceneIds, Dictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)?> sourceCache)
    {
        var stations = packs.Stations(catalog).OrderBy(station => station.Identity.PackId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(station => station.Identity.StationKey, StringComparer.OrdinalIgnoreCase);
        foreach (WorldPackStation station in stations)
        {
            if (present.Contains(station.Identity)) continue;
            try
            {
                sceneIds ??= CampaignSceneIds.Capture(game);
                StationDraft draft = station.ReadPrefab();
                Guid airlock = station.Airlock ?? FindAutomaticAirlock(draft);
                var (dock, _) = FindAirlock(draft, airlock);
                StationSources sources = Resolve(game.gameObject.scene, draft, catalog, allowMissing: true, cache: sourceCache);
                float clearance = CampaignFlightMap.Radius(dock, Footprint(draft, id => sources.TryGetValue(id, out var entry) ? entry.Geometry : null));
                string name = CampaignPlacement.AvailableName(station.Name, candidate =>
                    NameTaken(game, candidate) || SavedNameTaken(save, candidate));
                Vector2? preferred = station.Position is { } fixedPosition ? MapPoint(fixedPosition) : (Vector2?)null;
                Vector2 resolved = CampaignPlacement.Resolve(preferred, station.Radius, station.Seed, station.Identity.PackId,
                    station.Identity.StationKey, clearance, ShipPosition(game), ReadMap(game));
                Vector3 position = FlightPosition(resolved);
                CommitPlacement(game, draft, sources, airlock, name, position, station.Yaw, station.Identity, sceneIds);
                present.Add(station.Identity);
                ReportMissingModules(draft, sources, name);
                string moved = station.Position is { } requested && (requested.x != position.x || requested.z != position.z)
                    ? $" (relocated from {requested.ToString("F3", CultureInfo.InvariantCulture)})" : "";
                log.LogInfo($"[world packs] '{station.Identity}' resolved to '{name}' at {position.ToString("F3", CultureInfo.InvariantCulture)}{moved}, yaw {station.Yaw.ToString(CultureInfo.InvariantCulture)}.");
            }
            catch (Exception error)
            {
                log.LogWarning($"[world packs] Could not place '{station.Identity}' ({station.Name}): {error}");
            }
        }
    }

    private void ReportMissingModules(StationDraft draft, StationSources sources, string name)
    {
        string[] missing = draft.Modules.Values.Select(module => module.AssetId).Distinct()
            .Where(id => !sources.ContainsKey(id)).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        if (missing.Length > 0)
            log.LogWarning($"[campaign] '{name}' has missing assets: {string.Join(", ", missing)}. The prefab snapshot retains them.");
    }
}
