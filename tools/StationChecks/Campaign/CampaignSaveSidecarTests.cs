using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;
using Xunit;
using static MapBuilder.StationTestFiles;

namespace MapBuilder;

public sealed class CampaignSaveSidecarTests
{
    private static readonly StockAsset[] Catalog = StockCatalog.Read();
    private static readonly JsonSerializerSettings SaveJsonSettings = new()
    {
        TypeNameHandling = TypeNameHandling.Auto
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartitionProducesVanillaSafeSaveWithoutMutatingLiveSaveAndRestoresOnModdedLoad(bool legacyFurniture)
    {
        StationDraft draft = StationFile.Read(FixturePath("Solar Annex.station.json"), Catalog);
        Guid airlock = draft.Modules.Values.First(module => module.AssetId == StockCatalog.DockId).Id;
        var save = new SaveData("DockedTest", default, default);
        var (records, placement, _, atmosphereId, roomIds) = CampaignStationRecords.Prepare(
            save, draft, airlock, "FuelStationTest", new Vector3(1200f, 0f, -800f), 45f, pack: null);
        records.Stations.Add(placement);
        uint stationRoomId = roomIds.Values.First();

        const uint shipRoomId = 10u;
        const uint shipEnvId = 20u;
        const uint outerDoorId = 30u;
        const uint shipCrateInvId = 40u;

        save.dockedStation = "FuelStationTest";
        save.gravity = 0f;
        save.spaceMute = 1f;
        save.PlayerData.currentRoomID = stationRoomId;
        save.PlayerData.currentEnvironmentID = atmosphereId;
        save.PlayerData.gravity = 0f;
        save.PlayerData.GameObjectData.Position = new Vector3(12f, 3f, -4f);
        save.PlayerData.GameObjectData.Rotation = new Quaternion(0f, 0.7071f, 0f, 0.7071f);

        var outerDoor = new PowerableData(outerDoorId) { enabled = false, powered = true };
        var lockerSuit = new GrabbableData(1001365u, stationRoomId, "Space_Suit");
        var equippedSuit = new GrabbableData(1001366u, stationRoomId, "Space_Suit");
        var shipFloorSuit = new GrabbableData(1001367u, shipRoomId, "Pilot_Suit");
        var cratedItem = new GrabbableData(1001368u, stationRoomId, "CannedFish");
        var shipCrateInv = new ArrayInventoryData(shipCrateInvId, 4) { items = [cratedItem.ID, 0u, 0u, 0u] };
        var shipFurnitureOnStation = new FurnitureData(500u, stationRoomId, "ShipChair");
        shipFurnitureOnStation.GameObjectData.Position = new Vector3(5f, 0f, 5f);
        var stationFurnitureOnShip = new FurnitureData(1001500u, shipRoomId, prefabName: null);
        stationFurnitureOnShip.GameObjectData.Position = new Vector3(2f, 0f, 3f);
        Guid furnitureModule = draft.Modules.Values.First(module => module.Id != airlock).Id;
        placement.Furniture[furnitureModule] = stationFurnitureOnShip.ID;

        save.SaveObjectData(outerDoor);
        save.SaveObjectData(lockerSuit);
        save.SaveObjectData(equippedSuit);
        save.SaveObjectData(shipFloorSuit);
        save.SaveObjectData(cratedItem);
        save.SaveObjectData(shipCrateInv);
        save.SaveObjectData(shipFurnitureOnStation);
        save.SaveObjectData(stationFurnitureOnShip);
        save.PlayerData.equipmentSystemData.suitID = equippedSuit.ID;

        var fallback = new VanillaFallbackContext(outerDoorId, shipRoomId, shipEnvId, Vector3.zero, Quaternion.identity);
        var (vanillaJson, sidecarJson) = CampaignSaveSidecar.Partition(
            save, records, Formatting.Indented, SaveJsonSettings, fallback);

        // Live in-memory SaveData must remain completely untouched.
        Assert.Equal("FuelStationTest", save.dockedStation);
        Assert.False(outerDoor.enabled);
        Assert.Equal(stationRoomId, save.PlayerData.currentRoomID);
        Assert.NotNull(save.GetObjectData(lockerSuit.ID));
        Assert.NotNull(save.GetObjectData(shipFurnitureOnStation.ID));

        // Vanilla JSON must be clean, undocked, sealed, and free of station references.
        JObject vanillaRoot = JObject.Parse(vanillaJson);
        Assert.Null(vanillaRoot[CampaignStationRecords.SaveProperty]);
        SaveData vanillaSave = JsonConvert.DeserializeObject<SaveData>(vanillaJson, SaveJsonSettings)!;
        Assert.Equal(string.Empty, vanillaSave.dockedStation);
        Assert.True(((PowerableData)vanillaSave.GetObjectData(outerDoorId)).enabled);
        Assert.Equal(shipRoomId, vanillaSave.PlayerData.currentRoomID);
        Assert.Equal(shipEnvId, vanillaSave.PlayerData.currentEnvironmentID);
        Assert.Equal(9.81f, vanillaSave.gravity);
        Assert.Equal(0f, vanillaSave.spaceMute);
        Assert.Equal(9.81f, vanillaSave.PlayerData.gravity);
        Assert.Equal(Vector3.zero, vanillaSave.PlayerData.GameObjectData.Position);
        Assert.Null(vanillaSave.GetObjectData(lockerSuit.ID));
        Assert.Null(vanillaSave.GetObjectData(shipFurnitureOnStation.ID));
        Assert.Null(vanillaSave.GetObjectData(stationFurnitureOnShip.ID));
        Assert.NotNull(vanillaSave.GetObjectData(equippedSuit.ID));
        Assert.NotNull(vanillaSave.GetObjectData(shipFloorSuit.ID));
        Assert.NotNull(vanillaSave.GetObjectData(cratedItem.ID));

        if (legacyFurniture)
        {
            JObject sidecar = JObject.Parse(sidecarJson);
            var furnitureRecord = sidecar[CampaignSaveSidecar.ObjectsDataProperty]!.Children<JObject>()
                .Single(entry => entry.Value<uint>("ID") == stationFurnitureOnShip.ID);
            furnitureRecord.Remove("PrefabName");
            sidecarJson = sidecar.ToString(Formatting.None);
        }

        // Modded reload restores everything identically, including furniture saved before PrefabName existed.
        SaveData moddedSave = JsonConvert.DeserializeObject<SaveData>(vanillaJson, SaveJsonSettings)!;
        var warnings = new List<string>();
        Assert.True(CampaignSaveSidecar.Restore(moddedSave, vanillaJson, sidecarJson, SaveJsonSettings, warning: warnings.Add));
        Assert.Empty(warnings);
        Assert.Equal("FuelStationTest", moddedSave.dockedStation);
        Assert.False(((PowerableData)moddedSave.GetObjectData(outerDoorId)).enabled);
        Assert.Equal(stationRoomId, moddedSave.PlayerData.currentRoomID);
        Assert.Equal(atmosphereId, moddedSave.PlayerData.currentEnvironmentID);
        Assert.Equal(0f, moddedSave.gravity);
        Assert.Equal(1f, moddedSave.spaceMute);
        Assert.Equal(0f, moddedSave.PlayerData.gravity);
        Assert.Equal(new Vector3(12f, 3f, -4f), moddedSave.PlayerData.GameObjectData.Position);
        Assert.NotNull(moddedSave.GetObjectData(lockerSuit.ID));
        var restoredShipFurniture = Assert.IsType<FurnitureData>(moddedSave.GetObjectData(shipFurnitureOnStation.ID));
        Assert.Equal("ShipChair", restoredShipFurniture.PrefabName);
        var restoredStationFurniture = Assert.IsType<FurnitureData>(moddedSave.GetObjectData(stationFurnitureOnShip.ID));
        Assert.Null(restoredStationFurniture.PrefabName);
        Assert.Equal(shipRoomId, restoredStationFurniture.parentRoomID);
        Assert.Equal(new Vector3(2f, 0f, 3f), restoredStationFurniture.GameObjectData.Position);
        var restoredPlacement = Assert.Single(CampaignStationRecords.SavedPlacements(moddedSave)!.Stations);
        Assert.Equal(stationFurnitureOnShip.ID, restoredPlacement.Furniture[furnitureModule]);
    }

    [Fact]
    public void RestoreKeepsNewerVanillaStateWhenSaveWasModifiedWithoutMapBuilder()
    {
        StationDraft draft = StationFile.Read(FixturePath("Solar Annex.station.json"), Catalog);
        Guid airlock = draft.Modules.Values.First(module => module.AssetId == StockCatalog.DockId).Id;
        var save = new SaveData("DivergedTest", default, default);
        var (records, placement, _, atmosphereId, roomIds) = CampaignStationRecords.Prepare(
            save, draft, airlock, "FuelStationTest", new Vector3(1200f, 0f, -800f), 0f, pack: null);
        records.Stations.Add(placement);
        uint stationRoomId = roomIds.Values.First();

        save.dockedStation = "FuelStationTest";
        save.gravity = 0f;
        save.spaceMute = 1f;
        save.PlayerData.currentRoomID = stationRoomId;
        save.PlayerData.currentEnvironmentID = atmosphereId;
        var lockerSuit = new GrabbableData(1001365u, stationRoomId, "Space_Suit");
        var shipFurniture = new FurnitureData(500u, stationRoomId, "ShipChair");
        save.SaveObjectData(lockerSuit);
        save.SaveObjectData(shipFurniture);

        var (vanillaJson, sidecarJson) = CampaignSaveSidecar.Partition(
            save, records, Formatting.Indented, SaveJsonSettings,
            new VanillaFallbackContext(null, 10u, 20u, Vector3.zero, Quaternion.identity));

        // Simulate playing and saving in vanilla: docked at ShipyardStation, ship furniture recreated in ship room.
        SaveData editedVanilla = JsonConvert.DeserializeObject<SaveData>(vanillaJson, SaveJsonSettings)!;
        editedVanilla.dockedStation = "ShipyardStation";
        editedVanilla.worldTime = 999u;
        var recreatedFurniture = new FurnitureData(500u, 10u, "ShipChair");
        recreatedFurniture.GameObjectData.Position = new Vector3(1f, 2f, 3f);
        editedVanilla.SaveObjectData(recreatedFurniture);
        string editedVanillaJson = JsonConvert.SerializeObject(editedVanilla, Formatting.Indented, SaveJsonSettings);

        SaveData reinstalled = JsonConvert.DeserializeObject<SaveData>(editedVanillaJson, SaveJsonSettings)!;
        var infos = new List<string>();
        Assert.True(CampaignSaveSidecar.Restore(reinstalled, editedVanillaJson, sidecarJson, SaveJsonSettings, info: infos.Add));

        Assert.Contains("modified without Map Builder", Assert.Single(infos));
        Assert.Equal("ShipyardStation", reinstalled.dockedStation);
        Assert.Equal(10u, reinstalled.PlayerData.currentRoomID);
        Assert.Single(CampaignStationRecords.SavedPlacements(reinstalled)!.Stations);
        Assert.NotNull(reinstalled.GetObjectData(lockerSuit.ID));
        var keptFurniture = Assert.IsType<FurnitureData>(reinstalled.GetObjectData(500u));
        Assert.Equal(10u, keptFurniture.parentRoomID);
        Assert.Equal(new Vector3(1f, 2f, 3f), keptFurniture.GameObjectData.Position);
    }

    [Fact]
    public void PartitionPreservesStockDockedStationAndAirlockDoor()
    {
        StationDraft draft = StationFile.Read(FixturePath("Solar Annex.station.json"), Catalog);
        Guid airlock = draft.Modules.Values.First(module => module.AssetId == StockCatalog.DockId).Id;
        var save = new SaveData("StockDocked", default, default);
        var (records, placement, _, _, _) = CampaignStationRecords.Prepare(
            save, draft, airlock, "CustomAlpha", new Vector3(1200f, 0f, -800f), 0f, pack: null);
        records.Stations.Add(placement);

        save.dockedStation = "ShipyardStation";
        var outerDoor = new PowerableData(30u) { enabled = false };
        save.SaveObjectData(outerDoor);

        var (vanillaJson, _) = CampaignSaveSidecar.Partition(
            save, records, Formatting.None, SaveJsonSettings,
            new VanillaFallbackContext(30u, 10u, 20u, Vector3.zero, Quaternion.identity));

        SaveData vanillaSave = JsonConvert.DeserializeObject<SaveData>(vanillaJson, SaveJsonSettings)!;
        Assert.Equal("ShipyardStation", vanillaSave.dockedStation);
        Assert.False(((PowerableData)vanillaSave.GetObjectData(30u)).enabled);
    }

    [Theory]
    [InlineData("{\"version\":2}")]
    [InlineData(null)]
    public void BaseWriteMustSucceedBeforeReplacingOrDeletingSidecar(string? nextSidecar)
    {
        string dir = Path.Combine(Path.GetTempPath(), "MapBuilderSidecarTest_" + Guid.NewGuid().ToString("N"));
        string basePath = Path.Combine(dir, "Slot.A.json");
        string sidecarPath = CampaignSaveSidecar.PathFor(dir, "Slot.A");
        const string originalSidecar = "{\"version\":1}";
        const string newSave = "{\"WorldTime\":2}";
        var errors = new List<string>();
        try
        {
            Directory.CreateDirectory(basePath);
            File.WriteAllText(sidecarPath, originalSidecar);

            Exception? error = Record.Exception(() =>
                CampaignSaveSidecar.WriteBaseAndSidecar(basePath, newSave, nextSidecar, errors.Add));

            Assert.True(error is IOException or UnauthorizedAccessException, $"Unexpected write result: {error}");
            Assert.Equal(originalSidecar, File.ReadAllText(sidecarPath));
            Assert.Empty(errors);

            Directory.Delete(basePath);
            CampaignSaveSidecar.WriteBaseAndSidecar(basePath, newSave, nextSidecar, errors.Add);
            Assert.Equal(newSave, File.ReadAllText(basePath));
            Assert.Equal(nextSidecar, CampaignSaveSidecar.ReadText(sidecarPath));
            Assert.Empty(errors);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SidecarFileHelpersWriteReadAndDeleteCleanly()
    {
        string dir = Path.Combine(Path.GetTempPath(), "MapBuilderSidecarTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            string pathA = CampaignSaveSidecar.PathFor(dir, "SlotA");
            string pathB = CampaignSaveSidecar.PathFor(dir, "SlotB");
            CampaignSaveSidecar.WriteAtomically(pathA, "{\"version\":1}");
            CampaignSaveSidecar.WriteAtomically(pathB, "{\"version\":1}");

            Assert.Equal("{\"version\":1}", CampaignSaveSidecar.ReadText(pathA));
            CampaignSaveSidecar.WriteAtomically(pathA, "{\"version\":2}");
            Assert.Equal("{\"version\":2}", CampaignSaveSidecar.ReadText(pathA));

            CampaignSaveSidecar.TryDelete(pathA);
            Assert.Null(CampaignSaveSidecar.ReadText(pathA));
            Assert.True(File.Exists(pathB));

            CampaignSaveSidecar.DeleteAll(dir);
            Assert.False(File.Exists(pathB));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
