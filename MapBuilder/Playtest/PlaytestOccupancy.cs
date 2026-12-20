using System;
using System.Collections.Generic;
using Space;
using UnityEngine;

namespace MapBuilder;

internal sealed class PlaytestOccupancy(GameObject root, Player pilot, PlaytestStationAssembly.Layout layout,
    Action<string> requestExit)
{
    private Room occupied = null!; // StageRooms runs before the player is moved.

    internal Room StageRooms(StationDraft draft, StationRoom entryRoom)
    {
        occupied = layout.ApproachRoom == null ? layout.Rooms[entryRoom.Id] : layout.ApproachRoom;
        var linkedRooms = new HashSet<Guid>();
        foreach (DoorwayLink link in draft.Links.Values)
        {
            linkedRooms.Add(link.BackRoomId);
            linkedRooms.Add(link.FrontRoomId);
        }
        foreach (var (id, room) in layout.Rooms)
        {
            if (room != occupied && !(layout.ApproachRoom != null && id == entryRoom.Id) &&
                (linkedRooms.Contains(id) || layout.ElevatorRooms.Contains(room)))
                room.SetContentEnabled(false);
        }
        return occupied;
    }

    internal bool IsExterior(Room room) => layout.ExteriorRooms.Contains(room);

    private Room? FindRoom(Vector3 position)
    {
        foreach (Room room in layout.Rooms.Values)
            if (room != null && room.Contains(position)) return room;
        return null;
    }

    internal void Update()
    {
        if (pilot == null || Players.Local != pilot)
        {
            requestExit("The campaign player changed.");
            return;
        }
        Vector3 position = pilot.transform.position;
        if (!layout.Limits.Contains(root.transform.InverseTransformPoint(position)))
        {
            requestExit("You left the test station.");
            return;
        }
        // The EVA airlock assigns the exterior environment before its hatch opens.
        // Let the airlock return the player to a pressurized room on re-entry.
        Room? current = pilot.CurrentRoom;
        if (current != null && IsExterior(current))
        {
            occupied = current;
            return;
        }
        Room? next = occupied != null && occupied.Contains(position) ? occupied :
            FindRoom(position);
        Room? approachRoom = layout.ApproachRoom;
        if (next == null && approachRoom != null && approachRoom.Contains(position)) next = approachRoom;
        if (next != null) AssignRoom(next);
    }

    internal void AssignRoom(Room room)
    {
        Environment atmosphere = room.GetComponent<Environment>();
        if (atmosphere == null)
        {
            requestExit("The test room lost its atmosphere.");
            return;
        }
        occupied = room;
        if (pilot.CurrentRoom != room) pilot.SetCurrentRoom(room);
        if (pilot.CurrentEnvironment != atmosphere) pilot.SetCurrentEnvironment(atmosphere);
    }
}
