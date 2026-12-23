using System.Collections.Generic;
using BepInEx.Logging;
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
    internal CampaignPlacementRecord? Placement { get; set; }
    internal (System.Guid Id, string Asset, GameObject? Module, Gate? Door, bool Linked)[] Modules { get; set; } = [];
    internal ManualLogSource? Log { get; set; }
    internal Room? ExteriorSpace { get; set; }
    internal HashSet<Room> AsteroidRooms { get; } = [];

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
            LogState("dock");
        });
        Docker.OnUndock.AddListener(_ =>
        {
            // Close immediately before SpaceObject deactivates contentParent for Optimized/LOD.
            Docker.Door.CloseInstantly();
            Docker.Door.Lock();
            foreach (Room room in Rooms) room.SetContentEnabled(true);
            LogState("undock");
        });
        OnOptimizationLevelChanged.AddListener(level =>
        {
            LogState(level.ToString());
            if (level == OptimizationLevel.Loaded && !Docker.IsDocked)
            {
                Docker.Door.CloseInstantly();
                Docker.Door.Lock();
            }
        });
    }

    public override void DockRefresh() { }

    public override void ApplyData()
    {
        base.ApplyData();
        LogState("ApplyData");
    }

    private void LogState(string source)
    {
        if (Log == null) return;
        Log.LogDebug($"[campaign] '{name}' {source}: level={(Optimized ? DockedLevel() : OptimizationLevel.Loaded)} " +
            $"content={ContentParent != null && ContentParent.activeSelf} " +
            $"optimized={optimizedParent != null && optimizedParent.activeSelf} " +
            $"lod={LODParent != null && LODParent.activeSelf} docked={Docker != null && Docker.IsDocked}");

        OptimizationLevel DockedLevel()
        {
            if (LODParent != null && LODParent.activeSelf) return OptimizationLevel.LOD;
            if (optimizedParent != null && optimizedParent.activeSelf) return OptimizationLevel.Optimized;
            return OptimizationLevel.Loaded;
        }
    }

    private void LateUpdate()
    {
        if (!stageRooms || Optimized || !Docker.IsDocked || SceneLoader.Instance.initializationStage) return;
        stageRooms = false;
        // Dock initialization skips the normal room setup. Keep the entry, occupied rooms,
        // and rooms without a transition trigger reachable after either docking path.
        // Stock restores the rooms enabled when the exit airlock fired. A docked save loaded
        // from outside therefore keeps the whole station interior visible when culling is off.
        bool outsideView = !StationInteriors.CullInteriors && HasPlayerOutsideStation();
        foreach (Room room in Rooms)
        {
            bool load = outsideView || room == entry || !cullableRooms.Contains(room);
            if (!load)
            {
                foreach (Player player in Players.All)
                {
                    if (player == null || (player.CurrentRoom != room && !room.Contains(player.transform.position))) continue;
                    load = true;
                    break;
                }
                if (!load && ExteriorSpace != null && AsteroidRooms.Contains(room))
                {
                    foreach (Player player in Players.All)
                    {
                        if (player == null || player.CurrentRoom != ExteriorSpace) continue;
                        load = true;
                        break;
                    }
                }
            }
            if (room.ContentEnabled != load) room.SetContentEnabled(load);
        }
        if (Log != null)
        {
            var states = new List<string>(Rooms.Count);
            foreach (Room room in Rooms) states.Add(room.name + "=" + room.ContentEnabled);
            Log.LogDebug($"[campaign] '{name}' staged rooms: {string.Join(", ", states)}");
        }
    }

    private bool HasPlayerOutsideStation()
    {
        foreach (Player player in Players.All)
        {
            if (player == null) continue;
            Room room = player.CurrentRoom;
            if (room != null && (room == ExteriorSpace || AsteroidRooms.Contains(room))) return true;
        }
        return false;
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
