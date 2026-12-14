using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabExportTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void ExportIncludesUnsavedEdits()
    {
        var sender = files.Open();
        string savedPath = PrefabTestLibrary.InstallSample(sender);
        var draft = sender.Read(savedPath);
        sender.Activate(draft, savedPath, fromRecovery: false);
        var moved = new Pose(draft.EntryPoint.position + Vector3.right, draft.EntryPoint.rotation);
        draft.SetEntryPoint(moved);

        string exported = sender.ExportDraft(sender.DefaultExportPath());

        Assert.Equal(moved, sender.Read(exported).EntryPoint);
    }

    [Fact]
    public void ExportLeavesTheActiveSaveUntouched()
    {
        var sender = files.Open();
        string savedPath = PrefabTestLibrary.InstallSample(sender);
        var draft = sender.Read(savedPath);
        sender.Activate(draft, savedPath, fromRecovery: false);
        var moved = new Pose(draft.EntryPoint.position + Vector3.right, draft.EntryPoint.rotation);
        draft.SetEntryPoint(moved);

        sender.ExportDraft(sender.DefaultExportPath());

        Assert.NotEqual(moved, sender.Read(savedPath).EntryPoint);
        Assert.Equal(savedPath, sender.CurrentPath);
        Assert.True(sender.Dirty);
    }

    [Fact]
    public void DefaultExportPathUsesTheDraftName()
    {
        var library = files.Open();
        string savedPath = PrefabTestLibrary.InstallSample(library);
        library.Activate(library.Read(savedPath), savedPath, fromRecovery: false);

        Assert.Equal(Path.Combine(files.DirectoryPath, "Exports", "Workshop and Stores" + StationFile.Extension),
            library.DefaultExportPath());
    }

    [Fact]
    public void ExportRejectsExistingFile()
    {
        var library = files.Open();
        string exported = library.ExportDraft(library.DefaultExportPath());
        Assert.Contains("already exists", Assert.Throws<InvalidDataException>(() => library.ExportDraft(exported)).Message);
    }

    [Fact]
    public void ExportUsesStationIdWhenTheNameIsInvalid()
    {
        var library = files.Open();
        library.Draft.Name = "A/B";
        Assert.Equal(Path.Combine(files.DirectoryPath, "Exports", library.Draft.Id + StationFile.Extension),
            library.DefaultExportPath());
    }

    [Fact]
    public void ExportRejectsARelativeDestination()
    {
        var library = files.Open();
        Assert.Contains("full file path", Assert.Throws<InvalidDataException>(() => library.ExportDraft("relative.station.json")).Message);
    }

    [Fact]
    public void ExportRejectsAnInvalidExtension()
    {
        var library = files.Open();
        Assert.Contains("full file path", Assert.Throws<InvalidDataException>(() => library.ExportDraft(Path.Combine(files.DirectoryPath, "draft.json"))).Message);
    }

    [Fact]
    public void PrefabExportKeepsRoomGeometryAndOwnership()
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
        var module = draft.Place("shipyard.floor.block", new Pose(boxes[0].center, Quaternion.identity), Vector3.one, roomId);
        StationLibrary library = files.Open();
        library.Activate(draft, null, fromRecovery: false);
        StationDraft restored = library.Read(library.ExportDraft(library.DefaultExportPath()));

        Assert.Equal(roomId, restored.Modules[module.Id].RoomId);
        StationRoom room = restored.Rooms[roomId];
        Assert.Empty(restored.Rooms[exteriorId].DetectionBoxes!);
        Assert.Equal(overall, room.Bounds);
        Assert.Equal(boxes, room.DetectionBoxes);
    }

    [Fact]
    public void ExportedDetectionBoxesStillControlRoomMembership()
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
        var module = draft.Place("shipyard.floor.block", new Pose(boxes[0].center, Quaternion.identity), Vector3.one, roomId);
        StationLibrary library = files.Open();
        library.Activate(draft, null, fromRecovery: false);
        StationDraft restored = library.Read(library.ExportDraft(library.DefaultExportPath()));

        Assert.Equal(roomId, restored.UniqueRoomAt(boxes[0].center)?.Id);
        Assert.Null(restored.UniqueRoomAt(Vector3.zero));
    }

    public void Dispose() => files.Dispose();
}
