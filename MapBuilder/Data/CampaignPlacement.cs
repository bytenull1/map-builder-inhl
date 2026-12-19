using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

/// <summary>Horizontal flight-map clearance rules shared by the editor and World Packs.</summary>
internal static class CampaignPlacement
{
    internal readonly record struct MapArea(string Name, Vector2 Center, float Radius, bool Custom,
        Vector3 SpawnOrigin, float RandomAngle);

    internal const string NameRule = "Destination name must contain 1–48 letters, digits, hyphens or underscores.";

    internal static bool ValidName(string name) => name.Length is >= 1 and <= 48 &&
        name.All(c => char.IsLetterOrDigit(c) || c is '-' or '_');

    internal static string AvailableName(string name, Func<string, bool> taken)
    {
        string candidate = name;
        for (int number = 2; taken(candidate); number++)
        {
            string suffix = "-" + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            candidate = name[..Math.Min(name.Length, 48 - suffix.Length)] + suffix;
        }
        return candidate;
    }

    internal static string? PlacementProblem(Vector2 position, float radius, Vector2 ship, IReadOnlyList<MapArea> areas)
    {
        if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(radius))
            return "Choose a finite position and station footprint.";
        if (position.x == 0f && position.y == 0f)
            return "Choose a point away from the map origin so named teleport can find it.";
        if (Distance(position, ship) <= radius) return "Move the station and its approach outside the ship's current location.";
        foreach (MapArea area in areas)
        {
            if (Distance(position, area.Center) <= (double)radius + area.Radius)
                return $"Move the station and its approach outside the occupied area of {area.Name}.";
            if (area.RandomAngle <= 0f) continue;
            float angle = Mathf.Clamp(Mathf.Atan2(-position.x, position.y), -Mathf.PI * area.RandomAngle, Mathf.PI * area.RandomAngle);
            Vector2 nearestSpawn = SpawnPoint(Mathf.Abs(area.SpawnOrigin.z), angle);
            if (Distance(position, nearestSpawn) <= (double)radius + area.Radius)
                return $"Move the station and its approach outside the stock spawn area reserved for {area.Name}.";
        }
        return null;
    }

    internal static Vector2 SpawnPoint(float orbit, float radians) =>
        new Vector2(-Mathf.Sin(radians), Mathf.Cos(radians)) * orbit;

    internal static Vector2 Resolve(Vector2? fixedPoint, float autoRadius, int seed, string packId,
        string stationKey, float radius, Vector2 ship, IReadOnlyList<MapArea> areas)
    {
        double angle = StartingAngle(packId, stationKey, seed);
        Vector2 preferred = fixedPoint ?? Offset(Vector2.zero, autoRadius, angle);
        if (PlacementProblem(preferred, radius, ship, areas) == null) return preferred;

        // Search nearby points first, then use an orbit beyond every known obstacle.
        double step = Math.Max(100d, radius);
        for (int ring = 1; ring <= 12; ring++)
        {
            for (int spoke = 0; spoke < 16; spoke++)
            {
                Vector2 candidate = Offset(preferred, step * ring, angle + spoke * Math.PI / 8d);
                if (PlacementProblem(candidate, radius, ship, areas) == null) return candidate;
            }
        }

        double outer = Distance(ship, Vector2.zero);
        foreach (MapArea area in areas)
        {
            outer = Math.Max(outer, Distance(area.Center, Vector2.zero) + area.Radius);
            if (area.RandomAngle > 0f) outer = Math.Max(outer, Math.Abs((double)area.SpawnOrigin.z) + area.Radius);
        }
        Vector2 fallback = Offset(Vector2.zero, (outer + radius + 100d) * 1.01d, angle);
        if (PlacementProblem(fallback, radius, ship, areas) == null) return fallback;
        throw new InvalidOperationException("Could not find a finite unoccupied position for the station.");
    }

    private static double StartingAngle(string packId, string stationKey, int seed)
    {
        // Keep the sequence stable across processes and runtimes.
        uint hash = unchecked(2166136261u ^ (uint)seed);
        foreach (char c in packId)
            hash = unchecked((hash ^ char.ToUpperInvariant(c)) * 16777619u);
        hash = unchecked((hash ^ '\0') * 16777619u);
        foreach (char c in stationKey)
            hash = unchecked((hash ^ char.ToUpperInvariant(c)) * 16777619u);
        return hash * (2d * Math.PI / 4294967296d);
    }

    private static Vector2 Offset(Vector2 center, double distance, double angle) =>
        new((float)(center.x + Math.Cos(angle) * distance), (float)(center.y + Math.Sin(angle) * distance));

    private static double Distance(Vector2 a, Vector2 b)
    {
        double x = (double)a.x - b.x;
        double y = (double)a.y - b.y;
        return Math.Sqrt(x * x + y * y);
    }
}
