using System;
using System.Collections.Generic;
using UnityEngine;

using static MapBuilder.StationLodVolumes;

namespace MapBuilder;

internal sealed class StationLodRooms
{
    internal List<Bounds> Boxes { get; } = [];
    internal List<Bounds> OriginalBody { get; } = [];

    internal void Build(StationDraft draft,
        Func<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)?> resolveModule,
        bool editorPreview, bool showRoofs, Material? wallsMat, StationLodMeshBatches output)
    {
        var dockSleeveRooms = new HashSet<Guid>();
        var originalRooms = new HashSet<Guid>();
        var openOriginalRooms = new HashSet<Guid>();
        var shipyardRooms = new HashSet<Guid>();
        Guid? shipyardHallway = null;
        foreach (StationModule record in draft.Modules.Values)
        {
            if (resolveModule(record.AssetId) is not { } source) continue;
            if (OriginalStationVisuals.IsOriginal(source.Asset) && record.RoomId is { } originalRoom)
            {
                originalRooms.Add(originalRoom);
                string locator = source.Asset.Source;
                if (locator.Contains("/FuelBackyard[", StringComparison.Ordinal)) openOriginalRooms.Add(originalRoom);
                if (locator.Contains("/ShipyardStationParts[", StringComparison.Ordinal))
                {
                    shipyardRooms.Add(originalRoom);
                    if (locator.Contains("/YardHallway[", StringComparison.Ordinal)) shipyardHallway = originalRoom;
                }
            }
            if (!OriginalStationVisuals.LodId(source.Asset).StartsWith("stock.hull.dock-", StringComparison.Ordinal)) continue;
            foreach (StationRoom room in draft.Rooms.Values)
            {
                if (room.Contains(record.Pose.position)) dockSleeveRooms.Add(room.Id);
            }
        }

        Bounds? shipyardBody = null;
        float? shipyardDeckTop = shipyardHallway is { } hallway && draft.Rooms.TryGetValue(hallway, out StationRoom? hall)
            ? hall.Bounds.max.y : null;
        foreach (StationRoom room in draft.Rooms.Values)
        {
            if (dockSleeveRooms.Contains(room.Id)) continue;
            if (originalRooms.Contains(room.Id))
            {
                if (!editorPreview || openOriginalRooms.Contains(room.Id)) continue;
                foreach (Bounds detectionBox in room.DetectionBoxes ?? [room.Bounds])
                {
                    Bounds body = detectionBox;
                    body.Expand(new Vector3(1.25f, 0.625f, 1.25f));
                    if (shipyardDeckTop is { } top && shipyardRooms.Contains(room.Id) && body.min.y < top)
                    {
                        // One lower hull with a raised storage section, like the stock distant proxy.
                        Bounds lower = body;
                        lower.max = new Vector3(body.max.x, Mathf.Min(top, body.max.y), body.max.z);
                        Bounds merged = shipyardBody ?? lower;
                        merged.Encapsulate(lower);
                        shipyardBody = merged;
                        if (body.max.y <= top + 0.625f) continue;
                        body.min = new Vector3(body.min.x, top, body.min.z);
                    }
                    OriginalBody.Add(body);
                }
                continue;
            }
            Bounds lodBounds = new(room.Bounds.center, room.Bounds.size + new Vector3(1.25f, 1.25f, 1.25f));
            Boxes.Add(lodBounds);
            if (showRoofs) output.AddBox(wallsMat, lodBounds.center, lodBounds.size);
        }
        if (shipyardBody is { } hull) OriginalBody.Add(hull);
        if (showRoofs)
        {
            CoalesceAxisAlignedBoxes(OriginalBody);
            foreach (Bounds body in OriginalBody) output.AddBox(wallsMat, body.center, body.size);
        }

    }

    internal bool Covers(Bounds wb)
    {
        const float eps = 0.15f;
        foreach (Bounds rb in Boxes)
        {
            if (wb.min.x >= rb.min.x - eps && wb.max.x <= rb.max.x + eps &&
                wb.min.y >= rb.min.y - eps && wb.max.y <= rb.max.y + eps &&
                wb.min.z >= rb.min.z - eps && wb.max.z <= rb.max.z + eps)
                return true;
        }
        return false;
    }

}
