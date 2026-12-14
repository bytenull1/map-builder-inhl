using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabOptionsValidationTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Theory]
    [InlineData("controlsRoomId", "\"11111111-1111-1111-1111-111111111111\"", "controls an unknown room")]
    [InlineData("controlsDoorId", "\"11111111-1111-1111-1111-111111111111\"", "controls an unknown or non-doorway module")]
    [InlineData("plant", "\"lime\"", "needs a plant spot")]
    [InlineData("lockerSuit", "\"eva\"", "needs a suit locker")]
    [InlineData("robotLight", "false", "needs a robot with an eye light")]
    [InlineData("shared", "true", "cannot belong to a room")]
    public void RejectsOptionsThatConflictWithTheModule(string field, string value, string message)
    {
        var draft = files.Open().Draft;
        var room = draft.AddRoom("Room", new Bounds(Vector3.zero, Vector3.one));
        draft.Place("shipyard.floor.block", Pose.identity, Vector3.one, room.Id);
        var json = StationFile.Record(draft, "Options");
        Assert.Single((JArray)json["modules"]!)[field] = JToken.Parse(value);
        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => StationFile.Read(json, files.Catalog)).Message);
    }

    [Theory]
    [InlineData("plant", "stock.prop.plant-red", "1")]
    [InlineData("plant", "stock.prop.plant-red", "\"99\"")]
    [InlineData("plant", "stock.prop.plant-red", "\"1\"")]
    [InlineData("lockerSuit", StockCatalog.LockerId, "\"unknown\"")]
    public void RejectsInvalidModuleOptions(string field, string asset, string value)
    {
        var draft = files.Open().Draft;
        draft.Place(asset, Pose.identity, Vector3.one, null);
        var json = StationFile.Record(draft, "Options");
        Assert.Single((JArray)json["modules"]!)[field] = JToken.Parse(value);
        Assert.Contains($"Invalid {field} option", Assert.Throws<InvalidDataException>(() => StationFile.Read(json, files.Catalog)).Message);
    }

    [Theory]
    [InlineData("\"off\"")]
    [InlineData("1")]
    public void RejectsNonBooleanRobotLight(string value)
    {
        var draft = files.Open().Draft;
        draft.Place(StockCatalog.ShipyardBotId, Pose.identity, Vector3.one, null);
        var json = StationFile.Record(draft, "Options");
        Assert.Single((JArray)json["modules"]!)["robotLight"] = JToken.Parse(value);
        Assert.Contains("robotLight must be a boolean", Assert.Throws<InvalidDataException>(() => StationFile.Read(json, files.Catalog)).Message);
    }

    public void Dispose() => files.Dispose();
}
