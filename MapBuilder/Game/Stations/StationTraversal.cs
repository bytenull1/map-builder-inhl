using System;
using System.Collections.Generic;
using System.Linq;
using Space;
using Space.Data;
using UnityEngine;
using static MapBuilder.StationAssembly;

namespace MapBuilder;

internal static class StationTraversal
{
    internal static (Room Room, Environment Atmosphere, HashSet<Room> AsteroidRooms)? WireEvaAirlocks(Transform root, IReadOnlyCollection<Room> rooms,
        Environment? stationAtmosphere, Func<(uint Room, uint Atmosphere)> nextIds, bool restoreExterior = false)
    {
        Airlock[] airlocks = root.GetComponentsInChildren<Airlock>(true);
        if (!restoreExterior && (airlocks.Length == 0 || rooms.Count == 0)) return null;
        var ids = nextIds();
        Room spaceRoom = CreateRoom(root, "Exterior space", new Bounds(new Vector3(0f, -1000f, 0f), Vector3.zero), ids.Room);
        // Campaign's native ID lookup inspects only the first savable component on each object.
        GameObject atmosphere = stationAtmosphere != null ? Child(spaceRoom.transform, "Atmosphere") : spaceRoom.gameObject;
        Environment spaceEnv = atmosphere.AddComponent<Environment>();
        spaceEnv.Data = new EnvironmentData(ids.Atmosphere) { Oxygen = 0, Temperature = 0 };
        var asteroidRooms = new HashSet<Room>();
        foreach (Airlock airlock in airlocks)
        {
            bool refinery = airlock.name == "AirlockRefinery";
            Vector3 nearProbe = airlock.transform.TransformPoint(new Vector3(0f, 0.5f, -1.5f));
            Vector3 collarProbe = airlock.transform.TransformPoint(new Vector3(0f, 0.5f, -2.75f));
            Room? inside = refinery ? rooms.FirstOrDefault(r => r.name == "FuelRefinery") : null;
            if (inside == null) inside = rooms.FirstOrDefault(r => r.Contains(nearProbe));
            if (inside == null) inside = rooms.FirstOrDefault(r => r.Contains(collarProbe));
            if (inside == null) inside = FindRoomAt(rooms, collarProbe);
            Environment insideEnv = stationAtmosphere != null ? stationAtmosphere
                : inside.TryGetComponent(out Environment roomEnv) ? roomEnv : spaceEnv;
            Room? backyard = airlock.name is "AirlockMain" or "AirlockRefinery"
                ? rooms.FirstOrDefault(r => r.name == "FuelBackyard") : null;
            // Stock EVA airlocks face the vacuum SpaceEnvironment room, not the asteroid yard.
            StationTraversalBindings.PrepareEvaAirlock(airlock, inside, insideEnv, spaceRoom, spaceEnv, refinery);
            if (backyard != null)
            {
                // Stock FuelStation enables the asteroid yard on EVA exit and hides it on EVA entry.
                Room asteroid = backyard;
                airlock.OnExit.AddListener(() => asteroid.SetContentEnabled(true));
                airlock.OnEnter.AddListener(() => asteroid.SetContentEnabled(false));
                asteroidRooms.Add(asteroid);
            }
            // Stock SpaceStation.OnStationExit enables every room when interiors are not culled.
            airlock.OnExit.AddListener(() =>
            {
                if (!StationInteriors.CullInteriors) StationInteriors.LoadAll(rooms);
            });
        }
        return (spaceRoom, spaceEnv, asteroidRooms);
    }

    internal static HashSet<Room> WireElevators(Transform root, IReadOnlyCollection<Room> rooms)
    {
        var connected = new HashSet<Room>();
        if (rooms.Count == 0) return connected;
        foreach (Elevator elevator in root.GetComponentsInChildren<Elevator>(true))
        {
            Transform parent = elevator.transform.parent != null ? elevator.transform.parent : elevator.transform;
            Transform? bottom = parent.Find("BottomElevatorPoint");
            Transform? upper = parent.Find("UpperElevatorPoint");
            Vector3 bottomPos = bottom != null ? bottom.position : elevator.transform.position;
            Vector3 upperPos = upper != null ? upper.position : bottomPos + Vector3.up * 6.25f;
            Room lowerRoom = FindRoomAt(rooms, bottomPos + Vector3.up * 0.5f);
            Room upperRoom = FindRoomAt(rooms, upperPos + Vector3.up * 0.5f);
            StationTraversalBindings.PrepareElevatorRooms(elevator, lowerRoom, upperRoom);
            connected.Add(lowerRoom);
            connected.Add(upperRoom);
            Room[] endpoints = [lowerRoom, upperRoom];
            elevator.OnEnd.AddListener(() =>
            {
                int arrived = elevator.CurrentPoint;
                for (int i = 0; i < endpoints.Length; i++)
                {
                    Room endpoint = endpoints[i];
                    if (i == arrived || endpoint == null) continue;
                    bool occupied = false;
                    foreach (Player player in Players.All)
                    {
                        if (player != null && (player.CurrentRoom == endpoint || endpoint.Contains(player.transform.position)))
                        {
                            occupied = true;
                            break;
                        }
                    }
                    if (!occupied) endpoint.SetContentEnabled(false);
                }
            });
        }
        return connected;
    }

    private static Room FindRoomAt(IReadOnlyCollection<Room> rooms, Vector3 worldPos)
    {
        Room? nearest = null;
        float best = float.PositiveInfinity;
        foreach (Room room in rooms)
        {
            if (room.Contains(worldPos)) return room;
            float dist = (room.transform.position - worldPos).sqrMagnitude;
            if (dist < best)
            {
                best = dist;
                nearest = room;
            }
        }
        if (nearest == null) throw new InvalidOperationException("No room found for station traversal.");
        return nearest;
    }
}
