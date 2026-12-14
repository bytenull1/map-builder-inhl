using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabNativeStateTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void DefaultPlantAndLockerOptionsAreOmitted()
    {
        var draft = files.Open().Draft;
        var pot = draft.Place("stock.prop.plant-red", Pose.identity, Vector3.one, null);
        var locker = draft.Place(StockCatalog.LockerId, Pose.identity, Vector3.one, null);

        var modules = (JArray)StationFile.Record(draft, "Default options")["modules"]!;

        Assert.Null(modules.Single(m => (Guid)m["id"]! == pot.Id)["plant"]);
        Assert.Null(modules.Single(m => (Guid)m["id"]! == locker.Id)["lockerSuit"]);
    }

    [Fact]
    public void UnsupportedModulesIgnorePlantAndLockerOptions()
    {
        var draft = files.Open().Draft;
        var floor = draft.Place("shipyard.floor.block", Pose.identity, Vector3.one, null);
        int version = draft.Version;

        draft.SetPlant(floor.Id, StationPlant.Lime);
        draft.SetLockerSuit(floor.Id, LockerSuit.Eva);

        Assert.Equal(version, draft.Version);
        JToken module = Assert.Single((JArray)StationFile.Record(draft, "Floor")["modules"]!);
        Assert.Null(module["plant"]);
        Assert.Null(module["lockerSuit"]);
    }

    [Fact]
    public void PlantEditIgnoresAnUnsupportedSpecies()
    {
        var draft = files.Open().Draft;
        var pot = draft.Place("stock.prop.plant-red", Pose.identity, Vector3.one, null);
        int version = draft.Version;

        draft.SetPlant(pot.Id, (StationPlant)99);

        Assert.Equal(version, draft.Version);
    }

    [Fact]
    public void LockerEditIgnoresAnUnsupportedSuit()
    {
        var draft = files.Open().Draft;
        var locker = draft.Place(StockCatalog.LockerId, Pose.identity, Vector3.one, null);
        int version = draft.Version;

        draft.SetLockerSuit(locker.Id, (LockerSuit)99);

        Assert.Equal(version, draft.Version);
    }

    [Fact]
    public void PlantSpeciesRoundTrips()
    {
        var library = files.Open();
        var draft = library.Draft;
        var pot = draft.Place("stock.prop.plant-red", Pose.identity, Vector3.one, null);
        draft.SetPlant(pot.Id, StationPlant.Lime);
        string path = library.PathForName("Lime planter");

        library.Save(path, "Lime planter", replace: false);

        Assert.Equal(StationPlant.Lime, library.Read(path).Modules[pot.Id].Plant);
        Assert.Equal("lime", (string?)StationTestFiles.LoadJson(path)["modules"]![0]!["plant"]);
    }

    [Fact]
    public void LockerSuitEditSupportsUndoAndRedo()
    {
        var draft = files.Open().Draft;
        var locker = draft.Place(StockCatalog.LockerId, Pose.identity, Vector3.one, null);
        draft.SetLockerSuit(locker.Id, LockerSuit.Eva);

        draft.Undo();
        Assert.Equal(LockerSuit.None, draft.Modules[locker.Id].Suit);

        draft.Redo();
        Assert.Equal(LockerSuit.Eva, draft.Modules[locker.Id].Suit);
    }

    [Fact]
    public void LockerSuitRoundTrips()
    {
        var library = files.Open();
        var draft = library.Draft;
        var locker = draft.Place(StockCatalog.LockerId, Pose.identity, Vector3.one, null);
        draft.SetLockerSuit(locker.Id, LockerSuit.Eva);
        string path = library.PathForName("Outfitted station");

        library.Save(path, "Outfitted station", replace: false);

        Assert.Equal(LockerSuit.Eva, library.Read(path).Modules[locker.Id].Suit);
        Assert.Equal("eva", (string?)StationTestFiles.LoadJson(path)["modules"]![0]!["lockerSuit"]);
    }

    [Fact]
    public void RobotLightEditSupportsUndoRedoAndRoundTrips()
    {
        var library = files.Open();
        var draft = library.Draft;
        var shipyardBot = draft.Place(StockCatalog.ShipyardBotId, Pose.identity, Vector3.one, null);
        var maintBot = draft.Place(StockCatalog.MaintenanceBotId, Pose.identity, Vector3.one, null);
        Assert.True(draft.Modules[shipyardBot.Id].EffectiveRobotLight);
        Assert.False(draft.Modules[maintBot.Id].EffectiveRobotLight);

        draft.SetRobotLight(shipyardBot.Id, false);
        draft.SetRobotLight(maintBot.Id, true);
        Assert.False(draft.Modules[shipyardBot.Id].EffectiveRobotLight);
        Assert.True(draft.Modules[maintBot.Id].EffectiveRobotLight);

        draft.Undo();
        Assert.False(draft.Modules[maintBot.Id].EffectiveRobotLight);
        draft.Redo();
        Assert.True(draft.Modules[maintBot.Id].EffectiveRobotLight);

        string path = library.PathForName("Robot light station");
        library.Save(path, "Robot light station", replace: false);
        var reloaded = library.Read(path);
        Assert.False(reloaded.Modules[shipyardBot.Id].EffectiveRobotLight);
        Assert.True(reloaded.Modules[maintBot.Id].EffectiveRobotLight);

        var jsonModules = (JArray)StationTestFiles.LoadJson(path)["modules"]!;
        Assert.Equal(false, (bool?)jsonModules.Single(m => (Guid)m["id"]! == shipyardBot.Id)["robotLight"]);
        Assert.Equal(true, (bool?)jsonModules.Single(m => (Guid)m["id"]! == maintBot.Id)["robotLight"]);

        // Restoring defaults omits the field from JSON.
        draft.SetRobotLight(shipyardBot.Id, true);
        draft.SetRobotLight(maintBot.Id, false);
        var defaultModules = (JArray)StationFile.Record(draft, "Default robot lights")["modules"]!;
        Assert.Null(defaultModules.Single(m => (Guid)m["id"]! == shipyardBot.Id)["robotLight"]);
        Assert.Null(defaultModules.Single(m => (Guid)m["id"]! == maintBot.Id)["robotLight"]);
    }

    [Fact]
    public void ShipWallsRoundTripAndCopiesCanChangeIndependently()
    {
        const string front = "RoomPart[0]/WallShort[0]";
        const string rear = "RoomPart[0]/WallShort%20%281%29[0]";
        var library = files.Open();
        StationDraft draft = library.Draft;
        StationModule corridor = draft.Place("stock.ship.room-corridor", Pose.identity, Vector3.one, null);
        Assert.Null(((JArray)StationFile.Record(draft, "Stock corridor")["modules"]!)[0]!["shipWalls"]);
        draft.SetShipWall(corridor.Id, front, ShipWallStyle.Doorway);
        draft.SetShipWall(corridor.Id, rear, ShipWallStyle.Open);
        draft.Undo();
        Assert.Equal(ShipWallStyle.Default, draft.Modules[corridor.Id].ShipWall(rear));
        draft.Redo();
        StationModule copy = Assert.Single(draft.DuplicateModules([draft.Modules[corridor.Id]]));
        draft.SetShipWall(copy.Id, front, ShipWallStyle.Window);

        string path = library.PathForName("Ship corridor walls");
        library.Save(path, "Ship corridor walls", replace: false);

        var loaded = library.Read(path).Modules;
        Assert.Equal(ShipWallStyle.Doorway, loaded[corridor.Id].ShipWall(front));
        Assert.Equal(ShipWallStyle.Open, loaded[corridor.Id].ShipWall(rear));
        Assert.Equal(ShipWallStyle.Window, loaded[copy.Id].ShipWall(front));
        Assert.Equal(ShipWallStyle.Open, loaded[copy.Id].ShipWall(rear));
    }

    private const string OriginalPlantPath = "StaticObjects[0]/ShipyardStationParts[0]/PlantPot[0]";

    [Fact]
    public void OriginalAssetRequiresThePlantFlagToAcceptSpecies()
    {
        Assert.True(StockCatalog.HasPlant(StockCatalog.NativeOriginalId(OriginalPlantPath, true, false, false, plant: true)));
        Assert.False(StockCatalog.HasPlant(StockCatalog.NativeOriginalId(OriginalPlantPath, true, false, false)));
    }

    [Fact]
    public void OriginalPlantKeepsExplicitEmptyStateThroughSaveAndRead()
    {
        var library = files.Open();
        string plantId = StockCatalog.NativeOriginalId(OriginalPlantPath, true, false, false, plant: true);
        var draft = library.Draft;
        var plant = draft.Place(plantId, Pose.identity, Vector3.one, null);
        draft.SetPlant(plant.Id, StationPlant.None);
        string path = library.PathForName("Empty original planter");
        library.Save(path, "Empty original planter", replace: false);
        var reopened = library.Read(path).Modules[plant.Id];
        Assert.Equal(plantId, reopened.AssetId);
        Assert.Equal(StationPlant.None, reopened.Plant);
    }

    [Fact]
    public void OriginalRoomAmbienceRoundTrips()
    {
        var (library, path, json) = files.SampleJson();
        JObject room = (JObject)((JArray)json["rooms"]!).First!;
        const string roomPath = "World[0]/Station[0]/Content[0]/Yard%20Entry[0]";
        room["originalAmbience"] = roomPath;
        File.WriteAllText(path, json.ToString());

        StationDraft reopened = SaveCopy(library, path);

        Assert.Equal(roomPath, reopened.Rooms[(Guid)room["id"]!].OriginalAmbience);
    }

    [Fact]
    public void OriginalLockerKeepsItsIdentityAndSuit()
    {
        var (library, path, json) = files.SampleJson();
        JObject room = (JObject)((JArray)json["rooms"]!).First!;
        const string roomPath = "World[0]/Station[0]/Content[0]/Yard%20Entry[0]";
        var savedLocker = ((JArray)json["modules"]!).First(m => (string?)m["roomId"] == (string?)room["id"]);
        string lockerId = StockCatalog.NativeOriginalId(roomPath + "/Content[0]/Locker[1]", true, false, true);
        savedLocker["assetId"] = lockerId;
        savedLocker["lockerSuit"] = "eva";
        File.WriteAllText(path, json.ToString());

        StationDraft reopened = SaveCopy(library, path);

        Assert.Equal(lockerId, reopened.Modules[(Guid)savedLocker["id"]!].AssetId);
        Assert.Equal(LockerSuit.Eva, reopened.Modules[(Guid)savedLocker["id"]!].Suit);
    }

    private static StationDraft SaveCopy(StationLibrary library, string path)
    {
        StationDraft draft = library.Read(path);
        library.Activate(draft, path, fromRecovery: false);
        string copy = library.PathForName("Original station");
        library.Save(copy, "Original station", replace: false);
        return library.Read(copy);
    }

    public void Dispose() => files.Dispose();
}
