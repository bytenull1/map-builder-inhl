using System;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class KeypadTargetTests
{
    private readonly StationDraft draft = new("0.9.0.5");
    private readonly StationModule door;
    private readonly StationModule keypad;

    public KeypadTargetTests()
    {
        var hall = draft.AddRoom("Hall", new Bounds(Vector3.zero, Vector3.one * 4f));
        door = draft.Place(StockCatalog.DoorId, Pose.identity, Vector3.one, null, shared: true);
        keypad = draft.Place(StockCatalog.KeypadId, Pose.identity, Vector3.one, hall.Id);
    }

    [Fact]
    public void NonKeypadCannotTargetADoor()
    {
        var chair = draft.Place("stock.furniture.chair", Pose.identity, Vector3.one, keypad.RoomId);

        draft.SetKeypadTarget(chair.Id, door.Id, "9999");

        Assert.Null(draft.Modules[chair.Id].ControlsDoorId);
    }

    [Fact]
    public void KeypadTargetAndPinRoundTrip()
    {
        draft.SetKeypadTarget(keypad.Id, door.Id, "4815");
        Assert.Equal(door.Id, draft.Modules[keypad.Id].ControlsDoorId);
        Assert.Equal("4815", draft.Modules[keypad.Id].PinCode);

        var reloaded = StationFile.Read(StationFile.Record(draft, "Test"), StockCatalog.Read());

        Assert.Equal(door.Id, reloaded.Modules[keypad.Id].ControlsDoorId);
        Assert.Equal("4815", reloaded.Modules[keypad.Id].PinCode);
    }

    [Fact]
    public void DeletingTheTargetClearsTheKeypadUntilUndo()
    {
        draft.SetKeypadTarget(keypad.Id, door.Id, "4815");

        draft.DeleteModule(door.Id);
        Assert.Null(draft.Modules[keypad.Id].ControlsDoorId);
        Assert.Null(draft.Modules[keypad.Id].PinCode);

        draft.Undo();
        Assert.Equal(door.Id, draft.Modules[keypad.Id].ControlsDoorId);
        Assert.Equal("4815", draft.Modules[keypad.Id].PinCode);
    }

    [Fact]
    public void GroupDuplicateRetargetsCopiedKeypadAndRestoresIdsOnRedo()
    {
        var otherRoom = draft.AddRoom("Stores", default);
        Assert.True(draft.SetLink(door.Id, keypad.RoomId!.Value, otherRoom.Id));
        draft.SetKeypadTarget(keypad.Id, door.Id, "4815");
        StationModule[] copies = draft.DuplicateModules([draft.Modules[door.Id], draft.Modules[keypad.Id]]);
        var copyDoor = copies[0];
        var copyKeypad = copies[1];

        Assert.NotEqual(door.Id, copyDoor.Id);
        Assert.NotEqual(keypad.Id, copyKeypad.Id);
        Assert.Equal(door.Id, draft.Modules[keypad.Id].ControlsDoorId);
        Assert.Equal(copyDoor.Id, copyKeypad.ControlsDoorId);
        Assert.Equal(keypad.RoomId, copyKeypad.RoomId);
        Assert.Equal("4815", copyKeypad.PinCode);
        Assert.False(draft.Links.ContainsKey(copyDoor.Id));

        draft.Undo();
        Assert.False(draft.Modules.ContainsKey(copyDoor.Id));
        Assert.False(draft.Modules.ContainsKey(copyKeypad.Id));
        draft.Redo();
        Assert.Equal(copyDoor, draft.Modules[copyDoor.Id]);
        Assert.Equal(copyKeypad, draft.Modules[copyKeypad.Id]);
    }

    [Fact]
    public void GroupDeleteClearsOnlyRemainingKeypadsAndUndoRestoresAllReferences()
    {
        var otherRoom = draft.AddRoom("Stores", default);
        Assert.True(draft.SetLink(door.Id, keypad.RoomId!.Value, otherRoom.Id));
        var outside = draft.Place(StockCatalog.KeypadId, Pose.identity, Vector3.one, otherRoom.Id);
        draft.SetKeypadTarget(keypad.Id, door.Id, "4815");
        draft.SetKeypadTarget(outside.Id, door.Id, "4816");

        draft.DeleteModules([door.Id, keypad.Id]);
        Assert.Single(draft.Modules);
        Assert.Empty(draft.Links);
        Assert.Null(draft.Modules[outside.Id].ControlsDoorId);

        draft.Undo();
        Assert.Equal(door.Id, draft.Modules[keypad.Id].ControlsDoorId);
        Assert.Equal(door.Id, draft.Modules[outside.Id].ControlsDoorId);
        Assert.Equal("4816", draft.Modules[outside.Id].PinCode);
        Assert.Equal(otherRoom.Id, draft.Links[door.Id].FrontRoomId);
        draft.Redo();
        Assert.Single(draft.Modules);
        Assert.Empty(draft.Links);
    }

    [Fact]
    public void BlankPinUsesTheDefault()
    {
        draft.SetKeypadTarget(keypad.Id, door.Id, "   ");

        Assert.Equal(StockCatalog.DefaultPinCode, draft.Modules[keypad.Id].PinCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidDoorTargetLeavesHistoryUntouched(bool targetExists)
    {
        draft.SetKeypadTarget(keypad.Id, door.Id, "   ");
        int version = draft.Version;

        draft.SetKeypadTarget(keypad.Id, targetExists ? keypad.Id : Guid.NewGuid(), "1111");

        Assert.Equal(version, draft.Version);
        Assert.Equal(door.Id, draft.Modules[keypad.Id].ControlsDoorId);
    }

    [Fact]
    public void ClearingTheDoorTargetAlsoClearsThePin()
    {
        draft.SetKeypadTarget(keypad.Id, door.Id, "   ");

        draft.SetKeypadTarget(keypad.Id, null, "3333");

        Assert.Null(draft.Modules[keypad.Id].ControlsDoorId);
        Assert.Null(draft.Modules[keypad.Id].PinCode);
    }
}
