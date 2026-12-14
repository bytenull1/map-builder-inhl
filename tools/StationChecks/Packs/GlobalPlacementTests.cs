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

public sealed class GlobalPlacementTests
{
    private static readonly StockAsset[] Catalog = StockCatalog.Read();
    private static readonly ManualLogSource Log = new("World Pack checks");

    [Fact]
    public void FailedGlobalPlacementRemovesOnlyItsOwnNewFiles()
    {
        using var temp = new TestDirectory();
        string config = temp.PathAt("config", "MapBuilder");
        string global = Path.Combine(config, "GlobalStations");
        var packs = new WorldPacks(temp.PathAt("plugins"), config, new Version(1, 2, 0, 0), () => true, () => "", Log);
        StationDraft draft = StationFile.Read(FixturePath("Solar Annex.station.json"), Catalog);
        Guid airlock = draft.Modules.Values.Single(module => module.AssetId == StockCatalog.DockId).Id;
        var position = new Vector3(700, 0, 800);
        PackIdentity identity = default;
        packs.PlaceGlobally(draft, airlock, "First", position, 90, source => identity = source);
        Assert.Throws<InvalidOperationException>(() => packs.PlaceGlobally(draft, airlock, "Failed", position, 0,
            _ => throw new InvalidOperationException()));
        Assert.Equal(2, Directory.GetFiles(global).Length);
        Assert.Contains(packs.Stations(Catalog), station => station.Identity == identity &&
            station.Name == "First" && station.ReadPrefab().Id == draft.Id);
    }
}
