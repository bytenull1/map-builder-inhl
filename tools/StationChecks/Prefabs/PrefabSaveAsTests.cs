using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabSaveAsTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void ReadKeepsAnUnknownAssetId()
    {
        var (library, path, moduleId) = WriteUnknownAsset();
        Assert.Equal("extension.missing", library.Read(path).Modules[moduleId].AssetId);
    }

    [Fact]
    public void SaveAsKeepsAnUnknownAssetId()
    {
        var (library, path, moduleId) = WriteUnknownAsset();
        library.Activate(library.Read(path), path, fromRecovery: false);
        string destination = library.PathForName("Unknown asset copy");
        library.Save(destination, "Unknown asset copy", replace: false);

        Assert.Equal("extension.missing", library.Read(destination).Modules[moduleId].AssetId);
    }

    private (StationLibrary Library, string Path, Guid ModuleId) WriteUnknownAsset()
    {
        var (library, path, json) = files.SampleJson();
        var unknown = ((JArray)json["modules"]!).First(module => (string?)module["assetId"] == "shipyard.floor.block");
        unknown["assetId"] = "extension.missing";
        File.WriteAllText(path, json.ToString());
        return (library, path, (Guid)unknown["id"]!);
    }

    [Fact]
    public void SaveAsKeepsTheSourceFileInTheLibrary()
    {
        var library = files.Open();
        string path = PrefabTestLibrary.InstallSample(library);
        library.Activate(library.Read(path), path, fromRecovery: false);
        string destination = library.PathForName("Renamed station");
        library.Save(destination, "Renamed station", replace: false);

        Assert.Equal(new[] { destination, path }, library.Prefabs());
    }

    [Fact]
    public void SaveAsPreservesStationData()
    {
        var library = files.Open();
        string path = PrefabTestLibrary.InstallSample(library);
        var draft = library.Read(path);
        Guid floorId = draft.Modules.Values.First(module => module.AssetId == "shipyard.floor.block").Id;
        draft.Grid = new StationGrid(PlacementMode.Surface, 15f, 0.625f);
        var pose = new Pose(new Vector3(-2, 3, 6), new Quaternion(0, 1, 0, 0));
        draft.SetEntryPoint(pose);
        draft.SetPose(floorId, pose);
        library.Activate(draft, path, fromRecovery: false);
        var copyPath = library.PathForName("Renamed station");
        library.Save(copyPath, "Renamed station", replace: false);
        var reopened = library.Read(copyPath);
        Assert.Equal(draft.Id, reopened.Id);
        Assert.Equal("Renamed station", reopened.Name);
        Assert.Equal("0.9.0.1", reopened.SourceBuild);
        Assert.Equal(draft.Grid, reopened.Grid);
        Assert.Equal(pose, reopened.EntryPoint);
        Assert.Equal(draft.Modules.Values.OrderBy(x => x.Id), reopened.Modules.Values.OrderBy(x => x.Id));
        Assert.Equal(draft.Rooms.Values.OrderBy(x => x.Id), reopened.Rooms.Values.OrderBy(x => x.Id));
        Assert.Equal(Assert.Single(draft.Links), Assert.Single(reopened.Links));
    }

    [Fact]
    public void ScaledModulesRoundTripThroughPrefabFiles()
    {
        var library = files.Open();
        var draft = library.NewDraft();
        var customScale = new Vector3(1.75f, 0.5f, 2.25f);
        var module = draft.Place("stock.prop.wire", new Pose(new Vector3(1f, 2f, 3f), Quaternion.identity),
            customScale, null, shared: true);
        library.Activate(draft, null, fromRecovery: false);
        string path = library.PathForName("Scaled station");
        library.Save(path, "Scaled station", replace: false);
        var reopened = library.Read(path);
        Assert.Equal(customScale, reopened.Modules[module.Id].Scale);
    }

    public void Dispose() => files.Dispose();
}
