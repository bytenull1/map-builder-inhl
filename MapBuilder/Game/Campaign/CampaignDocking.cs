using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

internal static class CampaignDocking
{
    private const float DetectionRadius = 75f;

    internal static Guid FindAutomaticAirlock(StationDraft draft)
    {
        foreach (StationModule module in draft.Modules.Values.Where(module => module.AssetId == StockCatalog.DockId)
                     .OrderBy(module => module.Id))
        {
            try
            {
                FindAirlock(draft, module.Id);
                return module.Id;
            }
            catch (InvalidDataException) { }
        }
        throw new InvalidDataException("Automatic airlock selection found no upright Docking airlock opening into one room.");
    }

    internal static (StationModule Dock, StationRoom Room) FindAirlock(StationDraft draft, Guid airlock)
    {
        if (!draft.Modules.TryGetValue(airlock, out StationModule? dock) || dock.AssetId != StockCatalog.DockId)
            throw new InvalidDataException("Select a Docking airlock in the saved prefab.");
        string label = $"Docking airlock at {dock.Pose.position.ToString("F2", CultureInfo.InvariantCulture)}";
        if (Vector3.Dot(dock.Pose.up, Vector3.up) < 0.99999f)
            throw new InvalidDataException($"{label} is tilted. Set its X and Z rotation to 0° in the Inspector.");
        Vector3 inside = DockInteriorPoint(dock.Pose);
        StationRoom[] matches = draft.Rooms.Values.Where(room => room.Contains(inside)).ToArray();
        if (matches.Length != 1)
        {
            string fix = matches.Length == 0 ? "Snap the station-side threshold to a floor edge and extend that room to the threshold." :
                $"Adjust the bounds of {string.Join(", ", matches.Select(room => room.Name))} so only one room contains this point.";
            throw new InvalidDataException($"{label} has {matches.Length} rooms at its station-side entry {inside.ToString("F2", CultureInfo.InvariantCulture)}. {fix}");
        }
        StationRoom room = matches[0];
        return (dock, room);
    }

    internal static Vector3 DockInteriorPoint(Pose pose) =>
        pose.position - pose.forward * (StockCatalog.DockInsideOffset + 0.35f) + Vector3.up * 0.1f;

    internal static float Radius(StationModule dock, Bounds footprint) => Mathf.Max(DetectionRadius,
        CampaignFlightMap.MapPoint(dock.Pose.position + dock.Pose.forward * StockCatalog.DockOutsideOffset).magnitude + 20f,
        new Vector2(Mathf.Max(Mathf.Abs(footprint.min.x), Mathf.Abs(footprint.max.x)),
            Mathf.Max(Mathf.Abs(footprint.min.z), Mathf.Abs(footprint.max.z))).magnitude + 10f);
}
