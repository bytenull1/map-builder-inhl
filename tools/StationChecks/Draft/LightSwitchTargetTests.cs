using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class LightSwitchTargetTests
{
    private readonly StationDraft draft = new("0.9.0.5");
    private readonly StationRoom hall;
    private readonly StationRoom lab;
    private readonly StationModule toggle;

    public LightSwitchTargetTests()
    {
        hall = draft.AddRoom("Hall", new Bounds(Vector3.zero, Vector3.one * 4f));
        lab = draft.AddRoom("Lab", new Bounds(Vector3.right * 10f, Vector3.one * 4f));
        toggle = draft.Place(StockCatalog.LightSwitchId, Pose.identity, Vector3.one, hall.Id);
    }

    [Fact]
    public void TargetingTheSwitchOwnRoomClearsTheOverrideUntilUndo()
    {
        draft.SetControlsRoom(toggle.Id, lab.Id);
        Assert.Equal(lab.Id, draft.Modules[toggle.Id].ControlsRoomId);

        draft.SetControlsRoom(toggle.Id, hall.Id);
        Assert.Null(draft.Modules[toggle.Id].ControlsRoomId);

        draft.Undo();
        Assert.Equal(lab.Id, draft.Modules[toggle.Id].ControlsRoomId);
    }

    [Fact]
    public void DeletingTheTargetRoomClearsTheOverrideUntilUndo()
    {
        draft.SetControlsRoom(toggle.Id, lab.Id);

        draft.DeleteRoom(lab.Id);
        Assert.Null(draft.Modules[toggle.Id].ControlsRoomId);
        Assert.Equal(hall.Id, draft.Modules[toggle.Id].RoomId);

        draft.Undo();
        Assert.Equal(lab.Id, draft.Modules[toggle.Id].ControlsRoomId);
    }

    [Fact]
    public void DeletingTheOwnerRoomKeepsTheRemoteTarget()
    {
        draft.SetControlsRoom(toggle.Id, lab.Id);

        draft.DeleteRoom(hall.Id);

        Assert.Null(draft.Modules[toggle.Id].RoomId);
        Assert.Equal(lab.Id, draft.Modules[toggle.Id].ControlsRoomId);
    }

    [Fact]
    public void NonSwitchCannotTargetARoom()
    {
        var chair = draft.Place("stock.furniture.chair", Pose.identity, Vector3.one, hall.Id);

        draft.SetControlsRoom(chair.Id, lab.Id);

        Assert.Null(draft.Modules[chair.Id].ControlsRoomId);
        var reloaded = StationFile.Read(StationFile.Record(draft, "Test"), StockCatalog.Read());
        Assert.Null(reloaded.Modules[chair.Id].ControlsRoomId);
    }

    [Fact]
    public void SwitchTargetRoundTrips()
    {
        draft.SetControlsRoom(toggle.Id, lab.Id);

        var reloaded = StationFile.Read(StationFile.Record(draft, "Test"), StockCatalog.Read());

        Assert.Equal(lab.Id, reloaded.Modules[toggle.Id].ControlsRoomId);
    }
}
