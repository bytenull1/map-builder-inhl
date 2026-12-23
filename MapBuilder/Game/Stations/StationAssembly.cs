using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Space.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MapBuilder;

/// <summary>Build stock geometry and wired room components beneath an inactive station root.</summary>
internal static class StationAssembly
{
    private static readonly List<Component> ComponentBuffer = [];
    private static readonly List<Mountable> MountableBuffer = [];
    internal static Dictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)> Resolve(
        Scene gameScene, StationDraft draft, IReadOnlyList<StockAsset> catalog, bool allowMissing = false,
        Dictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)?>? cache = null)
    {
        var sources = new Dictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)>();
        foreach (string id in draft.Modules.Values.Select(module => module.AssetId).Distinct())
        {
            if (cache != null && cache.TryGetValue(id, out var cached))
            {
                if (cached is { } hit) sources.Add(id, hit);
                else if (!allowMissing)
                    throw new InvalidDataException($"Asset '{id}' is unavailable. Resolve missing modules before using the station.");
                continue;
            }
            StockAsset? asset = StockCatalog.Find(catalog, id);
            Transform? source = asset == null ? null : StockCatalog.Resolve(gameScene, asset, StockStationDefaults.Find);
            if (asset == null || source == null || StockGeometry.Read(source, asset) is not { } geometry)
            {
                if (cache != null) cache[id] = null;
                if (allowMissing) continue;
                throw new InvalidDataException($"Asset '{id}' is unavailable. Resolve missing modules before using the station.");
            }
            var resolved = (asset, source, geometry);
            if (cache != null) cache[id] = resolved;
            sources.Add(id, resolved);
        }
        return sources;
    }

    internal static bool IsRoomContent(StockAsset asset) =>
        asset.Category is StockCategory.Furniture or StockCategory.Storage or StockCategory.Lighting or StockCategory.Prop;

    internal static GameObject CreateModule(Transform parent, StationModule record, StockAsset asset,
        Transform source, StockGeometry geometry, Room? room = null, Dictionary<Guid, uint>? campaignLockerContents = null,
        GrabbableData? itemData = null, Environment? stationEnvironment = null, bool playtest = false)
    {
        if (!asset.OriginalItem && !StockCatalog.HasValidScale(asset, record.Scale, geometry.Scale))
            throw new InvalidDataException($"{asset.Name} ({record.Id}) has a modified scale. Restore its stock scale in the prefab.");
        Vector3 scale = asset.UsesStockScale && !asset.OriginalItem ? geometry.Scale : record.Scale;
        if (asset.Native && asset.MirrorX) scale.x = -scale.x;
        if (playtest && StockCatalog.IsDevicePreview(asset.Id))
        {
            GameObject preview = Child(parent, asset.Name, source.gameObject.layer);
            preview.transform.SetLocalPositionAndRotation(record.Pose.position, record.Pose.rotation);
            StockDeviceAssembly.Build(source, preview.transform, asset, scale);
            return preview;
        }

        bool playtestDrill = playtest && asset.Id == StockCatalog.MiningDrillId;
        bool nativePickup = itemData != null && asset.PlaytestPickup == StockPickup.Native;
        if (asset.Native || asset.StockCanister || playtestDrill || nativePickup)
        {
            // Keep native props as direct children of room.ContentParent (2 levels below Room) so items spawned
            // by Shop, VendingMachine, PlantSpot, or ResourceManufacturer resolve their parent Room cleanly.
            // Self-anchored Doors (e.g. FenceGate, where doorAnchor == transform) reset localRotation to identity
            // on CloseInstantly(), so wrap them in a pivot that preserves the module's authored pose.
            Transform spawnParent = parent;
            GameObject? pivot = null;
            if (asset.OriginalParentLevels > 0 ||
                source.TryGetComponent(out Door sourceDoor) && StationTraversalBindings.DoorUsesSelfAnchor(sourceDoor))
            {
                pivot = Child(parent, asset.Name, source.gameObject.layer);
                Vector3 pivotOffset = Vector3.Scale(asset.Offset, scale);
                pivot.transform.SetLocalPositionAndRotation(
                    record.Pose.position + record.Pose.rotation * pivotOffset,
                    record.Pose.rotation * asset.Orientation);
                // The mirror belongs to the Door's own transform: stock swings the scaled leaf
                // (R * S * angle), while a mirrored parent would negate the swing instead.
                pivot.transform.localScale = asset.OriginalParentLevels > 0 ? scale : Vector3.one;
                spawnParent = pivot.transform;
                if (asset.OriginalParentLevels > 0)
                {
                    var chain = new Stack<Transform>();
                    for (Transform node = source; chain.Count < asset.OriginalParentLevels; node = node.parent)
                        chain.Push(node);
                    // The clone below supplies the final transform in the chain.
                    Transform[] steps = chain.ToArray();
                    for (int index = 0; index < steps.Length - 1; index++)
                    {
                        Transform node = steps[index];
                        Transform step = Child(spawnParent, node.name, node.gameObject.layer).transform;
                        step.SetLocalPositionAndRotation(node.localPosition, node.localRotation);
                        step.localScale = node.localScale;
                        spawnParent = step;
                    }
                }
            }
            GameObject native = Object.Instantiate(source.gameObject, spawnParent, false);
            if (StockStationDefaults.Contains(source))
            {
                ComponentBuffer.Clear();
                native.GetComponentsInChildren(true, ComponentBuffer);
                for (int i = 0; i < ComponentBuffer.Count; i++)
                {
                    Component component = ComponentBuffer[i];
                    if (component != null && component is not Transform) component.hideFlags &= ~HideFlags.DontSave;
                }
                ComponentBuffer.Clear();
            }
            native.name = asset.Name;
            if (asset.OriginalParentLevels > 0)
            {
                native.transform.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
                native.transform.localScale = source.localScale;
            }
            else if (pivot != null)
            {
                native.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                native.transform.localScale = scale;
            }
            else
            {
                Vector3 offset = Vector3.Scale(asset.Offset, scale);
                native.transform.SetLocalPositionAndRotation(
                    record.Pose.position + record.Pose.rotation * offset,
                    record.Pose.rotation * asset.Orientation);
                // A 90° YawOffset rotates the clone beneath its authored scale, swapping horizontal axes.
                bool swapHorizontalScale = playtestDrill ||
                    !asset.UsesStockScale && Mathf.Approximately(Mathf.Abs(asset.YawOffset % 180f), 90f);
                native.transform.localScale = swapHorizontalScale ? new Vector3(scale.z, scale.y, scale.x) : scale;
            }
            if (asset.Material != null && native.TryGetComponent(out MeshRenderer renderer))
                renderer.sharedMaterial = Resources.Load<Material>(asset.Material);
            if (asset.NativeOriginal)
            {
                OriginalStationVisibility.RemoveVariants(native.transform);
                foreach (NavNode node in native.GetComponentsInChildren<NavNode>(true)) Object.DestroyImmediate(node);
                if (StockCatalog.IsOxygenRobot(asset.Id))
                {
                    foreach (MonoBehaviour behaviour in native.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (behaviour != null && behaviour.GetType().Assembly == typeof(SpaceStation).Assembly)
                            Object.DestroyImmediate(behaviour);
                    }
                    if (!record.EffectiveRobotLight)
                    {
                        foreach (Transform node in native.GetComponentsInChildren<Transform>(true))
                        {
                            if (node != null && node.name == "Light" && node.parent != null && node.parent.name == "EyeAnchor")
                            {
                                Object.DestroyImmediate(node.gameObject);
                                break;
                            }
                        }
                    }
                }
                foreach (Light light in native.GetComponentsInChildren<Light>(true))
                    if (light.type != LightType.Directional) light.shadows = LightShadows.None;
            }
            if (playtest && native.TryGetComponent(out Radio radio)) StockPickupBindings.PrepareRadio(radio);
            StationPropBindings.PrepareStationProp(native, room, source, record.Plant, asset.NativeOriginal, stationEnvironment);
            if (nativePickup) StockPickupBindings.Prepare(native);
            if (playtestDrill) native.AddComponent<PlaytestMiningDrill>().Bind();
            if (StationWiring.IsStandaloneControl(asset.Id))
            {
                Interactable control = native.GetComponent<Interactable>();
                StationPropBindings.ClearControlEvents(control);
                // Keep the stock switch travel and extend the based buttons' hit area over the cap.
                Bounds bounds = geometry.Bounds;
                if (native.TryGetComponent(out MeshCollider stockCollider) && stockCollider.sharedMesh != null)
                {
                    bounds.Encapsulate(stockCollider.sharedMesh.bounds);
                    Object.DestroyImmediate(stockCollider);
                }
                BoxCollider hitArea = native.AddComponent<BoxCollider>();
                hitArea.center = bounds.center;
                hitArea.size = bounds.size;
            }
            if (asset.StockCanister)
            {
                if (!native.TryGetComponent(out ResourceContainer canister))
                    throw new InvalidDataException($"{asset.Name} needs a stock ResourceContainer.");
                StationPropBindings.PrepareCanister(canister);
            }
            if (itemData != null && (asset.OriginalItem || asset.StockCanister || nativePickup) &&
                native.TryGetComponent(out Grabbable item))
            {
                if (nativePickup && playtest)
                {
                    itemData.GameObjectData.Position = native.transform.localPosition;
                    itemData.GameObjectData.Rotation = native.transform.localRotation;
                }
                StationPropBindings.PrepareOriginalItem(item, itemData, stationEnvironment != null);
                if (nativePickup && !playtest && !asset.StockCanister)
                    item.CachedRigidbody.isKinematic = itemData.appliedGravity;
            }
            if (record.Suit != LockerSuit.None)
                StationLockerBindings.PrepareLockerSuit(native, record, room, campaignLockerContents);
            MountableBuffer.Clear();
            native.GetComponentsInChildren(true, MountableBuffer);
            for (int i = 0; i < MountableBuffer.Count; i++)
                ConnectSeatCollision(MountableBuffer[i], native);
            MountableBuffer.Clear();
            native.SetActive(asset.OriginalActive && (itemData == null || itemData.isActive));
            return pivot != null ? pivot : native;
        }
        GameObject instance = Child(parent, asset.Name, source.gameObject.layer);
        instance.transform.SetLocalPositionAndRotation(record.Pose.position, record.Pose.rotation);
        if (asset.BuildImportedCabinet is { } buildCabinet)
        {
            buildCabinet(instance, scale);
            return instance;
        }
        bool modelPickup = itemData != null && asset.PlaytestPickup == StockPickup.Geometry;
        geometry.ApplyVisual(instance, scale, solid: !asset.VisualOnly && !modelPickup, plant: record.Plant,
            walls: record.ShipWalls, robotLight: record.EffectiveRobotLight);
        if (record.AssetId == StationWiring.DisplayId)
            HatchStatusReadout.Build(source, instance, record.Wire != null);
        if (itemData != null && room != null)
            ImportedItemBindings.Prepare(instance, room, itemData, geometry.Bounds, asset);
        return instance;
    }

    internal static GrabbableData InitialItemData(uint id, Room room, StationModule record, bool useGravity,
        StockAsset asset, string? prefabName = null)
    {
        var data = new GrabbableData(id, room.Data.ID, prefabName ?? record.AssetId) { useGravity = useGravity, isActive = true };
        data.GameObjectData.Position = asset.StockCanister || asset.PlaytestPickup == StockPickup.Native
            ? record.Pose.position + record.Pose.rotation * Vector3.Scale(asset.Offset, record.Scale)
            : record.Pose.position;
        data.GameObjectData.Rotation = asset.PlaytestPickup == StockPickup.Native && !asset.StockCanister
            ? record.Pose.rotation * asset.Orientation
            : record.Pose.rotation;
        return data;
    }

    private static void ConnectSeatCollision(Mountable seat, GameObject owner)
    {
        Collider[] shapes = owner.GetComponentsInChildren<Collider>(true);
        var ignored = new List<Collider>(shapes.Length);
        // The native mount puts the character capsule into the seat. Ignore only that seat while mounted.
        seat.OnMounted.AddListener(player =>
        {
            if (!player.TryGetComponent(out CharacterController capsule)) return;
            foreach (Collider shape in shapes)
            {
                if (shape == null || shape.isTrigger || !shape.enabled || !shape.gameObject.activeInHierarchy ||
                    Physics.GetIgnoreCollision(capsule, shape)) continue;
                Physics.IgnoreCollision(capsule, shape);
                ignored.Add(shape);
            }
        });
        seat.OnDismounted.AddListener(player =>
        {
            if (player.TryGetComponent(out CharacterController capsule))
                foreach (Collider shape in ignored)
                {
                    if (shape != null) Physics.IgnoreCollision(capsule, shape, false);
                }
            ignored.Clear();
        });
    }

    internal static void RestoreOriginalAmbience(Scene scene, Room room, StationRoom record)
    {
        if (record.OriginalAmbience is not { } path) return;
        var locator = new StockAsset { Source = path, Collision = StockCollision.Source };
        Transform? original = StockCatalog.Resolve(scene, locator, StockStationDefaults.Find);
        if (original == null || !original.TryGetComponent(out RoomAmbience _) ||
            !StockStationSource.IsInStockStation(original))
            throw new InvalidDataException($"Room '{record.Name}' cannot resolve ambience '{path}'.");
        StationComponentBindings.CopyOriginalAmbience(original, room);
    }

    internal static Room CreateRoom(Transform parent, string name, Bounds bounds, uint id,
        IReadOnlyList<Bounds>? detectionBoxes = null)
    {
        GameObject roomObject = Child(parent, name);
        GameObject content = Child(roomObject.transform, "Content");
        var detector = roomObject.AddComponent<InstantItemDetector>();
        var room = roomObject.AddComponent<Room>();
        StationComponentBindings.PrepareRoom(room, content, detector, bounds, id, detectionBoxes);
        return room;
    }

    internal static Environment CreateAtmosphere(GameObject owner, uint id)
    {
        var atmosphere = owner.AddComponent<Environment>();
        atmosphere.Data = new EnvironmentData(id) { Oxygen = 2400, Temperature = 2200 };
        return atmosphere;
    }

    internal static GameObject Child(Transform parent, string name, int layer = 0)
    {
        var child = new GameObject(name) { layer = layer };
        child.transform.SetParent(parent, false);
        return child;
    }
}
