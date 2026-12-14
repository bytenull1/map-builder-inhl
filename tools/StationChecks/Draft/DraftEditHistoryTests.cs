using System;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class DraftEditHistoryTests
{
    [Fact]
    public void EmptyHistoryIgnoresUndoAndRedo()
    {
        var draft = new StationDraft("0.9.0.1");
        Assert.False(draft.CanUndo);
        Assert.False(draft.CanRedo);

        draft.Undo();
        draft.Redo();

        Assert.Equal(0, draft.Version);
    }

    [Fact]
    public void EmptyPlacementStrokeDoesNotChangeHistory()
    {
        var draft = new StationDraft("0.9.0.2");
        var before = draft.State;

        draft.PlaceStroke([]);

        Assert.Equal(before, draft.State);
    }

    [Fact]
    public void OneUndoRemovesTheStrokeAndRedoRestoresItsModuleRecords()
    {
        var draft = new StationDraft("0.9.0.2");
        StationModule first = new(Guid.NewGuid(), "shipyard.floor.block", Pose.identity, Vector3.one, null, false);
        StationModule second = first with { Id = Guid.NewGuid(), Pose = new Pose(Vector3.right * 3f, Quaternion.identity) };
        var before = draft.State;
        draft.PlaceStroke([first, second]);

        draft.Undo();
        Assert.Equal(before, draft.State);
        Assert.False(draft.Modules.ContainsKey(first.Id));
        Assert.False(draft.Modules.ContainsKey(second.Id));

        draft.Redo();
        Assert.Equal(first, draft.Modules[first.Id]);
        Assert.Equal(second, draft.Modules[second.Id]);
    }

    [Fact]
    public void DuplicateKeepsTheModuleRecordUnderANewId()
    {
        var draft = new StationDraft("0.9.0.1");
        var room = draft.AddRoom("Workshop", new Bounds(Vector3.one, new Vector3(2, 3, 4)));
        var door = draft.Place(StockCatalog.DoorFrameId, Pose.identity, Vector3.one, room.Id);

        var copy = draft.Duplicate(door);

        Assert.NotEqual(door.Id, copy.Id);
        Assert.Equal(door, copy with { Id = door.Id });
    }

    [Fact]
    public void NewEntryEditReplacesTheRedoBranch()
    {
        var draft = new StationDraft("0.9.0.1");
        var room = draft.AddRoom("Workshop", new Bounds(Vector3.one, new Vector3(2, 3, 4)));
        var saved = draft.State;
        draft.DeleteRoom(room.Id);
        draft.Undo();
        var entry = new Pose(new Vector3(1, 2, 3), Quaternion.identity);

        draft.SetEntryPoint(entry);

        Assert.False(draft.CanRedo);
        Assert.Equal(entry, draft.EntryPoint);
        draft.Undo();
        Assert.Equal(Pose.identity, draft.EntryPoint);
        Assert.Equal(saved, draft.State);
        draft.Redo();
        Assert.Equal(entry, draft.EntryPoint);
    }

    [Fact]
    public void ModulePoseRoundTripsThroughHistory()
    {
        var draft = new StationDraft("0.9.0.1");
        var module = draft.Place("shipyard.floor.block", Pose.identity, Vector3.one, null);
        var saved = draft.State;
        var pose = new Pose(Vector3.one, Quaternion.identity);

        draft.SetPose(module.Id, pose);
        var edited = draft.State;
        Assert.Equal(pose, draft.Modules[module.Id].Pose);

        draft.Undo();
        Assert.Equal(saved, draft.State);
        Assert.Equal(module, draft.Modules[module.Id]);

        draft.Redo();
        Assert.Equal(edited, draft.State);
        Assert.Equal(pose, draft.Modules[module.Id].Pose);
    }

    [Fact]
    public void SharedOwnershipRoundTripsThroughHistory()
    {
        var draft = new StationDraft("0.9.0.1");
        var room = draft.AddRoom("Workshop", new Bounds(Vector3.zero, Vector3.one));
        var module = draft.Place("shipyard.floor.block", Pose.identity, Vector3.one, room.Id);
        var saved = draft.State;
        var shared = module with { Shared = true, RoomId = null };

        draft.Assign(module.Id, room.Id, true);
        var edited = draft.State;
        Assert.Equal(shared, draft.Modules[module.Id]);

        draft.Undo();
        Assert.Equal(saved, draft.State);
        Assert.Equal(module, draft.Modules[module.Id]);

        draft.Redo();
        Assert.Equal(edited, draft.State);
        Assert.Equal(shared, draft.Modules[module.Id]);
    }

    [Fact]
    public void SettingAnIdenticalModulePoseDoesNotChangeHistory()
    {
        var draft = new StationDraft("0.9.0.1");
        var module = draft.Place("shipyard.floor.block", Pose.identity, Vector3.one, null, shared: true);
        int version = draft.Version;

        draft.SetPose(module.Id, module.Pose);

        Assert.Equal(version, draft.Version);
    }

    [Fact]
    public void ReassigningASharedModuleAsSharedDoesNotChangeHistory()
    {
        var draft = new StationDraft("0.9.0.1");
        var module = draft.Place("shipyard.floor.block", Pose.identity, Vector3.one, null, shared: true);
        int version = draft.Version;

        draft.Assign(module.Id, null, shared: true);

        Assert.Equal(version, draft.Version);
    }
}
