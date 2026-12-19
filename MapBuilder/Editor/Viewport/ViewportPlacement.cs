using System;
using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal sealed class ViewportPlacement(DraftSceneProjection projection, PhysicsScene physics, Vector3 origin,
    Func<StationDraft, StationModule, bool> inPlacementView)
{
    private readonly Dictionary<(int X, int Z), List<StationModule>> spatialBuckets = [];
    private readonly List<StationModule> nearbyCandidates = [];
    private readonly RaycastHit[] gridFloorHits = new RaycastHit[64];
    private RaycastHit[] pickHits = new RaycastHit[32];
    private int spatialVersion = -1;

    internal void InvalidateIndex() => spatialVersion = -1;

    /// <summary>
    /// Raycast from station-local coordinates into the workspace physics scene.
    /// The hit point is in world coordinates.
    /// </summary>
    internal bool Cast(Ray ray, float farClip, out RaycastHit hit)
    {
        projection.SyncPhysics();
        return physics.Raycast(ray.origin + origin, ray.direction, out hit, farClip,
            1 << Workspace.Layer, QueryTriggerInteraction.Ignore);
    }

    internal Guid? PickModule(Ray ray, float farClip, HashSet<Guid> unpickable, Predicate<Guid>? gateTarget = null)
    {
        if (gateTarget == null)
        {
            if (!Cast(ray, farClip, out RaycastHit first) || !projection.TryPick(first.collider, out Guid firstId)) return null;
            if (!unpickable.Contains(firstId)) return firstId;
        }
        else projection.SyncPhysics();

        QueryTriggerInteraction query = gateTarget == null ? QueryTriggerInteraction.Ignore : QueryTriggerInteraction.Collide;
        int count = physics.Raycast(ray.origin + origin, ray.direction, pickHits, farClip, 1 << Workspace.Layer, query);
        while (count == pickHits.Length)
        {
            Array.Resize(ref pickHits, pickHits.Length * 2);
            count = physics.Raycast(ray.origin + origin, ray.direction, pickHits, farClip, 1 << Workspace.Layer, query);
        }
        Guid? nearest = null;
        float distance = float.PositiveInfinity;
        for (int index = 0; index < count; index++)
        {
            RaycastHit hit = pickHits[index];
            if (hit.distance >= distance || !projection.TryPick(hit.collider, out Guid id) || unpickable.Contains(id) ||
                (hit.collider.isTrigger && gateTarget?.Invoke(id) != true))
                continue;
            nearest = id;
            distance = hit.distance;
        }
        return nearest;
    }

    internal static bool PointOnPlane(Ray ray, float height, float farClip, out Vector3 point)
    {
        Plane plane = new(Vector3.up, Vector3.up * height);
        point = Vector3.zero;
        if (!plane.Raycast(ray, out float distance) || distance > farClip) return false;
        point = ray.GetPoint(distance);
        point.y = height;
        return true;
    }

    internal static float RoomHeightAtElevation(StationDraft draft, Guid? activeRoom) =>
        activeRoom is { } id && draft.Rooms.TryGetValue(id, out StationRoom? room) &&
        Mathf.Abs(room.Bounds.min.y - draft.Grid.Elevation) < 0.01f ? room.Bounds.size.y : StockCatalog.WallHeight;

    /// <summary>
    /// Find a preview pose for the selected stock asset using the current placement mode.
    /// </summary>
    internal PlacementPose? FindPose(StationDraft draft, StockAsset asset, float yaw, Guid? activeRoom, Ray ray, float farClip)
    {
        if (projection.KnownGeometry(asset.Id) is not { } stock) return null;

        yaw += asset.PlacementYaw;
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        bool ceiling = asset.Category == StockCategory.Ceiling;
        float height = draft.Grid.Elevation + (ceiling ? RoomHeightAtElevation(draft, activeRoom) : 0f);
        if (draft.Grid.Mode == PlacementMode.Surface && Cast(ray, farClip, out RaycastHit hit))
        {
            Vector3 pointOnSurface = hit.point - origin;
            if (!ceiling)
            {
                if (Placement.UsesControlMount(asset.Id))
                {
                    rotation = Placement.ControlMountRotation(hit.normal, yaw, asset.Id);
                }
                else if (Placement.IsWallMounted(asset.Category, hit.normal))
                {
                    rotation = Placement.WallRotation(hit.normal, yaw, asset.Id);
                }
                Vector3 pivot = Placement.ContactPivot(pointOnSurface, hit.normal, rotation, stock.Bounds, stock.Scale);
                return new PlacementPose(new Pose(pivot, rotation));
            }
            if (projection.TryPick(hit.collider, out Guid id))
            {
                StationModule support = draft.Modules[id];
                StockCategory? category = projection.AssetFor(support.AssetId)?.Category;
                if (Vector3.Dot(support.Pose.up, Vector3.up) > 0.999f)
                {
                    if (category == StockCategory.Ceiling) height = support.Pose.position.y;
                    if (category is StockCategory.Wall or StockCategory.Doorway or StockCategory.Window)
                    {
                        height = projection.KnownGeometry(support.AssetId) is { } wall
                            ? support.Pose.position.y + wall.Bounds.max.y * support.Scale.y
                            : support.Pose.position.y + StockCatalog.WallHeight;
                        if (hit.normal.y > 0.99f)
                            return new PlacementPose(new Pose(Placement.OnGrid(new Vector3(pointOnSurface.x,
                                pointOnSurface.y, pointOnSurface.z), support.Pose.position), rotation));
                    }
                    if (category == StockCategory.Ceiling)
                    {
                        pointOnSurface += new Vector3(hit.normal.x, 0f, hit.normal.z) * 0.25f;
                        return new PlacementPose(new Pose(Placement.OnGrid(new Vector3(pointOnSurface.x,
                            height, pointOnSurface.z), support.Pose.position), rotation));
                    }
                }
            }
        }

        if (!PointOnPlane(ray, height, farClip, out Vector3 point)) return null;
        if (asset.Category is StockCategory.Prop or StockCategory.Storage or StockCategory.Furniture)
        {
            if (draft.Grid.Mode == PlacementMode.Grid) point.y = GridFloorHeight(draft, Placement.OnGrid(point));
            point.y += Mathf.Max(0f, -stock.FloorSupport * stock.Scale.y);
        }
        return draft.Grid.Mode switch
        {
            PlacementMode.Connector => Placement.Connect(new Pose(point, rotation), asset, stock.Scale,
                ConnectorCandidates(draft, point, asset.Category == StockCategory.Dock),
                id => projection.KnownGeometry(id) != null ? projection.AssetFor(id) : null),
            PlacementMode.Grid => new PlacementPose(new Pose(Placement.OnGrid(point), rotation)),
            PlacementMode.Surface when ceiling => new PlacementPose(new Pose(Placement.OnGrid(point), rotation)),
            _ => new PlacementPose(new Pose(point, rotation))
        };
    }

    private float GridFloorHeight(StationDraft draft, Vector3 gridPoint)
    {
        // Stay on this construction level while allowing for raised floor tiles and overlays.
        const float reach = StockCatalog.HorizontalStep * 0.25f;
        projection.SyncPhysics();
        int count = physics.Raycast(gridPoint + origin + Vector3.up * reach, Vector3.down, gridFloorHits,
            2f * reach, 1 << Workspace.Layer, QueryTriggerInteraction.Ignore);
        float surface = gridPoint.y;
        for (int index = 0; index < count; index++)
        {
            RaycastHit hit = gridFloorHits[index];
            if (hit.normal.y < 0.9f || !projection.TryPick(hit.collider, out Guid id) ||
                projection.AssetFor(draft.Modules[id].AssetId) is not { } support) continue;
            if (OriginalStationVisuals.Category(support) == StockCategory.Floor ||
                support.Category == StockCategory.Room && StockGeometry.IsShellFloor(hit.collider.transform))
            {
                surface = Mathf.Max(surface, hit.point.y - origin.y);
            }
        }
        return surface;
    }

    internal bool TryWalkableFloor(StationDraft draft, Ray ray, float farClip, out Vector3 point)
        => TryWalkableFloor(draft, ray, farClip, out point, out _);

    private bool TryWalkableFloor(StationDraft draft, Ray ray, float farClip, out Vector3 point, out Guid support)
    {
        point = Vector3.zero;
        support = default;
        if (!Cast(ray, farClip, out RaycastHit hit) || hit.normal.y < 0.9f ||
            !projection.TryPick(hit.collider, out Guid id)) return false;
        StockAsset? asset = projection.AssetFor(draft.Modules[id].AssetId);
        if (asset?.Category != StockCategory.Floor && asset?.Id != StockCatalog.DockId &&
            !(asset?.Id.StartsWith("stock.hull.dock-", StringComparison.Ordinal) ?? false) &&
            !IsHullFloor(asset, hit.collider.transform) &&
            (asset?.Collision != StockCollision.Source || projection.KnownGeometry(asset.Id)?.HasSourceColliders != true)) return false;
        point = hit.point - origin;
        support = id;
        return true;
    }

    private static bool IsHullFloor(StockAsset? asset, Transform part) =>
        asset?.Id is "stock.ship.floor" or "stock.ship.floor-corner" ||
        (asset?.Category == StockCategory.Room || asset != null && StockCatalog.IsShipRoom(asset.Id)) &&
        StockGeometry.IsShellFloor(part);

    internal bool HasWalkableFloor(StationDraft draft, Vector3 point, float farClip) =>
        TryWalkableFloor(draft, new Ray(point + Vector3.up * 0.18f, Vector3.down), farClip, out Vector3 floor) &&
        Mathf.Abs(point.y - floor.y) <= 0.18f;

    private const float SpatialCellSize = StockCatalog.HorizontalStep * 2f;

    private IEnumerable<StationModule> ConnectorCandidates(StationDraft draft, Vector3 position, bool largeReach)
    {
        if (spatialVersion != draft.Version)
        {
            spatialVersion = draft.Version;
            spatialBuckets.Clear();
            foreach (StationModule module in draft.Modules.Values)
            {
                var key = (Mathf.FloorToInt(module.Pose.position.x / SpatialCellSize),
                    Mathf.FloorToInt(module.Pose.position.z / SpatialCellSize));
                if (!spatialBuckets.TryGetValue(key, out var list))
                {
                    list = [];
                    spatialBuckets.Add(key, list);
                }
                list.Add(module);
            }
        }
        int cx = Mathf.FloorToInt(position.x / SpatialCellSize);
        int cz = Mathf.FloorToInt(position.z / SpatialCellSize);
        int radius = largeReach ? 2 : 1;
        nearbyCandidates.Clear();
        for (int dx = -radius; dx <= radius; dx++)
            for (int dz = -radius; dz <= radius; dz++)
            {
                if (!spatialBuckets.TryGetValue((cx + dx, cz + dz), out var bucket)) continue;
                foreach (StationModule module in bucket)
                    if (inPlacementView(draft, module)) nearbyCandidates.Add(module);
            }
        return nearbyCandidates;
    }
}
