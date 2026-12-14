using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

internal sealed record ShipWallSlot(string Id, string Side, ShipWallStyle StockStyle, ShipWallStyle[] Styles);

internal sealed partial class StockGeometry
{
    private sealed record ShipWall(ShipWallSlot Slot, Dictionary<ShipWallStyle, Part?> Variants);

    internal IEnumerable<ShipWallSlot> ShipWallSlots => shipWalls.Values.Select(wall => wall.Slot)
        .GroupBy(slot => slot.Id).Select(group => group.First());

    // These RoomWall children are inert hull pieces. Gates and PIN variants carry ship behaviour.
    private static ShipWallStyle WallStyle(string name) => name switch
    {
        "EmptyWall" or "WallEmpty" or "wall_empty" => ShipWallStyle.Open,
        "DoorFrameWall" or "wall_long_frame" or "wall_short_door" => ShipWallStyle.Doorway,
        "SolidWall" or "wall_long" or "wall_short" or "wall_corner" => ShipWallStyle.Solid,
        "wall_long_window" or "wall_short_window" or "wall_corner_window" or "CorridorFront" => ShipWallStyle.Window,
        "Outside" or "wall_long_outside" or "wall_short_outside" => ShipWallStyle.Exterior,
        _ => ShipWallStyle.Default
    };

    private static string WallSlotId(StockAsset asset, Transform root, Transform slot, Transform variant, string side)
    {
        // Each glass corridor end has two stock fronts at the same opening.
        if (asset.Id == "stock.ship.room-corridor-glass" && variant.name == "CorridorFront")
            return side == "+Z" ? "RoomPartGlassUp[0]/CorridorFront[0]" : "RoomPartGlassDown[0]/CorridorFront[0]";
        var segments = new Stack<string>();
        for (Transform node = slot; node != root; node = node.parent)
            segments.Push(StockStationSource.SceneSegment(node));
        return string.Join("/", segments);
    }

    private static string WallSide(Transform slot, Transform variant, Matrix4x4 toRoot)
    {
        if (variant.name == "wall_corner") return "Corner";
        MeshFilter filter = variant.GetComponentInChildren<MeshFilter>(true);
        if (filter == null || filter.sharedMesh == null) return slot.name;
        Vector3 center = slot.InverseTransformPoint(filter.transform.TransformPoint(filter.sharedMesh.bounds.center));
        Vector3 direction = toRoot.MultiplyVector(center);
        string x = direction.x < 0f ? "−X" : "+X";
        string z = direction.z < 0f ? "−Z" : "+Z";
        return Mathf.Abs(direction.x) > Mathf.Abs(direction.z) ? x : z;
    }
}
