using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabRecoveryTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void RecoverySurvivesARejectedSave()
    {
        var library = files.Open();
        var target = library.PathForName("Workshop");
        library.Save(target, "Workshop", replace: false);
        var draft = library.Draft;
        var pose = new Pose(new Vector3(2, 0, 0), Quaternion.identity);
        draft.SetEntryPoint(pose);
        Assert.Null(library.Snapshot());
        Assert.Equal(pose, library.Read(library.RecoveryPath).EntryPoint);
        Assert.ThrowsAny<IOException>(() => library.Save(target, "Collision", replace: false));
        Assert.Equal(pose, library.Read(library.RecoveryPath).EntryPoint);
    }

    [Fact]
    public void NewTemplateCanBeRecoveredBeforeItsFirstEdit()
    {
        var library = files.Open();
        var draft = library.NewDraft();
        library.Activate(draft, null, fromRecovery: false, fromTemplate: true);
        Assert.True(library.Dirty);
        Assert.Null(library.CurrentPath);
        Assert.Null(library.Snapshot());
        Assert.Equal(draft.Id, library.Read(library.RecoveryPath).Id);
    }

    [Fact]
    public void SavingARecoveredDraftRemovesItsSnapshot()
    {
        var library = files.Open();
        library.Draft.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        Assert.Null(library.Snapshot());
        var reopened = files.Open();
        var draft = reopened.Read(reopened.RecoveryPath);
        reopened.Activate(draft, null, fromRecovery: true);
        Assert.True(reopened.Dirty);
        Assert.Null(reopened.CurrentPath);
        string target = reopened.PathForName("Recovered draft");

        reopened.Save(target, "Recovered draft", replace: false);

        Assert.False(reopened.Dirty);
        Assert.False(File.Exists(reopened.RecoveryPath));
        Assert.Equal(draft.EntryPoint, reopened.Read(target).EntryPoint);
    }

    [Fact]
    public void SavingATemplateRemovesItsRecoverySnapshot()
    {
        var library = files.Open();
        var draft = library.NewDraft();
        library.Activate(draft, null, fromRecovery: false, fromTemplate: true);
        Assert.Null(library.Snapshot());

        string target = library.PathForName("Template copy");
        library.Save(target, "Template copy", replace: false);
        Assert.False(library.Dirty);
        Assert.False(File.Exists(library.RecoveryPath));
        Assert.Equal(draft.Id, library.Read(target).Id);
    }

    [Fact]
    public void CleanDraftDoesNotCreateRecovery()
    {
        var library = files.Open();

        Assert.Null(library.Snapshot());

        Assert.False(File.Exists(library.RecoveryPath));
    }

    [Fact]
    public void RepeatingASnapshotWithoutEditsDoesNotRewriteIt()
    {
        var library = files.Open();
        library.Draft.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        Assert.Null(library.Snapshot());
        File.SetLastWriteTimeUtc(library.RecoveryPath, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        DateTime savedTime = File.GetLastWriteTimeUtc(library.RecoveryPath);

        Assert.Null(library.Snapshot());

        Assert.Equal(savedTime, File.GetLastWriteTimeUtc(library.RecoveryPath));
    }

    [Fact]
    public void NewEditUpdatesTheRecoverySnapshot()
    {
        var library = files.Open();
        library.Draft.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        Assert.Null(library.Snapshot());
        library.Draft.SetEntryPoint(new Pose(Vector3.up, Quaternion.identity));

        Assert.Null(library.Snapshot());

        Assert.Equal(library.Draft.EntryPoint, library.Read(library.RecoveryPath).EntryPoint);
    }

    [Fact]
    public void SavingAnotherDraftDoesNotRemoveTheFirstDraftRecovery()
    {
        var library = files.Open();
        Guid firstId = SnapshotFirstDraft(library);
        var second = NewDraftWithMatchingHistory(library);

        library.Activate(second, null, fromRecovery: false, fromTemplate: true);
        library.Save(library.PathForName("Other draft"), "Other draft", replace: false);

        Assert.Equal(firstId, library.Read(library.RecoveryPath).Id);
    }

    [Fact]
    public void SwitchingDraftsWithMatchingHistoryUpdatesRecoveryIdentity()
    {
        var library = files.Open();
        SnapshotFirstDraft(library);
        var second = NewDraftWithMatchingHistory(library);
        library.Activate(second, null, fromRecovery: false, fromTemplate: true);

        Assert.Null(library.Snapshot());

        Assert.Equal(second.Id, library.Read(library.RecoveryPath).Id);
    }

    private static Guid SnapshotFirstDraft(StationLibrary library)
    {
        StationDraft first = library.Draft;
        first.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        first.SetEntryPoint(new Pose(Vector3.up, Quaternion.identity));
        Assert.Null(library.Snapshot());
        return first.Id;
    }

    private static StationDraft NewDraftWithMatchingHistory(StationLibrary library)
    {
        var second = library.NewDraft();
        second.SetEntryPoint(new Pose(Vector3.forward, Quaternion.identity));
        second.SetEntryPoint(new Pose(Vector3.one, Quaternion.identity));
        Assert.Equal(library.Draft.State, second.State);
        return second;
    }

    [Fact]
    public void FailedSnapshotCanRetryWithoutAnotherEdit()
    {
        var library = files.Open();
        Directory.CreateDirectory(library.RecoveryPath);
        library.Draft.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        Assert.Contains("could not be written", library.Snapshot());
        Assert.True(library.Dirty);
        Assert.Empty(Directory.GetFiles(files.DirectoryPath, "*.tmp"));
        Directory.Delete(library.RecoveryPath);

        Assert.Null(library.Snapshot());
        Assert.Equal(library.Draft.EntryPoint, library.Read(library.RecoveryPath).EntryPoint);
    }

    public void Dispose() => files.Dispose();
}
