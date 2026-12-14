using System;
using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal readonly record struct ConnectorMatch(Guid TargetId, Vector3 Position, Quaternion Facing);
internal readonly record struct PlacementPose(Pose Pose, ConnectorMatch? Match = null);

/// <summary>
/// Compute station-local placement poses for the stock kit. See docs/stock-assets.md.
/// </summary>
internal static class Placement
{
    private const float ConnectorRange = 0.4f;
    private static readonly Quaternion Opposed = Quaternion.Euler(0f, 180f, 0f);

    internal static float Snap(float value, float step) => Mathf.Round(value / step) * step;

    internal static Vector3 OnGrid(Vector3 point) => new(
        Snap(point.x, StockCatalog.HorizontalStep), point.y, Snap(point.z, StockCatalog.HorizontalStep));

    internal static Vector3 OnGrid(Vector3 point, Vector3 origin) =>
        origin + OnGrid(point - origin);

    /// <summary>Furnishing pieces hit on a vertical face are aligned to it. See docs/stock-assets.md.</summary>
    internal static bool IsWallMounted(StockCategory category, Vector3 normal) =>
        category is StockCategory.Furniture or StockCategory.Storage or StockCategory.Lighting or StockCategory.Prop &&
        Mathf.Abs(normal.y) < 0.1f && new Vector2(normal.x, normal.z).sqrMagnitude > 0.8f;

    internal static bool UsesControlMount(string assetId) => StationWiring.IsStandaloneControl(assetId) ||
        assetId == StockCatalog.LightSwitchId || assetId == StationWiring.DisplayId;

    internal static Quaternion ControlMountRotation(Vector3 normal, float angle, string assetId)
    {
        Quaternion facing = Quaternion.LookRotation(normal, Mathf.Abs(normal.y) > 0.999f ? Vector3.forward : Vector3.up);
        Quaternion mount = assetId switch
        {
            StationWiring.DisplayId => Quaternion.Euler(0f, 180f, 90f),
            StockCatalog.LightSwitchId or "stock.prop.control-switch-flush" => Quaternion.Euler(0f, 90f, 90f),
            _ => Quaternion.Euler(90f, 0f, 0f)
        };
        return facing * Quaternion.AngleAxis(angle, Vector3.forward) * mount;
    }

    /// <summary>
    /// Align a piece to a vertical wall normal. Upright assets face local +Z out of the wall; flat +Y-facing
    /// wall pieces (strip/panel lights, posters, and decals) tilt local +Y out of the wall instead.
    /// </summary>
    internal static Quaternion WallRotation(Vector3 normal, float yaw, string? assetId = null)
    {
        Quaternion facing = Quaternion.LookRotation(new Vector3(normal.x, 0f, normal.z).normalized, Vector3.up);
        if (assetId is "stock.lighting.strip" or "stock.lighting.panel")
            return facing * Quaternion.Euler(0f, 0f, yaw) * Quaternion.Euler(90f, 0f, 0f);
        if (assetId != null && (assetId == "shipyard.prop.poster" ||
            assetId.StartsWith("stock.prop.poster-", StringComparison.Ordinal) ||
            assetId.StartsWith("stock.prop.decal-", StringComparison.Ordinal)))
            return facing * Quaternion.Euler(0f, 0f, yaw) * Quaternion.Euler(-90f, 180f, 0f);
        return facing * Quaternion.Euler(0f, yaw, 0f);
    }

    internal static Vector3 ContactPivot(Vector3 point, Vector3 normal, Quaternion rotation, Bounds bounds, Vector3 scale)
    {
        Vector3 localNormal = Quaternion.Inverse(rotation) * normal;
        Vector3 center = Vector3.Scale(bounds.center, scale);
        Vector3 size = Vector3.Scale(bounds.extents, scale);
        float halfThickness = Mathf.Abs(size.x * localNormal.x) + Mathf.Abs(size.y * localNormal.y) +
            Mathf.Abs(size.z * localNormal.z);
        float support = Vector3.Dot(center, localNormal) - halfThickness;
        // Nudge zero-thickness planes (posters, decals) slightly off the hit surface to prevent z-fighting.
        if (halfThickness < 0.002f) support -= 0.005f;
        return point - normal * support;
    }

    /// <summary>
    /// Find the aligned pose closest to the cursor. Break distance ties by preferring the smaller
    /// rotation change. Fall back to grid placement when no pair is in range.
    /// </summary>
    internal static PlacementPose Connect(Pose raw, StockAsset asset, Vector3 scale, StationDraft draft,
        Func<string, StockAsset?> assetFor) =>
        Connect(raw, asset, scale, draft.Modules.Values, assetFor);

    internal static PlacementPose Connect(Pose raw, StockAsset asset, Vector3 scale, IEnumerable<StationModule> candidates,
        Func<string, StockAsset?> assetFor)
    {
        PlacementPose best = new(new Pose(OnGrid(raw.position), raw.rotation));
        float bestDistance = ConnectorRange * ConnectorRange;
        float bestAngle = float.PositiveInfinity;
        foreach (StationModule target in candidates)
        {
            // The pivot can be up to half a tile from either connector.
            float reach = ConnectorRange + StockCatalog.HorizontalStep *
                (Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) +
                 Mathf.Max(Mathf.Abs(target.Scale.x), Mathf.Abs(target.Scale.z))) / 2f;
            if (asset.Category == StockCategory.Dock || target.AssetId == StockCatalog.DockId)
                reach += StockCatalog.DockInsideOffset;
            if ((raw.position - target.Pose.position).sqrMagnitude > reach * reach) continue;
            if (assetFor(target.AssetId) is not { } targetAsset) continue;
            foreach (StockConnector socket in targetAsset.Connectors)
            {
                Vector3 point = target.Pose.position + target.Pose.rotation * Vector3.Scale(socket.Position, target.Scale);
                Quaternion facing = target.Pose.rotation * socket.Rotation;
                foreach (StockConnector plug in asset.Connectors)
                {
                    if (!plug.Fits(socket)) continue;
                    Vector3 offset = Vector3.Scale(plug.Position, scale);
                    Quaternion rotation = facing * Opposed * Quaternion.Inverse(plug.Rotation);
                    Vector3 pivot = point - rotation * offset;
                    float distance = (pivot - raw.position).sqrMagnitude;
                    if (distance > ConnectorRange * ConnectorRange) continue;
                    float angle = Quaternion.Angle(raw.rotation, rotation);
                    if (distance > bestDistance + 0.000001f ||
                        (Mathf.Abs(bestDistance - distance) < 0.000001f && angle >= bestAngle)) continue;
                    bestDistance = distance;
                    bestAngle = angle;
                    best = new PlacementPose(new Pose(pivot, rotation),
                        new ConnectorMatch(target.Id, point, facing));
                }
            }
        }
        return best;
    }
}
