using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder.Api;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;
using static MapBuilder.StationTestFiles;

namespace MapBuilder;

public sealed class PrefabRoundTripTests
{
    private static readonly StockAsset[] Catalog = StockCatalog.Read();

    [Theory]
    [InlineData("Workshop Annex.station.json", 1)]
    [InlineData("Solar Annex.station.json", 1)]
    [InlineData("Solar Annex.station.json", 10)]
    public void PrefabRoundTripsAndWritesTheCurrentCatalogRevision(string fixture, int revision)
    {
        JObject original = LoadFixture(fixture);
        original["catalogRevision"] = revision;
        original["futureMetadata"] = new JObject { ["any"] = true };
        original["grid"]!["futureSnap"] = new JArray(10, 20);
        original["modules"]![0]!["futureModuleState"] = "parked";
        StationDraft draft = StationFile.Read(original, Catalog);
        using var temp = new TestDirectory();
        string path = temp.PathAt("RoundTrip.station.json");
        StationFile.Write(path, draft, draft.Name, replace: false, Catalog);
        StationDraft reloaded = StationFile.Read(path, Catalog);

        Assert.Equal((Guid)original["stationId"]!, reloaded.Id);
        Assert.Equal((string?)original["sourceBuild"], reloaded.SourceBuild);
        Assert.Equal(draft.Grid, reloaded.Grid);
        Assert.Equal(draft.EntryPoint.position, reloaded.EntryPoint.position);
        Assert.Equal(draft.EntryPoint.rotation, reloaded.EntryPoint.rotation);
        Assert.Equal(draft.Rooms.Values.ToArray(), reloaded.Rooms.Values.ToArray());
        Assert.Equal(draft.Modules.Values.ToArray(), reloaded.Modules.Values.ToArray());
        Assert.Equal(draft.Links.Values.ToArray(), reloaded.Links.Values.ToArray());
        Assert.Equal(StockCatalog.Revision, (int?)LoadJson(path)["catalogRevision"]);
        if (fixture == "Workshop Annex.station.json")
        {
            StationModule frame = Assert.Single(reloaded.Modules.Values, module => module.AssetId == StockCatalog.DoorFrameId);
            Assert.Contains(reloaded.Modules.Values, module => module.AssetId == "shipyard.prop.corner-shelf");
            DoorwayLink link = Assert.Single(reloaded.Links.Values);
            Assert.Equal(frame.Id, link.DoorwayId);
            Assert.Equal("Workshop", reloaded.Rooms[link.BackRoomId].Name);
            Assert.Equal("Stores", reloaded.Rooms[link.FrontRoomId].Name);
        }
        else
        {
            Assert.Contains(reloaded.Modules.Values, module => module.AssetId == "stock.room.galley");
            Assert.Contains(reloaded.Modules.Values, module => module.Scale.Equals(new Vector3(1.25f, 1f, 1.5f)));
            Assert.Contains(reloaded.Modules.Values, module => module.AssetId == StockCatalog.DockId &&
                module.Pose.position.y == 2.5f);
        }
    }
}
