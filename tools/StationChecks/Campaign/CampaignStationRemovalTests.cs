using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;
using Xunit;

namespace MapBuilder;

public sealed class CampaignStationRemovalTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void KeepsPlacementWithSavedPlayerAndRetainsSchedule(bool room, bool atmosphere)
    {
        var (save, records) = Campaign(
            Placement(1000010u, StockCatalog.EvaAirlockId),
            Placement(1000020u, StockCatalog.EvaAirlockId));
        CampaignPlacementRecord occupied = records.Stations[0];
        CampaignPlacementRecord clear = records.Stations[1];
        CampaignEvaExterior.WriteIds(occupied, (1000013u, 1000014u));
        CampaignEvaExterior.WriteIds(clear, (1000023u, 1000024u));
        if (room) save.PlayerData.currentRoomID = 1000013u;
        if (atmosphere) save.PlayerData.currentEnvironmentID = 1000014u;

        var warnings = FinishPending(save);

        Assert.Same(occupied, Assert.Single(records.Stations));
        Assert.True(occupied.PendingRemoval);
        Assert.Contains("saved player", Assert.Single(warnings));
        PackIdentity suppression = Assert.Single(CampaignStationRemoval.SuppressedPacks(CampaignStationRecords.SavedPlacements(save)));
        Assert.Equal("Station1000020", suppression.StationKey);
    }

    [Fact]
    public void RemovesPlacementWithLooseItemsAndDeletesTheirRecordsAndReferences()
    {
        var (save, records) = Campaign(
            Placement(1000010u, StockCatalog.DockId),
            Placement(1000020u, StockCatalog.DockId));
        CampaignPlacementRecord removed = records.Stations[0];
        CampaignPlacementRecord kept = records.Stations[1];
        kept.PendingRemoval = false;
        var item = new GrabbableData(1000030u, 1000012u, "item") { attachedObjectID = 1000031u };
        var attachment = new FoodData(1000031u);
        var inventory = new ArrayInventoryData(1000032u, 4) { items = [1000030u, 1000099u, 0u, 0u] };
        var list = new ListInventoryData(1000033u) { items = [1000030u, 1000099u] };
        save.SaveObjectData(item);
        save.SaveObjectData(attachment);
        save.SaveObjectData(inventory);
        save.SaveObjectData(list);
        save.PlayerData.equipmentSystemData.rightHandItemID = item.ID;
        CampaignStationRemoval.Entry entry = Assert.Single(CampaignStationRemoval.Entries(save),
            candidate => candidate.Id == removed.ObjectId);
        Assert.Equal(1, entry.LooseItemCount);

        var removedMessages = new List<string>();
        var warnings = new List<string>();
        CampaignStationRemoval.FinishPending(save, removedMessages.Add, warnings.Add);

        Assert.Empty(warnings);
        Assert.Contains("Removed 'Station1000010' from this campaign", Assert.Single(removedMessages));
        Assert.Contains("deleted 1 saved item record", removedMessages[0]);
        Assert.Same(kept, Assert.Single(records.Stations));
        Assert.Null(save.GetObjectData(item.ID));
        Assert.Null(save.GetObjectData(attachment.ID));
        Assert.Equal([0u, 1000099u, 0u, 0u], inventory.items);
        Assert.Equal([1000099u], list.items);
        Assert.Equal(0u, save.PlayerData.equipmentSystemData.rightHandItemID);
    }

    [Fact]
    public void RemovesAuthoredStationItemEvenWhenItMovedToAnotherRoom()
    {
        var (save, records) = Campaign(Placement(1000010u, StockCatalog.DockId));
        CampaignPlacementRecord record = records.Stations[0];
        Guid slot = Guid.NewGuid();
        record.LooseItems[slot] = 1000030u;
        var item = new GrabbableData(1000030u, 1000099u, "item");
        save.SaveObjectData(item);

        var removedMessages = new List<string>();
        CampaignStationRemoval.FinishPending(save, removedMessages.Add, _ => Assert.Fail("Unexpected warning."));

        Assert.Empty(records.Stations);
        Assert.Null(save.GetObjectData(item.ID));
        Assert.Contains("deleted 1 saved item record", Assert.Single(removedMessages));
    }

    [Fact]
    public void RemovesFurnitureBoundToRemovedStationRoomsWithoutTouchingOtherStations()
    {
        var (save, records) = Campaign(
            Placement(1000010u, StockCatalog.DockId),
            Placement(1000020u, StockCatalog.DockId));
        records.Stations[1].PendingRemoval = false;
        Guid potModule = Guid.NewGuid();
        records.Stations[0].Furniture[potModule] = 1000500u;
        var shipFurnitureOnRemoved = new FurnitureData(500u, 1000012u, "ShipChair");
        var stationFurnitureOnShip = new FurnitureData(1000500u, 4125u, prefabName: null);
        var shipFurnitureOnKept = new FurnitureData(501u, 1000022u, "ShipChair");
        save.SaveObjectData(shipFurnitureOnRemoved);
        save.SaveObjectData(stationFurnitureOnShip);
        save.SaveObjectData(shipFurnitureOnKept);

        var warnings = FinishPending(save);

        Assert.Empty(warnings);
        Assert.Null(save.GetObjectData(shipFurnitureOnRemoved.ID));
        Assert.Null(save.GetObjectData(stationFurnitureOnShip.ID));
        Assert.NotNull(save.GetObjectData(shipFurnitureOnKept.ID));
    }

    [Fact]
    public void RemovedStationStaysRemovedAfterPlacementRoundTrip()
    {
        var (save, records) = Campaign(
            Placement(1000010u, StockCatalog.DockId),
            Placement(1000020u, StockCatalog.DockId));
        records.Stations[1].PendingRemoval = false;
        var item = new GrabbableData(1000030u, 1000012u, "item");
        save.SaveObjectData(item);

        CampaignStationRemoval.FinishPending(save, _ => { }, _ => Assert.Fail("Unexpected warning."));
        var reloaded = new SaveData("Removal round trip", default, default);
        CampaignStationRecords.ReadPlacements(reloaded,
            JObject.Parse(CampaignStationRecords.WritePlacements(records).ToString()));
        CampaignSaveRecords reloadedRecords = CampaignStationRecords.SavedPlacements(reloaded)!;

        Assert.Equal(1000020u, Assert.Single(reloadedRecords.Stations).ObjectId);
        Assert.DoesNotContain(reloadedRecords.Stations, station => station.PendingRemoval);
        var removedMessages = new List<string>();
        var warnings = new List<string>();
        CampaignStationRemoval.FinishPending(reloaded, removedMessages.Add, warnings.Add);
        Assert.Empty(removedMessages);
        Assert.Empty(warnings);
        Assert.Equal(1000020u, Assert.Single(reloadedRecords.Stations).ObjectId);
        Assert.Null(save.GetObjectData(item.ID));
    }

    [Theory]
    [InlineData(StockCatalog.EvaAirlockId)]
    [InlineData("original-native:aa0+StaticObjects[0]/FuelStationParts[0]/Airlocks[0]/AirlockMain[0]")]
    public void MigratesLegacyRefsToSoleOwner(string assetId)
    {
        var (save, records) = Campaign(
            Placement(1000010u, assetId),
            Placement(1000020u, StockCatalog.DockId));
        CampaignPlacementRecord occupied = records.Stations[0];
        save.PlayerData.currentRoomID = CampaignEvaExterior.LegacyRoomId;
        save.PlayerData.currentEnvironmentID = CampaignEvaExterior.LegacyAtmosphereId;
        var item = new GrabbableData(1000030u, CampaignEvaExterior.LegacyRoomId, "item");
        save.SaveObjectData(item);

        CampaignEvaExterior.Migrate(save, records.Stations);
        var ids = CampaignEvaExterior.ReadIds(occupied).GetValueOrDefault();
        Assert.NotEqual(0u, ids.Room);
        Assert.NotEqual(ids.Room, ids.Atmosphere);
        Assert.Equal(ids.Room, save.PlayerData.currentRoomID);
        Assert.Equal(ids.Atmosphere, save.PlayerData.currentEnvironmentID);
        Assert.Equal(ids.Room, item.parentRoomID);

        CampaignEvaExterior.Migrate(save, records.Stations);
        Assert.Equal(ids, CampaignEvaExterior.ReadIds(occupied).GetValueOrDefault());
        Assert.Single(FinishPending(save));
        Assert.Same(occupied, Assert.Single(records.Stations));
    }

    [Fact]
    public void KeepsAmbiguousLegacyOwnersUntilCleared()
    {
        var (save, records) = Campaign(
            Placement(1000010u, StockCatalog.EvaAirlockId),
            Placement(1000020u, StockCatalog.EvaAirlockId));
        CampaignPlacementRecord first = records.Stations[0];
        CampaignPlacementRecord second = records.Stations[1];
        var item = new GrabbableData(1000030u, CampaignEvaExterior.LegacyRoomId, "item");
        save.SaveObjectData(item);

        CampaignEvaExterior.Migrate(save, records.Stations);
        Assert.Equal(CampaignEvaExterior.LegacyRoomId, item.parentRoomID);
        Assert.Equal(2, FinishPending(save).Count);
        Assert.Equal(2, records.Stations.Count);

        CampaignEvaExterior.WriteIds(first, (1000013u, 1000014u));
        CampaignEvaExterior.WriteIds(second, (1000023u, 1000024u));
        var reloadedSave = new SaveData("EVA reload", default, default);
        CampaignStationRecords.ReadPlacements(reloadedSave, JObject.Parse(CampaignStationRecords.WritePlacements(records).ToString()));
        CampaignSaveRecords reloaded = CampaignStationRecords.SavedPlacements(reloadedSave)!;
        CampaignEvaExterior.Migrate(save, reloaded.Stations);
        Assert.All(reloaded.Stations, station => Assert.True(CampaignEvaExterior.HasAmbiguousLegacyIds(station)));
        Assert.Equal(CampaignEvaExterior.LegacyRoomId, item.parentRoomID);

        save.RemoveObjectData(item.ID);
        first.PendingRemoval = true;
        second.PendingRemoval = true;
        Assert.Empty(FinishPending(save));
        Assert.Empty(records.Stations);
    }

    [Fact]
    public void RoundTripsAllOptionalPlacementFields()
    {
        Guid roomId = Guid.NewGuid();
        Guid airlockId = Guid.NewGuid();
        Guid looseItemId = Guid.NewGuid();
        Guid lockerId = Guid.NewGuid();
        var original = new JObject
        {
            ["version"] = 1,
            ["stations"] = new JArray(new JObject
            {
                ["name"] = "Full Station",
                ["position"] = new JArray(12.5f, -3.25f, 48.0f),
                ["yaw"] = 135.5f,
                ["alignFlightPlane"] = true,
                ["airlock"] = airlockId.ToString("D"),
                ["objectId"] = 1000100u,
                ["atmosphereId"] = 1000101u,
                ["rooms"] = new JObject { [roomId.ToString("D")] = 1000102u },
                ["prefab"] = new JObject { ["modules"] = new JArray(new JObject { ["assetId"] = StockCatalog.EvaAirlockId }) },
                ["sourcePackId"] = "test.pack",
                ["stationKey"] = "full",
                ["pendingRemoval"] = true,
                ["evaRoomId"] = 1000103u,
                ["evaAtmosphereId"] = 1000104u,
                ["ambiguousLegacyEva"] = true,
                ["looseItemExteriorId"] = 1000105u,
                ["looseItems"] = new JObject { [looseItemId.ToString("D")] = 1000106u },
                ["lockerContents"] = new JObject { [lockerId.ToString("D")] = 1000107u }
            }),
            ["removedPackStations"] = new JArray(new JObject
            {
                ["sourcePackId"] = "removed.pack",
                ["stationKey"] = "old"
            })
        };

        var save = new SaveData("RoundTrip", default, default);
        CampaignStationRecords.ReadPlacements(save, original);
        JObject serialized = CampaignStationRecords.WritePlacements(CampaignStationRecords.SavedPlacements(save)!);
        var reloadedSave = new SaveData("RoundTrip2", default, default);
        CampaignStationRecords.ReadPlacements(reloadedSave, JObject.Parse(serialized.ToString()));
        CampaignSaveRecords reloaded = CampaignStationRecords.SavedPlacements(reloadedSave)!;

        PackIdentity removed = Assert.Single(reloaded.RemovedPackStations);
        Assert.Equal("removed.pack", removed.PackId);
        Assert.Equal("old", removed.StationKey);

        CampaignPlacementRecord station = Assert.Single(reloaded.Stations);
        Assert.Null(station.RawFallback);
        Assert.Equal("Full Station", station.Name);
        Assert.Equal(new Vector3(12.5f, -3.25f, 48.0f), station.Position);
        Assert.Equal(135.5f, station.Yaw);
        Assert.True(station.AlignFlightPlane);
        Assert.Equal(airlockId, station.Airlock);
        Assert.Equal(1000100u, station.ObjectId);
        Assert.Equal(1000101u, station.AtmosphereId);
        Assert.Equal(1000102u, station.Rooms[roomId]);
        Assert.Equal(new PackIdentity("test.pack", "full"), station.SourcePack);
        Assert.True(station.PendingRemoval);
        Assert.Equal((1000103u, 1000104u), station.EvaExteriorIds);
        Assert.True(station.AmbiguousLegacyEva);
        Assert.Equal(1000105u, station.LooseItemExteriorId);
        Assert.Equal(1000106u, station.LooseItems[looseItemId]);
        Assert.Equal(1000107u, station.LockerContents[lockerId]);
    }

    private static (SaveData Save, CampaignSaveRecords Records) Campaign(params JObject[] placements)
    {
        var save = new SaveData("EVA removal", default, default);
        CampaignStationRecords.ReadPlacements(save, new JObject { ["version"] = 1, ["stations"] = new JArray(placements) });
        return (save, CampaignStationRecords.SavedPlacements(save)!);
    }

    private static JObject Placement(uint id, string assetId) => new()
    {
        ["objectId"] = id,
        ["name"] = $"Station{id}",
        ["atmosphereId"] = id + 1,
        ["rooms"] = new JObject { [Guid.NewGuid().ToString("D")] = id + 2 },
        ["prefab"] = new JObject { ["modules"] = new JArray(new JObject { ["assetId"] = assetId }) },
        ["pendingRemoval"] = true,
        ["sourcePackId"] = "test.eva",
        ["stationKey"] = $"Station{id}"
    };

    private static List<string> FinishPending(SaveData save)
    {
        var warnings = new List<string>();
        CampaignStationRemoval.FinishPending(save, _ => { }, warnings.Add);
        return warnings;
    }
}
