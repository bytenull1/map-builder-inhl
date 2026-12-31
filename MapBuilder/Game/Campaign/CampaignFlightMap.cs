using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using MapArea = MapBuilder.CampaignPlacement.MapArea;

namespace MapBuilder;

internal static class CampaignFlightMap
{
    internal static float Radius(StationModule dock, Bounds footprint) => Mathf.Max(75f,
        MapPoint(dock.Pose.position + dock.Pose.forward * StockCatalog.DockOutsideOffset).magnitude + 20f,
        new Vector2(Mathf.Max(Mathf.Abs(footprint.min.x), Mathf.Abs(footprint.max.x)),
            Mathf.Max(Mathf.Abs(footprint.min.z), Mathf.Abs(footprint.max.z))).magnitude + 10f);

    // The ship steers about Y only. The stock map/coordinate tablet displays negated world X and Z.
    internal static Vector2 MapPoint(Vector3 world) => new(-world.x, -world.z);
    internal static Vector3 FlightPosition(Vector2 point) => new(-point.x, 0f, -point.y);

    internal static MapArea[] ReadMap(GameManager game)
    {
        var result = new List<MapArea>();
        foreach (Transform world in game.WorldObjects)
        {
            if (!world.TryGetComponent(out SpaceObject destination)) continue;
            Vector2 center = MapPoint(world.localPosition);
            float radius = 0f;
            foreach (SphereCollider trigger in world.GetComponents<SphereCollider>())
            {
                if (!trigger.isTrigger) continue;
                Vector2 triggerCenter = MapPoint(world.localPosition + world.localRotation * Vector3.Scale(trigger.center, world.localScale));
                float triggerRadius = trigger.radius * Mathf.Max(Mathf.Abs(world.localScale.x), Mathf.Abs(world.localScale.z));
                radius = Mathf.Max(radius, triggerRadius + Vector2.Distance(triggerCenter, center));
            }
            var (origin, angle) = CampaignGameBindings.StockSpawn(destination);
            result.Add(new MapArea(world.name, center, radius, destination is CampaignStation, origin, angle));
        }
        return result.ToArray();
    }

    internal static string? PlacementProblem(GameManager game, string name, Vector2 position, float radius,
        IReadOnlyList<MapArea> areas)
    {
        if (!CampaignPlacement.ValidName(name)) return CampaignPlacement.NameRule;
        if (NameTaken(game, name) || CampaignStationRecords.SavedNameTaken(SceneLoader.Instance.SaveData, name))
            return $"Destination name '{name}' is already in use. Enter a unique name.";
        return CampaignPlacement.PlacementProblem(position, radius, ShipPosition(game), areas);
    }

    internal static Vector2 ShipPosition(GameManager game) => MapPoint(-game.PlayerShip.ShipMovementManager.CumulativePosition);

    internal static Vector2 SpawnPoint(float orbit, float radians) => CampaignPlacement.SpawnPoint(orbit, radians);

    internal static void CheckName(GameManager game, string name)
    {
        if (NameTaken(game, name))
            throw new InvalidDataException($"A campaign object already uses the name '{name}'.");
    }

    internal static bool NameTaken(GameManager game, string name) => GameObject.Find(name) != null ||
        game.WorldObjects.Cast<Transform>().Any(item => string.Equals(item.name, name, StringComparison.OrdinalIgnoreCase));
}
