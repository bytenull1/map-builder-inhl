using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Space.Data;
using Xunit;

namespace MapBuilder;

public sealed class CampaignStationRemovalTests
{
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void KeepsOnlyThePlacementReferencedByTheSavedEvaPlayerOrItem(bool room, bool atmosphere, bool item)
    {
        JObject occupied = Placement(1000010u, StockCatalog.EvaAirlockId);
        CampaignEvaExterior.WriteIds(occupied, (1000013u, 1000014u));
        JObject clear = Placement(1000020u, StockCatalog.EvaAirlockId);
        CampaignEvaExterior.WriteIds(clear, (1000023u, 1000024u));
        var (save, stations) = Campaign(occupied, clear);
        if (room) save.PlayerData.currentRoomID = 1000013u;
        if (atmosphere) save.PlayerData.currentEnvironmentID = 1000014u;
        if (item) save.SaveObjectData(new GrabbableData(1000030u, 1000013u, "item"));

        var warnings = FinishPending(save);

        Assert.Same(occupied, Assert.Single(stations));
        Assert.Contains(item ? "saved loose items" : "saved player", Assert.Single(warnings));
        PackIdentity suppression = Assert.Single(CampaignStationRemoval.SuppressedPacks(CampaignStationRecords.SavedPlacements(save)));
        Assert.Equal("Station1000020", suppression.StationKey);
    }

    [Theory]
    [InlineData(StockCatalog.EvaAirlockId)]
    [InlineData("original-native:aa0+StaticObjects[0]/FuelStationParts[0]/Airlocks[0]/AirlockMain[0]")]
    public void MigratesLegacyPlayerAndItemReferencesWhenOnlyOneStationCouldOwnThem(string assetId)
    {
        JObject occupied = Placement(1000010u, assetId);
        JObject clear = Placement(1000020u, StockCatalog.DockId);
        var (save, stations) = Campaign(occupied, clear);
        save.PlayerData.currentRoomID = CampaignEvaExterior.LegacyRoomId;
        save.PlayerData.currentEnvironmentID = CampaignEvaExterior.LegacyAtmosphereId;
        var item = new GrabbableData(1000030u, CampaignEvaExterior.LegacyRoomId, "item");
        save.SaveObjectData(item);

        CampaignEvaExterior.Migrate(save, stations);
        var ids = CampaignEvaExterior.ReadIds(occupied).GetValueOrDefault();
        Assert.NotEqual(0u, ids.Room);
        Assert.NotEqual(ids.Room, ids.Atmosphere);
        Assert.Equal(ids.Room, save.PlayerData.currentRoomID);
        Assert.Equal(ids.Atmosphere, save.PlayerData.currentEnvironmentID);
        Assert.Equal(ids.Room, item.parentRoomID);

        CampaignEvaExterior.Migrate(save, stations);
        Assert.Equal(ids, CampaignEvaExterior.ReadIds(occupied).GetValueOrDefault());
        Assert.Single(FinishPending(save));
        Assert.Same(occupied, Assert.Single(stations));
    }

    [Fact]
    public void KeepsEveryPossibleLegacyOwnerUntilTheSharedReferencesAreCleared()
    {
        JObject first = Placement(1000010u, StockCatalog.EvaAirlockId);
        JObject second = Placement(1000020u, StockCatalog.EvaAirlockId);
        var (save, stations) = Campaign(first, second);
        var item = new GrabbableData(1000030u, CampaignEvaExterior.LegacyRoomId, "item");
        save.SaveObjectData(item);

        CampaignEvaExterior.Migrate(save, stations);
        Assert.Equal(CampaignEvaExterior.LegacyRoomId, item.parentRoomID);
        Assert.Equal(2, FinishPending(save).Count);
        Assert.Equal(2, stations.Count);

        CampaignEvaExterior.WriteIds(first, (1000013u, 1000014u));
        CampaignEvaExterior.WriteIds(second, (1000023u, 1000024u));
        var reloaded = JArray.Parse(stations.ToString());
        CampaignEvaExterior.Migrate(save, reloaded);
        Assert.All(reloaded, station => Assert.True(CampaignEvaExterior.HasAmbiguousLegacyIds((JObject)station)));
        Assert.Equal(CampaignEvaExterior.LegacyRoomId, item.parentRoomID);

        save.RemoveObjectData(item.ID);
        first["pendingRemoval"] = true;
        second["pendingRemoval"] = true;
        Assert.Empty(FinishPending(save));
        Assert.Empty(stations);
    }

    private static (SaveData Save, JArray Stations) Campaign(params JObject[] placements)
    {
        var save = new SaveData("EVA removal", default, default);
        var stations = new JArray(placements);
        CampaignStationRecords.ReadPlacements(save, new JObject { ["version"] = 1, ["stations"] = stations });
        return (save, stations);
    }

    private static JObject Placement(uint id, string assetId) => new()
    {
        ["objectId"] = id,
        ["name"] = $"Station{id}",
        ["atmosphereId"] = id + 1,
        ["rooms"] = new JObject { ["room"] = id + 2 },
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
