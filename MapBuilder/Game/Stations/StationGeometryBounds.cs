using System;
using UnityEngine;

namespace MapBuilder;

internal static class StationGeometryBounds
{
    internal static Bounds Footprint(StationDraft draft, Func<string, StockGeometry?> resolve)
    {
        var bounds = new Bounds(Vector3.zero, Vector3.zero);
        foreach (StationRoom room in draft.Rooms.Values) bounds.Encapsulate(room.Bounds);
        foreach (StationModule module in draft.Modules.Values)
        {
            if (resolve(module.AssetId) is not { } geometry) continue;
            bounds.Encapsulate(ModuleWorldBounds(module, geometry));
        }
        return bounds;
    }

    internal static Bounds ModuleWorldBounds(StationModule record, StockGeometry geometry) =>
        TransformBounds(geometry.Bounds, record.Pose, record.Scale);

    internal static Bounds TransformBounds(Bounds localBounds, Pose pose, Vector3 scale)
    {
        Vector3 min = localBounds.min;
        Vector3 max = localBounds.max;
        Bounds bounds = default;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 local = new(
                (corner & 1) == 0 ? min.x : max.x,
                (corner & 2) == 0 ? min.y : max.y,
                (corner & 4) == 0 ? min.z : max.z);
            Vector3 point = pose.position + pose.rotation * Vector3.Scale(local, scale);
            if (corner == 0) bounds = new Bounds(point, Vector3.zero);
            else bounds.Encapsulate(point);
        }
        return bounds;
    }
}
