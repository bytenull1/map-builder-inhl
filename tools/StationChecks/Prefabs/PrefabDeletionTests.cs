using System;
using System.IO;
using System.Linq;
using MapBuilder;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;
using Xunit;

public sealed class PrefabDeletionTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void DeleteLocalPrefabRemovesFolderPhotosDescriptionRecoveryAndDetachesDraft()
    {
        var library = files.Open();
        string path = PrefabTestLibrary.InstallSample(library);
        string folder = Path.GetDirectoryName(path)!;
        File.WriteAllText(Path.Combine(folder, "description.md"), "Fallback description");
        string photos = Directory.CreateDirectory(Path.Combine(folder, "Photos")).FullName;
        File.WriteAllBytes(Path.Combine(photos, "01 Exterior.png"), [1, 2, 3]);
        var entry = library.OpenEntries().Single(candidate => candidate.WritablePath == path);
        StationDraft draft = entry.Read();
        library.Activate(draft, path, fromRecovery: false, source: entry);
        draft.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        Assert.Null(library.Snapshot());
        Assert.True(File.Exists(library.RecoveryPath));

        library.DeleteLocalPrefab(entry);

        Assert.False(Directory.Exists(folder));
        Assert.False(File.Exists(library.RecoveryPath));
        Assert.Null(library.CurrentPath);
        Assert.False(library.HasSavedPrefab);
        Assert.True(library.Dirty);
        Assert.Equal(draft.Id, library.Draft.Id);
        Assert.DoesNotContain(library.OpenEntries(), candidate => candidate.WritablePath == path);
    }

    [Fact]
    public void DeleteLegacyFlatPrefabRemovesCompanionPhotosDescriptionAndFolder()
    {
        var library = files.Open();
        string root = Directory.CreateDirectory(library.PrefabDirectory).FullName;
        StationDraft draft = library.NewDraft();
        draft.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        string path = Path.Combine(root, "Legacy" + StationFile.Extension);
        StationFile.Write(path, draft, "Legacy", replace: false, files.Catalog);
        string description = Path.Combine(root, "Legacy.description.md");
        File.WriteAllText(description, "Legacy description");
        string companion = Path.Combine(root, "Legacy.png");
        File.WriteAllBytes(companion, [1]);
        string folder = Directory.CreateDirectory(Path.Combine(root, "Legacy", "Photos")).FullName;
        string nested = Path.Combine(folder, "01 Exterior.png");
        File.WriteAllBytes(nested, [1]);
        var entry = library.OpenEntries().Single(candidate => candidate.WritablePath == path);

        library.DeleteLocalPrefab(entry);

        Assert.False(File.Exists(path));
        Assert.False(File.Exists(description));
        Assert.False(File.Exists(companion));
        Assert.False(File.Exists(nested));
        Assert.False(Directory.Exists(Path.Combine(root, "Legacy")));
    }

    [Fact]
    public void DeleteKeepsRecoverySnapshotForAnotherStation()
    {
        var library = files.Open();
        string firstPath = PrefabTestLibrary.InstallSample(library);
        var firstEntry = library.OpenEntries().Single(candidate => candidate.WritablePath == firstPath);
        library.Activate(firstEntry.Read(), firstPath, fromRecovery: false, source: firstEntry);
        library.Draft.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        Assert.Null(library.Snapshot());
        string recovery = File.ReadAllText(library.RecoveryPath);
        string secondPath = library.PathForName("Second station");
        StationDraft second = library.NewDraft();
        second.SetEntryPoint(new Pose(Vector3.up, Quaternion.identity));
        StationFile.Write(secondPath, second, "Second station", replace: false, files.Catalog);
        var secondEntry = library.OpenEntries().Single(candidate => candidate.WritablePath == secondPath);

        library.DeleteLocalPrefab(secondEntry);

        Assert.False(Directory.Exists(Path.GetDirectoryName(secondPath)));
        Assert.Equal(recovery, File.ReadAllText(library.RecoveryPath));
        Assert.True(library.HasSavedPrefab);
    }

    [Fact]
    public void DeleteCopyWithSameStationIdKeepsRecoveryForOriginalName()
    {
        var library = files.Open();
        string path = PrefabTestLibrary.InstallSample(library);
        var entry = library.OpenEntries().Single(candidate => candidate.WritablePath == path);
        StationDraft draft = entry.Read();
        library.Activate(draft, path, fromRecovery: false, source: entry);
        draft.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        Assert.Null(library.Snapshot());
        string recovery = File.ReadAllText(library.RecoveryPath);
        string copyPath = library.PathForName("Copy of station");
        StationFile.Write(copyPath, draft, "Copy of station", replace: false, files.Catalog);
        var copyEntry = library.OpenEntries().Single(candidate => candidate.WritablePath == copyPath);

        Assert.Equal(library.PrefabId(entry), library.PrefabId(copyEntry));
        library.DeleteLocalPrefab(copyEntry);

        Assert.Equal(recovery, File.ReadAllText(library.RecoveryPath));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void DeleteBlocksInstalledZipEntryUntilUninstalled()
    {
        using var author = new PrefabTestLibrary();
        var receiver = files.Open();
        StationDraft draft = author.Open().NewDraft();
        draft.SetEntryPoint(new Pose(Vector3.right, Quaternion.identity));
        string zip = Path.Combine(author.DirectoryPath, "Station.zip");
        author.Open().Packages.Export(zip, draft, null);
        using (var stream = File.OpenRead(zip)) receiver.Packages.Install(stream, draft.Id);
        var entry = receiver.OpenEntries().Single(candidate => candidate.PackageId == draft.Id);

        Assert.Throws<InvalidDataException>(() => receiver.DeleteLocalPrefab(entry));
        Assert.Equal(draft.Id, Assert.Single(receiver.Packages.Entries()).Id);

        receiver.UninstallPackage(draft.Id);
        Assert.Empty(receiver.Packages.Entries());
        Assert.False(receiver.Packages.IsInstalled(draft.Id));
    }

    [Fact]
    public void FindsActiveCampaignStationsUsingPrefabSnapshot()
    {
        Guid prefabId = Guid.NewGuid();
        var save = new SaveData("Prefab usage", default, default);
        CampaignStationRecords.ReadPlacements(save, new JObject
        {
            ["version"] = 1,
            ["stations"] = new JArray(new JObject
            {
                ["objectId"] = 1000010u,
                ["name"] = "Depot",
                ["atmosphereId"] = 1000011u,
                ["rooms"] = new JObject { [Guid.NewGuid().ToString("D")] = 1000012u },
                ["prefab"] = new JObject { ["stationId"] = prefabId.ToString("D") }
            })
        });

        Assert.Equal(["Depot"], CampaignStationRecords.StationNamesUsingPrefab(save, prefabId));
        Assert.Empty(CampaignStationRecords.StationNamesUsingPrefab(save, Guid.NewGuid()));
    }

    public void Dispose() => files.Dispose();
}
