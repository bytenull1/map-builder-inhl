using System;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class DraftRoomHistoryTests
{
    [Fact]
    public void RoomClaimIsOneEditAndKeepsUnrelatedOwnership()
    {
        var draft = new StationDraft("0.9.0.2");
        Bounds bounds = new(Vector3.zero, Vector3.one * 4);
        var existing = draft.AddRoom("Existing", bounds);
        var owned = draft.Place("shipyard.floor.block", Pose.identity, Vector3.one, existing.Id);
        var dock = draft.Place(StockCatalog.DockId, Pose.identity, Vector3.one, existing.Id, shared: true);
        Assert.True(dock.Shared);
        Assert.Null(dock.RoomId);
        StationModule first = new(Guid.NewGuid(), "shipyard.floor.block", Pose.identity, Vector3.one, null, false);
        StationModule second = first with { Id = Guid.NewGuid(), Pose = new Pose(Vector3.right * 3f, Quaternion.identity) };
        draft.PlaceStroke([first, second]);
        int version = draft.Version;

        var room = draft.AddRoom("New room", bounds, claimUnassigned: true);

        Assert.Equal(version + 1, draft.Version);
        Assert.Equal(room.Id, draft.Modules[first.Id].RoomId);
        Assert.Equal(second, draft.Modules[second.Id]);
        Assert.Equal(owned, draft.Modules[owned.Id]);
        Assert.Equal(dock, draft.Modules[dock.Id]);

        draft.Undo();
        Assert.False(draft.Rooms.ContainsKey(room.Id));
        Assert.Equal(first, draft.Modules[first.Id]);

        draft.Redo();
        Assert.Equal(room.Id, draft.Modules[first.Id].RoomId);
    }

    [Fact]
    public void RoomBoundsAndNameRoundTripThroughHistory()
    {
        var draft = new StationDraft("0.9.0.1");
        var room = draft.AddRoom("Workshop", new Bounds(Vector3.zero, Vector3.one));
        var saved = draft.State;
        var editedBounds = new Bounds(Vector3.one, new Vector3(4, 2, 4));
        var editedRoom = new StationRoom(room.Id, "Machine shop", editedBounds);

        draft.SetRoom(room.Id, "Machine shop", editedBounds);
        var edited = draft.State;
        Assert.Equal(editedRoom, draft.Rooms[room.Id]);

        draft.Undo();
        Assert.Equal(saved, draft.State);
        Assert.Equal(room, draft.Rooms[room.Id]);

        draft.Redo();
        Assert.Equal(edited, draft.State);
        Assert.Equal(editedRoom, draft.Rooms[room.Id]);
    }

    [Fact]
    public void SettingIdenticalRoomBoundsAndNameDoesNotChangeHistory()
    {
        var draft = new StationDraft("0.9.0.1");
        var room = draft.AddRoom("Workshop", new Bounds(Vector3.zero, Vector3.one));
        int version = draft.Version;

        draft.SetRoom(room.Id, room.Name, room.Bounds);

        Assert.Equal(version, draft.Version);
    }

    [Fact]
    public void UndoRestoresTheDeletedRoomAndItsRelationships()
    {
        var draft = new StationDraft("0.9.0.1");
        var bounds = new Bounds(Vector3.one, new Vector3(2, 3, 4));
        var back = draft.AddRoom("Workshop", bounds);
        var front = draft.AddRoom("Stores", bounds);
        var other = draft.AddRoom("Utility", bounds);
        var member = draft.Place("shipyard.floor.block", Pose.identity, Vector3.one, back.Id);
        var neighbor = draft.Place("shipyard.wall.block", Pose.identity, Vector3.one, other.Id);
        var door = draft.Place(StockCatalog.DoorFrameId, Pose.identity, Vector3.one, front.Id);
        var reversed = draft.Duplicate(door);
        Assert.True(draft.SetLink(door.Id, back.Id, front.Id));
        Assert.True(draft.SetLink(reversed.Id, other.Id, back.Id));
        var saved = draft.State;
        var beforeDeletion = draft.Version;

        draft.DeleteRoom(back.Id);
        Assert.Equal(beforeDeletion + 1, draft.Version);
        Assert.False(draft.Rooms.ContainsKey(back.Id));
        Assert.Null(draft.Modules[member.Id].RoomId);
        Assert.Equal(neighbor, draft.Modules[neighbor.Id]);
        Assert.Empty(draft.Links);
        Assert.True(draft.Modules[door.Id].Shared);
        Assert.Null(draft.Modules[door.Id].RoomId);

        draft.Undo();
        Assert.Equal(beforeDeletion + 2, draft.Version);
        Assert.Equal(saved, draft.State);
        Assert.Equal(back, draft.Rooms[back.Id]);
        Assert.Equal(member, draft.Modules[member.Id]);
        Assert.Equal(new DoorwayLink(door.Id, back.Id, front.Id), draft.Links[door.Id]);
        Assert.Equal(new DoorwayLink(reversed.Id, other.Id, back.Id), draft.Links[reversed.Id]);

        draft.Redo();
        Assert.Equal(beforeDeletion + 3, draft.Version);
        Assert.Empty(draft.Links);
        Assert.False(draft.Rooms.ContainsKey(back.Id));
        Assert.Null(draft.Modules[member.Id].RoomId);

        draft.Undo();
        Assert.Equal(saved, draft.State);
        Assert.Equal(member, draft.Modules[member.Id]);
    }

    [Fact]
    public void UndoRestoresResizedRoomDetectionBoxes()
    {
        Bounds[] boxes = [
            new Bounds(Vector3.left * 2f, Vector3.one),
            new Bounds(Vector3.right * 2f, Vector3.one)
        ];
        Guid roomId = Guid.NewGuid();
        Guid exteriorId = Guid.NewGuid();
        Bounds overall = new(Vector3.zero, new Vector3(5f, 1f, 1f));
        var draft = new StationDraft(Guid.NewGuid(), "Original rooms", "0.9.0.5", StationGrid.Default,
            Pose.identity, new()
            {
                [roomId] = new StationRoom(roomId, "Hall", overall, boxes),
                [exteriorId] = new StationRoom(exteriorId, "Backyard", new Bounds(Vector3.zero, Vector3.one), [])
            }, [], []);

        StationRoom room = draft.Rooms[roomId];
        var shifted = new Bounds(Vector3.up, overall.size * 2f);
        draft.SetRoom(roomId, "Expanded", shifted);
        Assert.Equal(Vector3.left * 4f + Vector3.up, draft.Rooms[roomId].DetectionBoxes![0].center);
        Assert.Equal(Vector3.one * 2f, draft.Rooms[roomId].DetectionBoxes![0].size);

        draft.Undo();
        Assert.Same(room, draft.Rooms[roomId]);
    }
}
