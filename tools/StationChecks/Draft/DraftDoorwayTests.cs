using System;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class DraftDoorwayTests
{
    [Theory]
    [InlineData(StockCatalog.DoorFrameId)]
    [InlineData(StockCatalog.DoorId)]
    public void InvalidDoorwayEditsLeaveHistoryUnchanged(string assetId)
    {
        var (draft, first, second, frame) = DraftWithDoor(assetId);
        var wall = draft.Place("shipyard.wall.block", Pose.identity, Vector3.one, first.Id);
        int version = draft.Version;
        draft.RemoveLink(frame.Id);
        Assert.False(draft.SetLink(frame.Id, first.Id, first.Id));
        Assert.False(draft.SetLink(frame.Id, first.Id, Guid.Empty));
        Assert.False(draft.SetLink(frame.Id, Guid.Empty, second.Id));
        Assert.False(draft.SetLink(Guid.Empty, first.Id, second.Id));
        Assert.False(draft.SetLink(wall.Id, first.Id, second.Id));
        draft.Assign(wall.Id, Guid.Empty, false);
        Assert.Equal(version, draft.Version);
    }

    [Theory]
    [InlineData(StockCatalog.DoorFrameId)]
    [InlineData(StockCatalog.DoorId)]
    public void LinkedDoorwayIsSharedAndRelinkingIsANoOp(string assetId)
    {
        var (draft, first, second, frame) = DraftWithDoor(assetId);
        int version = draft.Version;
        Assert.True(draft.SetLink(frame.Id, first.Id, second.Id));
        Assert.Null(draft.Modules[frame.Id].RoomId);
        Assert.True(draft.Modules[frame.Id].Shared);
        draft.Assign(frame.Id, second.Id, false);
        Assert.True(draft.SetLink(frame.Id, first.Id, second.Id));
        Assert.Equal(version + 1, draft.Version);
    }

    [Theory]
    [InlineData(StockCatalog.DoorFrameId)]
    [InlineData(StockCatalog.DoorId)]
    public void UndoRestoresThePreviousDoorwayRelationship(string assetId)
    {
        var (draft, first, second, frame) = DraftWithDoor(assetId);
        Assert.True(draft.SetLink(frame.Id, first.Id, second.Id));
        Assert.True(draft.SetLink(frame.Id, second.Id, first.Id));
        draft.Undo();
        var originalLink = new DoorwayLink(frame.Id, first.Id, second.Id);
        Assert.Equal(originalLink, draft.Links[frame.Id]);
        draft.Undo();
        Assert.Empty(draft.Links);
        Assert.Equal(frame, draft.Modules[frame.Id]);
        draft.Redo();
        Assert.Equal(originalLink, draft.Links[frame.Id]);
    }

    [Theory]
    [InlineData(StockCatalog.DoorFrameId)]
    [InlineData(StockCatalog.DoorId)]
    public void UndoRestoresADeletedDoorwayAndItsLink(string assetId)
    {
        var (draft, first, second, frame) = DraftWithDoor(assetId);
        Assert.True(draft.SetLink(frame.Id, first.Id, second.Id));
        var originalLink = new DoorwayLink(frame.Id, first.Id, second.Id);
        draft.DeleteModule(frame.Id);
        Assert.False(draft.Modules.ContainsKey(frame.Id));
        Assert.Empty(draft.Links);
        draft.Undo();
        Assert.True(draft.Modules[frame.Id].Shared);
        Assert.Equal(originalLink, draft.Links[frame.Id]);
    }

    [Theory]
    [InlineData(StockCatalog.DoorFrameId)]
    [InlineData(StockCatalog.DoorId)]
    public void UndoRestoresAnExplicitlyRemovedLink(string assetId)
    {
        var (draft, first, second, frame) = DraftWithDoor(assetId);
        Assert.True(draft.SetLink(frame.Id, first.Id, second.Id));
        var originalLink = new DoorwayLink(frame.Id, first.Id, second.Id);
        draft.RemoveLink(frame.Id);
        Assert.Empty(draft.Links);
        draft.Undo();
        Assert.Equal(originalLink, draft.Links[frame.Id]);
    }

    private static (StationDraft Draft, StationRoom Back, StationRoom Front, StationModule Door) DraftWithDoor(string assetId)
    {
        var draft = new StationDraft("0.9.0.1");
        var first = draft.AddRoom("First", default);
        var second = draft.AddRoom("Second", default);
        var frame = draft.Place(assetId, Pose.identity, Vector3.one, first.Id);
        return (draft, first, second, frame);
    }
}
