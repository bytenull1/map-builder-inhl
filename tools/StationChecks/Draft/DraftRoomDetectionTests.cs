using System;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class DraftRoomDetectionTests
{
    [Theory]
    [InlineData(0, -1)]
    [InlineData(0, 1)]
    [InlineData(1, -1)]
    [InlineData(1, 1)]
    [InlineData(2, -1)]
    [InlineData(2, 1)]
    public void RoomFacesAreIncludedInDetection(int axis, float side)
    {
        var draft = new StationDraft("0.9.0.5");
        var room = draft.AddRoom("Room", new Bounds(Vector3.zero, Vector3.one * 2f));
        Vector3 point = Vector3.zero;
        point[axis] = side;
        Assert.Equal(room, draft.UniqueRoomAt(point));
        point[axis] *= 1.01f;
        Assert.Null(draft.UniqueRoomAt(point));
    }

    [Fact]
    public void AddingRoomWithoutClaimKeepsExistingModuleUnassigned()
    {
        var draft = new StationDraft("0.9.0.5");
        var module = draft.Place("shipyard.floor.block", Pose.identity, Vector3.one, null);
        var room = draft.AddRoom("Room", new Bounds(Vector3.zero, Vector3.one * 2f));
        Assert.Equal(module, draft.Modules[module.Id]);
        draft.Assign(module.Id, room.Id, shared: false);
        Assert.Equal(room.Id, draft.Modules[module.Id].RoomId);
    }
}
