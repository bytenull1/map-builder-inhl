using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using Space.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using static MapBuilder.StationAssembly;
using StationSources = System.Collections.Generic.Dictionary<string,
    (MapBuilder.StockAsset Asset, UnityEngine.Transform Source, MapBuilder.StockGeometry Geometry)>;
using static MapBuilder.StationLighting;
using static MapBuilder.StationDoors;
using static MapBuilder.StationTraversal;
using static MapBuilder.StationSystems;

namespace MapBuilder;

using static MapBuilder.CampaignDocking;
using static MapBuilder.StationGeometryBounds;

internal static class CampaignStationAssembly
{
    internal static void Build(ManualLogSource log, GameManager game, StationDraft draft, StationSources sources, Guid airlock, string name, Vector3 position, float yaw,
        uint stationId, uint atmosphereId, Dictionary<Guid, uint> roomIds, bool alignFlightPlane, CampaignPlacementRecord placement,
        List<Grabbable>? restoredItems = null, CampaignSceneIds? sceneIds = null, List<Furniture>? restoredFurniture = null)
    {
        var (dock, entry) = FindAirlock(draft, airlock);
        Scene scene = game.gameObject.scene;
        if (!sources.TryGetValue(dock.AssetId, out var dockSource) ||
            !dockSource.Source.TryGetComponent(out Docker stock) || stock.Owner == null)
            throw new InvalidDataException("The Shipyard campaign dock source is unavailable.");
        GameObject root = new(name) { layer = stock.Owner.gameObject.layer };
        CampaignStation? station = null;
        try
        {
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.SetParent(game.WorldObjects, false);
            // Autopilot uses the world object's local yaw for the ship heading.
            Quaternion layout = Quaternion.Euler(0f, yaw, 0f);
            Quaternion heading = Quaternion.LookRotation(-(layout * dock.Pose.forward), Vector3.up);
            root.transform.SetLocalPositionAndRotation(position, heading);
            GameObject contentParent = Child(root.transform, "Content");
            GameObject geometryRoot = Child(contentParent.transform, "Station layout");
            Quaternion layoutLocalRot = Quaternion.Inverse(heading) * layout;
            Vector3 layoutLocalPos = alignFlightPlane ? Vector3.down * dock.Pose.position.y : Vector3.zero;
            geometryRoot.transform.SetLocalPositionAndRotation(layoutLocalPos, layoutLocalRot);

            var trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = Radius(dock, Footprint(draft, id => sources.TryGetValue(id, out var entry) ? entry.Geometry : null));
            station = root.AddComponent<CampaignStation>();
            station.Data = new SpaceObjectData(stationId);
            station.Data.gameObjectData.Position = position;
            var atmosphere = CreateAtmosphere(Child(root.transform, "Atmosphere"), atmosphereId);
            var rooms = new Dictionary<Guid, Room>();
            foreach (StationRoom record in draft.Rooms.Values)
            {
                Room room = CreateRoom(geometryRoot.transform, record.Name, record.Bounds, roomIds[record.Id], record.DetectionBoxes);
                RestoreOriginalAmbience(scene, room, record);
                rooms.Add(record.Id, room);
            }

            SaveData save = SceneLoader.Instance.SaveData;
            HashSet<uint> usedIds = [stationId, atmosphereId, .. roomIds.Values];
            var evaIds = CampaignEvaExterior.ReadIds(placement);
            if (evaIds is { } storedEva) ReserveEvaIds(storedEva);
            var items = new CampaignStationItems(game, save, placement, geometryRoot.transform, usedIds, sceneIds);
            items.RestoreExterior();
            Dictionary<Guid, uint>? lockerContents = draft.Modules.Values.Any(module => module.Suit != LockerSuit.None)
                ? placement.LockerContents : null;

            Docker? docker = null;
            var moduleObjects = new Dictionary<Guid, GameObject>();
            var moduleGates = new Dictionary<Guid, Gate>();
            foreach (StationModule record in draft.Modules.Values)
            {
                if (!sources.TryGetValue(record.AssetId, out var resolved)) continue;
                var (asset, source, geometry) = resolved;
                Room? owner = record.RoomId is { } room && IsRoomContent(asset) ? rooms[room] : null;
                GrabbableData? itemData = null;
                if (asset.PersistentItem && asset.OriginalActive && !items.Prepare(record, asset, ref owner, out itemData)) continue;
                GameObject module = CreateModule(owner != null ? owner.ContentParent : geometryRoot.transform,
                    record, asset, source, geometry, owner, lockerContents, itemData, stationEnvironment: atmosphere);
                if (itemData != null) items.Add(module.GetComponent<Grabbable>(), asset);
                StationPropBindings.BindCampaignFurniture(module, record.Id, owner, save, placement, restoredFurniture);
                moduleObjects[record.Id] = module;
                if (draft.Links.TryGetValue(record.Id, out DoorwayLink? link))
                {
                    EntryDetector door = CreateDoor(source, module.transform, rooms[link.BackRoomId], rooms[link.FrontRoomId], 1u);
                    CampaignGameBindings.WireCampaignDoor(door, door.Door);
                    moduleGates[record.Id] = door.Door;
                }
                else if (geometry.GateSource != null)
                {
                    Gate gate = CloneGate(geometry.GateSource, module.transform, 1u);
                    moduleGates[record.Id] = gate;
                    if (asset.Id == StockCatalog.DockedHatchId) module.AddComponent<DockedHatch>().Leaves = gate;
                    else if (record.Id == airlock)
                    {
                        Transform point = Child(module.transform, "Ship alignment point").transform;
                        point.localPosition = Vector3.forward * StockCatalog.DockOutsideOffset;
                        point.localRotation = Quaternion.Euler(0f, 180f, 0f);
                        var (fuelRefiller, oxygenRefiller) = CloneDockRefillers(source, module.transform);
                        docker = module.AddComponent<Docker>();
                        CampaignGameBindings.PrepareCampaignDocker(docker, point, gate, rooms[entry.Id], root.transform,
                            fuelRefiller, oxygenRefiller);
                    }
                    else if (asset.Category == StockCategory.Dock) gate.Lock();
                    else
                    {
                        CreateDoorIndicator(source, module.transform, gate);
                        CampaignGameBindings.WireCampaignDoor(CreateDoorProximity(source, module.transform), gate);
                    }
                }
            }

            if (docker == null) throw new InvalidDataException("The selected airlock has no stock docking gate.");
            ConnectRoomLights(draft, rooms, moduleObjects);
            WireKeypads(draft, moduleObjects, moduleGates);
            StationControlWiring.Connect(draft, moduleObjects, moduleGates);
            ApplyExteriorLightBudget(geometryRoot.transform);
            var evaExterior = WireEvaAirlocks(geometryRoot.transform, rooms.Values, atmosphere, GetEvaIds,
                restoreExterior: evaIds.HasValue);
            HashSet<Room> cullableRooms = WireElevators(geometryRoot.transform, rooms.Values);
            // Stock disables every room at dock; native airlocks enable their inside rooms
            // when used. Stage those rooms like gate/elevator rooms so the interior does not
            // stay visible from the ship while docked.
            foreach (Airlock evaAirlock in geometryRoot.GetComponentsInChildren<Airlock>(true))
            {
                if (evaAirlock.insideRoom != null) cullableRooms.Add(evaAirlock.insideRoom);
            }
            if (evaExterior is { } exterior) cullableRooms.UnionWith(exterior.AsteroidRooms);
            foreach (var (id, link) in draft.Links)
            {
                if (!moduleGates.ContainsKey(id)) continue;
                cullableRooms.Add(rooms[link.BackRoomId]);
                cullableRooms.Add(rooms[link.FrontRoomId]);
            }
            WireStationSystems(geometryRoot.transform, isPlaytest: false);
            ShipyardBindings.Wire(geometryRoot.transform, docker, playtest: false);
            GameObject optimizedParent = OptimizedStationShell.Build(root.transform, station, draft, sources, layoutLocalPos, layoutLocalRot);
            GameObject lodParent = DistantStationLod.Build(root.transform, station, draft, sources, stock.Owner, game, layoutLocalPos, layoutLocalRot);
            log.LogDebug($"[campaign] '{name}' shells: content {contentParent.GetComponentsInChildren<Renderer>(true).Length} renderers, " +
                $"optimized {optimizedParent.GetComponentsInChildren<Renderer>(true).Length}, lod {lodParent.GetComponentsInChildren<Renderer>(true).Length}.");
            Transform teleport = Child(root.transform, "Station entry").transform;
            Vector3 teleportLocal = dock.Pose.position - dock.Pose.forward * (StockCatalog.DockInsideOffset + 0.75f) + Vector3.up * 0.1f;
            teleport.localPosition = layoutLocalPos + layoutLocalRot * teleportLocal;
            Room entryRoom = rooms[entry.Id];
            CampaignGameBindings.PrepareCampaignStation(station, stock.Owner, docker, rooms.Values.ToArray(), atmosphere, teleport,
                contentParent, optimizedParent, lodParent);
            station.Log = log;
            station.Placement = placement;
            station.Modules = draft.Modules.Values.Select(module =>
                (module.Id, module.AssetId, (GameObject?)moduleObjects.GetValueOrDefault(module.Id),
                    (Gate?)moduleGates.GetValueOrDefault(module.Id), draft.Links.ContainsKey(module.Id))).ToArray();
            if (evaExterior is { } evaRooms)
            {
                station.ExteriorSpace = evaRooms.Room;
                station.AsteroidRooms.UnionWith(evaRooms.AsteroidRooms);
            }
            station.Prepare(entryRoom, cullableRooms);
            foreach (Refiller refiller in geometryRoot.GetComponentsInChildren<Refiller>(true))
            {
                if (!refiller.Initialized) refiller.Init(station);
                refiller.gameObject.AddComponent<CampaignRefillTerminal>().Bind(refiller, docker);
            }
            root.SetActive(true);
            CampaignGameBindings.RegisterStationIds(game, station, atmosphere, rooms.Values, sceneIds);
            if (evaExterior is { } eva)
            {
                StationComponentBindings.RegisterTransient(eva.Room);
                CampaignGameBindings.CacheSceneObject(game, eva.Room);
                sceneIds?.Add(eva.Room.EditorID);
                StationComponentBindings.RegisterTransient(eva.Atmosphere);
                CampaignGameBindings.CacheSceneObject(game, eva.Atmosphere);
                sceneIds?.Add(eva.Atmosphere.EditorID);
                CampaignEvaExterior.WriteIds(placement, (eva.Room.EditorID, eva.Atmosphere.EditorID));
            }
            items.Commit(restoredItems);
            log.LogDebug($"[campaign] '{name}' active with airlock {airlock}, entry room '{entryRoom.name}', radius {trigger.radius:F1}.");

            (uint Room, uint Atmosphere) GetEvaIds()
            {
                if (evaIds is { } existing) return existing;
                var ids = (save.NextFreeID, save.NextFreeID);
                ReserveEvaIds(ids);
                return ids;
            }

            void ReserveEvaIds((uint Room, uint Atmosphere) ids)
            {
                ReadOnlySpan<uint> evaPair = [ids.Room, ids.Atmosphere];
                foreach (uint id in evaPair)
                {
                    bool existsInScene = sceneIds != null ? sceneIds.Contains(id) : game.FindObjectByID(id) != null;
                    if (id < 1000000 || !usedIds.Add(id) || existsInScene || save.GetObjectData(id) != null)
                        throw new InvalidDataException($"EVA exterior ID {id} conflicts with this save.");
                }
            }
        }
        catch
        {
            // Unity skips OnDestroy when the station has never been active.
            if (station != null) station.ShellMeshes.Release();
            root.SetActive(false);
            root.transform.SetParent(null);
            Object.Destroy(root);
            throw;
        }
    }
}
