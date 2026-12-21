using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using static MapBuilder.StationAssembly;
using static MapBuilder.StationLighting;
using static MapBuilder.StationDoors;
using static MapBuilder.StationTraversal;
using static MapBuilder.StationSystems;

namespace MapBuilder;

internal static class PlaytestStationAssembly
{
    internal sealed record Layout(
        Dictionary<Guid, Room> Rooms,
        Dictionary<Guid, GameObject> Modules,
        Dictionary<Guid, EntryDetector> Doors,
        List<Gate> Gates,
        Gate? DockGate,
        Room? ApproachRoom,
        Room? SpaceRoom,
        Room? ExteriorItems,
        HashSet<Room> ExteriorRooms,
        HashSet<Room> ElevatorRooms,
        Bounds Limits);

    internal static Layout Build(GameObject root, Scene gameScene, StationDraft draft, IReadOnlyList<StockAsset> catalog,
        GameManager game, StationRoom entryRoom, Pose entry, StationModule? dock, Func<uint> nextId,
        Dictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)> sources, List<Mesh> ownedMeshes)
    {
        Room CreateTestRoom(string name, Bounds bounds, IReadOnlyList<Bounds>? detectionBoxes = null)
        {
            Room room = CreateRoom(root.transform, name, bounds, nextId(), detectionBoxes);
            Environment atmosphere = CreateAtmosphere(room.gameObject, nextId());
            if (detectionBoxes?.Count == 0)
                atmosphere.Data.Oxygen = 0;
            return room;
        }

        var rooms = new Dictionary<Guid, Room>();
        var exteriorRooms = new HashSet<Room>();
        Bounds area = entryRoom.Bounds;
        foreach (StationRoom record in draft.Rooms.Values)
        {
            area.Encapsulate(record.Bounds);
            Room room = CreateTestRoom(record.Name, record.Bounds, record.DetectionBoxes);
            RestoreOriginalAmbience(gameScene, room, record);
            rooms.Add(record.Id, room);
            if (record.DetectionBoxes?.Count == 0) exteriorRooms.Add(room);
        }

        var modules = new Dictionary<Guid, GameObject>();
        var doors = new Dictionary<Guid, EntryDetector>();
        var gates = new List<Gate>();
        var moduleGates = new Dictionary<Guid, Gate>();
        Gate? dockGate = null;
        Room? exteriorItems = null;
        foreach (StationModule record in draft.Modules.Values)
        {
            var (asset, source, geometry) = sources[record.AssetId];
            Room? owner = record.RoomId is { } room && IsRoomContent(asset) ? rooms[room] : null;
            bool looseItem = asset.OriginalActive && (asset.PersistentItem || asset.PlaytestPickup != StockPickup.None);
            if (owner == null && (asset.Id == StockCatalog.MiningDrillId || looseItem))
            {
                if (exteriorItems == null) exteriorItems = CreateRoom(root.transform, "Exterior items", default, nextId(), []);
                owner = exteriorItems;
            }
            Space.Data.GrabbableData? itemData = null;
            if (owner != null && looseItem)
            {
                // StationPlaytest registers the disposable item ID along with the stock test props.
                string? prefabName = asset.PlaytestPickup == StockPickup.Native && !asset.StockCanister ? source.name : null;
                itemData = InitialItemData(1u, owner, record, owner != exteriorItems && !exteriorRooms.Contains(owner), asset, prefabName);
                // The authored native pose is already placed. Leave it settled until a player moves it.
                itemData.appliedGravity = asset.OriginalItem || asset.PlaytestPickup != StockPickup.None;
            }
            GameObject instance = CreateModule(owner == null ? root.transform : owner.ContentParent,
                record, asset, source, geometry, owner, itemData: itemData, playtest: true);
            if (asset.Id == "stock.lighting.panel") AdjustPanelShadows(instance);
            area.Encapsulate(record.Pose.position);
            modules.Add(record.Id, instance);

            if (draft.Links.TryGetValue(record.Id, out DoorwayLink? link))
            {
                EntryDetector door = CreateDoor(source, instance.transform, rooms[link.BackRoomId],
                    rooms[link.FrontRoomId], nextId());
                CampaignGameBindings.WireCampaignDoor(door, door.Door);
                doors.Add(record.Id, door);
                gates.Add(door.Door);
                moduleGates[record.Id] = door.Door;
            }
            else if (geometry.GateSource != null)
            {
                Gate gate = CloneGate(geometry.GateSource, instance.transform, nextId());
                gates.Add(gate);
                moduleGates[record.Id] = gate;
                if (asset.Id == StockCatalog.DockId) CloneDockRefillers(source, instance.transform);
                if (asset.Id == StockCatalog.DockedHatchId) instance.AddComponent<DockedHatch>().Leaves = gate;
                else if (record.Id == dock?.Id) dockGate = gate;
                else if (asset.Category == StockCategory.Dock) gate.Lock();
                else
                {
                    CreateDoorIndicator(source, instance.transform, gate);
                    CampaignGameBindings.WireCampaignDoor(CreateDoorProximity(source, instance.transform), gate);
                }
            }
        }
        PlaytestThresholdShadows.RemoveCoveredFloorFaces(draft, modules, sources, ownedMeshes);
        Room? approachRoom = null;
        if (dock is { } approach)
        {
            var approachBounds = new Bounds(entry.position + Vector3.up * 0.9f, new Vector3(1.1f, 2f, 1.1f));
            approachRoom = CreateTestRoom("Dock approach", approachBounds);
            BuildApproach(root, gameScene, catalog, approach);
            area.Encapsulate(approachBounds);
        }
        area.Expand(new Vector3(12f, 8f, 12f));
        ConnectRoomLights(draft, rooms, modules);
        WireKeypads(draft, modules, moduleGates);
        StationControlWiring.Connect(draft, modules, moduleGates);
        ApplyExteriorLightBudget(root.transform);
        Room? spaceRoom = WireEvaAirlocks(root.transform, rooms.Values, null, () => (nextId(), nextId()))?.Room;
        if (spaceRoom != null) exteriorRooms.Add(spaceRoom);
        if (exteriorItems != null) exteriorRooms.Add(exteriorItems);
        HashSet<Room> elevatorRooms = WireElevators(root.transform, rooms.Values);
        WireStationSystems(root.transform, isPlaytest: true);
        ShipyardBindings.Wire(root.transform, null, playtest: true);
        if (approachRoom != null)
            AddRoomLight(approachRoom, new Bounds(entry.position + Vector3.up, Vector3.one * 2f));
        foreach (Refiller refiller in root.GetComponentsInChildren<Refiller>(true))
        {
            StockDeviceAssembly.DisableRefiller(refiller.gameObject);
            UnityEngine.Object.DestroyImmediate(refiller);
        }
        // Use the host light's settings even when the campaign world is suspended.
        Light? campaignSun = PlaytestGameBindings.ReadGlobalLight(game);
        Light playtestSun = Child(root.transform, "Playtest Sun").AddComponent<Light>();
        playtestSun.type = LightType.Directional;
        playtestSun.cullingMask = ~(1 << Workspace.Layer);
        if (campaignSun != null)
        {
            playtestSun.color = campaignSun.color;
            playtestSun.intensity = campaignSun.intensity;
            playtestSun.shadows = campaignSun.shadows;
            playtestSun.shadowBias = campaignSun.shadowBias;
            playtestSun.shadowNormalBias = campaignSun.shadowNormalBias;
            playtestSun.shadowNearPlane = campaignSun.shadowNearPlane;
            playtestSun.shadowStrength = campaignSun.shadowStrength;
            playtestSun.transform.rotation = campaignSun.transform.rotation;
        }
        else
        {
            playtestSun.color = new Color(0.821f, 0.821f, 0.821f, 1f);
            playtestSun.intensity = 1f;
            playtestSun.shadows = LightShadows.Soft;
            playtestSun.shadowBias = 0.05f;
            playtestSun.shadowNormalBias = 0.4f;
            playtestSun.shadowNearPlane = 0.1f;
            playtestSun.transform.rotation = Quaternion.Euler(35f, 45f, 0f);
        }
        RenderSettings.sun = playtestSun;

        return new Layout(rooms, modules, doors, gates, dockGate, approachRoom, spaceRoom, exteriorItems,
            exteriorRooms, elevatorRooms, area);
    }

    private static void AdjustPanelShadows(GameObject panel)
    {
        if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline || pipeline == null)
            return;

        // The stock URP depth bias lets square panels cast dark seams on coplanar floor tiles in Playtest.
        const float minimumDepthBias = 0.7f;
        foreach (Light light in panel.GetComponentsInChildren<Light>(true))
        {
            if (light.type != LightType.Point || light.shadows == LightShadows.None ||
                !light.TryGetComponent(out UniversalAdditionalLightData settings)) continue;
            if (settings.usePipelineSettings)
            {
                if (pipeline.shadowDepthBias >= minimumDepthBias) continue;
                light.shadowNormalBias = pipeline.shadowNormalBias;
                settings.usePipelineSettings = false;
            }
            light.shadowBias = Mathf.Max(light.shadowBias, minimumDepthBias);
        }
    }

    private static void BuildApproach(GameObject root, Scene gameScene, IReadOnlyList<StockAsset> catalog, StationModule dock)
    {
        StockAsset floor = catalog.FirstOrDefault(asset => asset.Category == StockCategory.Floor)
            ?? throw new InvalidDataException("The dock approach needs the stock floor tile.");
        Transform? source = StockCatalog.Resolve(gameScene, floor, StockStationDefaults.Find);
        if (source == null || StockGeometry.Read(source, floor) is not { } stock)
            throw new InvalidDataException("The dock approach floor could not be resolved.");
        for (int tile = 0; tile < 2; tile++)
        {
            GameObject instance = Child(root.transform, "Test approach floor", source.gameObject.layer);
            float offset = StockCatalog.DockOutsideOffset + tile * StockCatalog.HorizontalStep;
            instance.transform.SetLocalPositionAndRotation(dock.Pose.position + dock.Pose.forward * offset, dock.Pose.rotation);
            stock.ApplyVisual(instance, stock.Scale, solid: true);
        }
    }
}
