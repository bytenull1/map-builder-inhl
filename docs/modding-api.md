# World Packs and the modding API

World Packs and the C# API use [schema 1 prefabs](station-prefabs.md#schema-1).
For a single standalone file, see [prefab sharing](station-prefabs.md#share-a-standalone-prefab).

## Distribute files without a DLL

Put the mod in its own directory under `BepInEx/plugins/`.

```text
BepInEx/plugins/ExampleStations/
  MapBuilder/
    Prefabs/
      Relay/
        Relay.station.json
        Relay.description.md     # optional fallback description
        Photos/
          01 Exterior.png        # optional preview photos for Open
    Packs/
      Relay.stationpack.json
```

`Prefabs/` adds read-only entries in **Open** under the mod's name. Players can playtest,
place, or **Save As** an editable copy. Add `Packs/` for automatic campaign placement.
Example `Relay.stationpack.json`:

```json
{
  "schemaVersion": 1,
  "packId": "com.example.stations",
  "packVersion": "1.0.0",
  "minMapBuilderVersion": "1.0.0",
  "stations": [
    {
      "stationKey": "relay",
      "prefabFile": "../Prefabs/Relay/Relay.station.json",
      "name": "WorkshopRelay",
      "airlock": "auto",
      "position": [-4000, 0, -3000],
      "yaw": 45
    }
  ]
}
```

| Field | Rules |
| --- | --- |
| `packId` | Globally unique, preferably based on your reverse-DNS mod ID. |
| `packVersion` | Required release version with two to four numeric components, such as `1.0.0`. |
| `minMapBuilderVersion` | Optional dotted numeric version. Packs that require a newer plugin are skipped. |
| `stations` | Array of station entries. |
| `stationKey` | Stable identifier within the pack. Defaults to `name` if omitted. Supply a key if the destination name might change. Explicit keys and pack IDs use 1–128 ASCII letters, digits, periods, hyphens, or underscores and compare case-insensitively. |
| `prefabFile` | Relative path from the manifest directory to a `*.station.json` inside the enclosing `MapBuilder/` directory. The example points to the same prefab that appears in **Open**. |
| `name` | Requested destination name. Use 1–48 letters, digits, hyphens, or underscores. If the name is taken, Map Builder adds a numeric suffix. |
| `airlock` | GUID of an upright Docking airlock that opens into exactly one room, or `"auto"` to choose the first valid collar in GUID order. |
| `position` | Optional preferred `[X, 0, Z]` in world coordinates. The flight map displays `(-X, -Z)`. |
| `yaw` | Optional rotation about world Y in degrees. Defaults to 0. |
| `radius` | Optional positive distance in meters from the world origin for automatic placement. Defaults to 2000. Omit `position` to use this radius. |
| `seed` | Optional signed 32-bit integer. It affects the starting direction for automatic placement and the search around blocked points. Defaults to 0. |

Manifests ignore additive fields and reject duplicate properties and invalid known values.
Keep pack IDs and station keys stable across updates. For duplicate pack IDs, the first
eligible manifest wins: GlobalStations, then mods in path order, then API registrations.

Check the walkable route with **Test dock approach** before publishing.
See [campaign stations](campaign-stations.md#world-packs) for import, saves, and configuration.

## Register from a BepInEx plugin

Reference `MapBuilder.dll` in your C# project and declare the BepInEx dependency. Distribute your
plugin and its own prefab files. Players install Map Builder separately.

```csharp
using System.IO;
using BepInEx;
using MapBuilder.Api;

[BepInPlugin("com.example.stations", "Example Stations", "1.0.0")]
[BepInDependency("com.bytenull1.mapbuilder")]
public sealed class ExampleStations : BaseUnityPlugin
{
    private void Awake()
    {
        string folder = Path.GetDirectoryName(typeof(ExampleStations).Assembly.Location)!;
        MapBuilderApi.RegisterPrefab("com.example.stations.relay",
            Path.Combine(folder, "Relay.station.json"));
        MapBuilderApi.RegisterCampaignStation(new CampaignStationSpec(
            "com.example.stations", "relay", "com.example.stations.relay", "WorkshopRelay",
            radius: 3000f, seed: 42));
        MapBuilderApi.OnStationPlaced += StationPlaced;
        MapBuilderApi.OnCampaignStationsRestored += CampaignReady;
    }

    private void OnDisable()
    {
        MapBuilderApi.OnStationPlaced -= StationPlaced;
        MapBuilderApi.OnCampaignStationsRestored -= CampaignReady;
    }

    private void StationPlaced(CampaignStationPlacement station)
    {
        if (station.SourcePackId == "com.example.stations")
            Logger.LogInfo($"Placed {station.Name} at ({station.WorldX}, {station.WorldZ}).");
    }

    private void CampaignReady() => Logger.LogDebug("Campaign stations have been processed.");
}
```

- `ApiVersion` reports the public contract version (`1.1.0`). `CatalogRevision` reports the
  embedded stock catalog revision.
- `TryVisitCampaignModulesV1(station, visit)` reads the current campaign placement on the
  Unity thread. The callback receives the module GUID, asset ID, live transform and linked
  doorway gate. Missing modules have a null transform. Modules without a doorway link have
  a null gate. Treat scene objects as borrowed and read-only. Query again after each refresh.
  The method returns false for stock stations, stale or ambiguous records, pending removals
  and missing linked doors. Scope module GUIDs to the save and placement. Multiple placements
  may use one prefab. Draft changes do not revise an existing campaign snapshot.
- `RegisterPrefab(prefabId, prefabFile)` reads immediately. `RegisterPrefabJson(prefabId, json)`
  handles embedded or generated schema 1. Both validate, keep a process-lifetime snapshot,
  expose it read-only in **Open**, and reject duplicate IDs. Use a namespaced ID with pack ID
  character rules.
- `RegisterCampaignStation(spec)` uses an already registered prefab, which multiple stations
  may share. Duplicate pack ID/station key pairs throw. Supply both `worldX` and `worldZ` for
  a preferred position or omit both for automatic placement. Null `airlock` selects automatically.
  Changes apply on subsequent campaign loads.
- `OnStationPlaced` fires for new manual or pack placements. The payload includes final name,
  object and prefab station IDs, airlock, world pose, and nullable pack identity. Existing
  snapshots restore without it.
- `OnCampaignStationsRestored` fires once per load after snapshots and packs, even with zero
  stations. Events run on the Unity thread and can precede ship/player initialization.
  Subscriber failures are logged and other subscribers still run.
