using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;
using Xunit;
using static MapBuilder.StationTestFiles;

namespace MapBuilder;

public sealed class CampaignStationRecordsTests
{
    private static readonly StockAsset[] Catalog = StockCatalog.Read();

    [Fact]
    public void ReadPropertyTokenExtractsTopLevelPropertyAndIgnoresNestedMatch()
    {
        string json = """
        {
          "ObjectsData": [
            { "MapBuilderStations": { "version": 99, "stations": [] } }
          ],
          "MapBuilderStations": {
            "version": 1,
            "stations": [
              { "name": "Alpha" }
            ]
          },
          "WorldTime": 42
        }
        """;

        JToken? token = CampaignStationRecords.ReadPropertyToken(json, CampaignStationRecords.SaveProperty);

        JObject obj = Assert.IsType<JObject>(token);
        Assert.Equal(1, (int?)obj["version"]);
        JArray stations = Assert.IsType<JArray>(obj["stations"]);
        Assert.Equal("Alpha", (string?)Assert.Single(stations)["name"]);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"ObjectsData":[{"MapBuilderStations":{"version":1,"stations":[]}}]}""")]
    [InlineData("[]")]
    public void ReadPropertyTokenReturnsNullWhenAbsentOrNotAnObject(string json)
    {
        Assert.Null(CampaignStationRecords.ReadPropertyToken(json, CampaignStationRecords.SaveProperty));
    }

    [Fact]
    public void ReadPlacementsWithoutCloningMatchesClonedRoundTrip()
    {
        StationDraft draft = StationFile.Read(FixturePath("Solar Annex.station.json"), Catalog);
        Guid airlock = draft.Modules.Values.First(module => module.AssetId == StockCatalog.DockId).Id;
        var sourceSave = new SaveData("Source", default, default);
        var (records, placement, _, _, _) = CampaignStationRecords.Prepare(
            sourceSave, draft, airlock, "Annex", new Vector3(1200f, 0f, -800f), 45f, new PackIdentity("pack.a", "annex"));
        placement.LooseItems[Guid.NewGuid()] = 1000500u;
        placement.LockerContents[Guid.NewGuid()] = 1000501u;
        placement.Furniture[Guid.NewGuid()] = 1000502u;
        records.Stations.Add(placement);
        string saveJson = new JObject
        {
            ["WorldTime"] = 1,
            [CampaignStationRecords.SaveProperty] = CampaignStationRecords.WritePlacements(records)
        }.ToString();

        var clonedSave = new SaveData("Cloned", default, default);
        CampaignStationRecords.ReadPlacements(clonedSave,
            JObject.Parse(saveJson)[CampaignStationRecords.SaveProperty], cloneTokens: true);
        var streamedSave = new SaveData("Streamed", default, default);
        CampaignStationRecords.ReadPlacements(streamedSave,
            CampaignStationRecords.ReadPropertyToken(saveJson, CampaignStationRecords.SaveProperty), cloneTokens: false);

        string expected = CampaignStationRecords.WritePlacements(CampaignStationRecords.SavedPlacements(clonedSave)!).ToString();
        string actual = CampaignStationRecords.WritePlacements(CampaignStationRecords.SavedPlacements(streamedSave)!).ToString();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ReadPlacementUsesSceneIdCheckToDetectConflicts()
    {
        StationDraft draft = StationFile.Read(FixturePath("Solar Annex.station.json"), Catalog);
        Guid airlock = draft.Modules.Values.First(module => module.AssetId == StockCatalog.DockId).Id;
        var save = new SaveData("ConflictCheck", default, default);
        var (_, placement, stationId, atmosphereId, roomIds) = CampaignStationRecords.Prepare(
            save, draft, airlock, "Annex", new Vector3(1200f, 0f, -800f), 30f, pack: null);
        uint firstRoomId = roomIds.Values.First();

        var checkedIds = new List<uint>();
        var read = CampaignStationRecords.ReadPlacement(null!, save, placement, Catalog, prefab: draft, sceneHasId: id =>
        {
            checkedIds.Add(id);
            return false;
        });

        Assert.Equal(stationId, read.Id);
        Assert.Equal(atmosphereId, read.Atmosphere);
        Assert.Equal(roomIds.Count, read.Rooms.Count);
        Assert.Contains(stationId, checkedIds);
        Assert.Contains(atmosphereId, checkedIds);
        Assert.Contains(firstRoomId, checkedIds);

        foreach (uint conflictingId in new[] { stationId, atmosphereId, firstRoomId })
        {
            Assert.Throws<InvalidDataException>(() => CampaignStationRecords.ReadPlacement(
                null!, save, placement, Catalog, prefab: draft, sceneHasId: id => id == conflictingId));
        }
    }
}
