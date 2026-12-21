using System.Collections.Generic;
using Space;
using Space.Enums;
using UnityEngine;

namespace MapBuilder;

/// <summary>Connects the native docker to the authored cabin and records player room transitions.</summary>
internal sealed class CampaignStation : SpaceStation
{
    private Room? entry;
    private HashSet<Room> cullableRooms = [];
    private bool stageRooms;

    internal GeneratedMeshes ShellMeshes { get; } = new();

    internal void Prepare(Room entryRoom, HashSet<Room> roomsWithTransitions)
    {
        entry = entryRoom;
        cullableRooms = roomsWithTransitions;
        // The stock Docker opens the hatch on dock and closes it on undock.
        Docker.Door.Lock();
        Docker.OnDocked.AddListener(_ =>
        {
            Docker.Door.Unlock();
            stageRooms = true;
        });
        Docker.OnUndock.AddListener(_ =>
        {
            // Close immediately before SpaceObject deactivates contentParent for Optimized/LOD.
            Docker.Door.CloseInstantly();
            Docker.Door.Lock();
            foreach (Room room in Rooms) room.SetContentEnabled(true);
        });
        OnOptimizationLevelChanged.AddListener(level =>
        {
            if (level == OptimizationLevel.Loaded && !Docker.IsDocked)
            {
                Docker.Door.CloseInstantly();
                Docker.Door.Lock();
            }
        });
    }

    public override void DockRefresh() { }

    private void LateUpdate()
    {
        if (!stageRooms || Optimized || !Docker.IsDocked || SceneLoader.Instance.initializationStage) return;
        stageRooms = false;
        // Dock initialization skips the normal room setup. Keep the entry, occupied rooms,
        // and rooms without a transition trigger reachable after either docking path.
        foreach (Room room in Rooms)
        {
            bool load = room == entry || !cullableRooms.Contains(room);
            if (!load)
            {
                foreach (Player player in Players.All)
                {
                    if (player == null || (player.CurrentRoom != room && !room.Contains(player.transform.position))) continue;
                    load = true;
                    break;
                }
            }
            if (room.ContentEnabled != load) room.SetContentEnabled(load);
        }
    }

    private new void OnDestroy()
    {
        try { base.OnDestroy(); }
        finally { ShellMeshes.Release(); }
    }

    private void FixedUpdate()
    {
        if (Optimized) return;
        SpaceShip ship = Docker.DockedShip;
        if (ship == null || entry == null || !Docker.Door.Opened) return;
        Room shipAirlock = ship.Airlock.GetComponent<Room>();
        foreach (Player player in Players.All)
        {
            Vector3 position = player.transform.position;
            Room? room = null;
            foreach (Room candidate in Rooms)
            {
                if (!candidate.Contains(position)) continue;
                room = candidate;
                if (candidate == player.CurrentRoom) break;
            }
            if (room == null)
            {
                Vector3 collar = Docker.transform.InverseTransformPoint(position);
                if (Mathf.Abs(collar.x) < 0.6f && collar.y is >= -0.05f and < 1.5f &&
                    collar.z is >= -StockCatalog.DockInsideOffset and < StockCatalog.DockOutsideOffset)
                    room = entry;
                else if (shipAirlock != null && shipAirlock.Contains(position)) room = shipAirlock;
            }
            if (room == null) continue;
            if (room != player.CurrentRoom)
            {
                room.SetContentEnabled(true);
                player.SetCurrentRoom(room);
            }
            if (room == shipAirlock)
            {
                if (player.CurrentEnvironment != ship.Environment) Docker.OnExit(player);
            }
            else if (player.CurrentEnvironment != Environment) Docker.OnEnter(player);
        }
    }
}
