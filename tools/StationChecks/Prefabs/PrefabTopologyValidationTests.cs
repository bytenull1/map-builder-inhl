using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabTopologyValidationTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void RejectsDuplicateModuleIds()
    {
        var (library, path, json) = files.SampleJson();
        var modules = (JArray)json["modules"]!;
        modules[1]["id"] = modules[0]["id"]!.DeepClone();
        File.WriteAllText(path, json.ToString());
        Assert.Contains("Duplicate ID", Assert.Throws<InvalidDataException>(() => library.Read(path)).Message);
    }

    [Fact]
    public void RoomIdCannotReuseTheStationId()
    {
        var (_, _, json) = files.SampleJson();
        json["rooms"]![0]!["id"] = json["stationId"]!.DeepClone();
        Assert.Contains("Duplicate ID", Assert.Throws<InvalidDataException>(() => StationFile.Read(json, files.Catalog)).Message);
    }

    [Fact]
    public void RejectsADoorwayLinkToTheSameRoomOnBothSides()
    {
        var (library, path, json) = files.SampleJson();
        var link = Assert.Single((JArray)json["doorwayLinks"]!);
        link["frontRoomId"] = link["backRoomId"]!.DeepClone();
        File.WriteAllText(path, json.ToString());
        Assert.Contains("two different rooms", Assert.Throws<InvalidDataException>(() => library.Read(path)).Message);
    }

    [Fact]
    public void StaticHatchCannotReplaceALinkedDoorway()
    {
        var (library, path, json) = files.SampleJson();
        var frame = ((JArray)json["modules"]!).Single(module => (string?)module["assetId"] == StockCatalog.DoorFrameId);
        frame["assetId"] = "stock.door.split";
        File.WriteAllText(path, json.ToString());
        Assert.Contains("not a linkable doorway", Assert.Throws<InvalidDataException>(() => library.Read(path)).Message);
    }

    [Theory]
    [InlineData(-3e38f, 0f)]
    [InlineData(0f, 3e38f)]
    public void RejectsOverflowedRoomBounds(float x, float z)
    {
        var (_, _, json) = files.SampleJson();
        var bounds = json["rooms"]![0]!["bounds"]!;
        bounds["center"] = new JArray(x, 0f, z);
        bounds["size"] = new JArray(2e38f, 1f, 2e38f);
        Assert.Contains("positive bounds", Assert.Throws<InvalidDataException>(() => StationFile.Read(json, files.Catalog)).Message);
    }

    [Fact]
    public void RejectsLinksToNonSharedDoors()
    {
        var (_, _, json) = files.SampleJson();
        var frame = ((JArray)json["modules"]!).Single(module => (string?)module["assetId"] == StockCatalog.DoorFrameId);
        frame["shared"] = false;
        Assert.Contains("needs a shared module", Assert.Throws<InvalidDataException>(() => StationFile.Read(json, files.Catalog)).Message);
    }

    [Fact]
    public void RejectsDuplicateDoorwayLinks()
    {
        var (_, _, json) = files.SampleJson();
        var links = (JArray)json["doorwayLinks"]!;
        links.Add(Assert.Single(links).DeepClone());
        Assert.Contains("Duplicate link", Assert.Throws<InvalidDataException>(() => StationFile.Read(json, files.Catalog)).Message);
    }

    public void Dispose() => files.Dispose();
}
