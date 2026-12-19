using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder.Api;
using Newtonsoft.Json;
using UnityEngine;
using Xunit;
using static MapBuilder.StationTestFiles;

namespace MapBuilder;

public sealed class CampaignRegistrationTests
{
    private static readonly StockAsset[] Catalog = StockCatalog.Read();
    private static readonly ManualLogSource Log = new("World Pack checks");

    [Fact]
    public void AdvertisesSupportedApiAndCatalogVersions()
    {
        Assert.Equal(1, MapBuilderApi.ApiVersion.Major);
        Assert.Equal(StockCatalog.Revision, MapBuilderApi.CatalogRevision);
    }

    [Fact]
    public void RejectsAStationWithoutARegisteredPrefab()
    {
        string id = "test." + Guid.NewGuid().ToString("N");
        Assert.Throws<KeyNotFoundException>(() => MapBuilderApi.RegisterCampaignStation(new(id, "dock", id, "Annex")));
    }

    [Fact]
    public void FixedPositionRequiresBothCoordinates()
    {
        string id = "test." + Guid.NewGuid().ToString("N");
        Assert.Throws<InvalidDataException>(() => new CampaignStationSpec(id, "dock", id, "Annex", worldX: 1f));
    }

    [Fact]
    public void RejectsDuplicatePrefabJsonProperties()
    {
        string id = "test." + Guid.NewGuid().ToString("N");
        string path = FixturePath("Solar Annex.station.json");
        string json = File.ReadAllText(path);
        Assert.Throws<JsonReaderException>(() => MapBuilderApi.RegisterPrefabJson(id,
            json.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 1, \"schemaVersion\": 1", StringComparison.Ordinal)));
    }

    [Fact]
    public void RejectsCaseInsensitiveDuplicateRegistrations()
    {
        string id = "test." + Guid.NewGuid().ToString("N");
        string path = FixturePath("Solar Annex.station.json");
        string json = File.ReadAllText(path);
        MapBuilderApi.RegisterPrefabJson(id, json);
        Assert.Throws<InvalidOperationException>(() => MapBuilderApi.RegisterPrefabJson(id.ToUpperInvariant(), json));
        MapBuilderApi.RegisterCampaignStation(new(id, "dock", id, "Annex"));
        Assert.Throws<InvalidOperationException>(() => MapBuilderApi.RegisterCampaignStation(new(id, "DOCK", id, "Annex")));
    }

    [Fact]
    public void KeepsPrefabAfterSourceDeletion()
    {
        string id = "test." + Guid.NewGuid().ToString("N");
        string path = FixturePath("Solar Annex.station.json");
        using var temp = new TestDirectory();
        string copy = temp.PathAt("Source.station.json");
        File.Copy(path, copy);
        MapBuilderApi.RegisterPrefab(id, copy);
        File.Delete(copy);
        MapBuilderApi.RegisterCampaignStation(new(id, "dock", id, "Annex", worldX: 30f, worldZ: 100f));
        var packs = new WorldPacks(temp.PathAt("plugins"), temp.PathAt("config"), new Version(1, 2, 0, 0), () => true, () => "", Log);
        WorldPackStation station = Assert.Single(packs.Stations(Catalog), candidate => candidate.Identity.PackId == id);
        Assert.Equal(new Vector3(30f, 0f, 100f), station.Position);
        Assert.Equal("Solar Annex", station.ReadPrefab().Name);

        var library = new StationLibrary(temp.PathAt("config"), "0.9.0.5", Catalog, Log, temp.PathAt("plugins"));
        string modPrefab = temp.PathAt("plugins", "MapBuilder", "Prefabs", "Shared.station.json");
        Directory.CreateDirectory(Path.GetDirectoryName(modPrefab)!);
        File.Copy(path, modPrefab);
        Assert.False(library.HasSavedPrefab);
        Assert.Contains("no saved prefab", Assert.Throws<InvalidOperationException>(library.ReadSaved).Message);

        var entries = library.OpenEntries();
        var disk = Assert.Single(entries, item => item.Label == "Shared [MapBuilder · read-only]");
        Assert.Equal("Solar Annex", disk.Read().Name);
        var registered = Assert.Single(entries, item => item.Label == $"Solar Annex [{id} · read-only]");
        Assert.Null(registered.WritablePath);
        var draft = registered.Read();
        library.Activate(draft, null, fromRecovery: false, source: registered);
        Assert.True(library.HasSavedPrefab);
        Assert.Equal(draft.Id, library.ReadSaved().Id);

        string originalName = draft.Name;
        int originalRoomCount = draft.Rooms.Count;
        draft.Name = "Mutated";
        draft.AddRoom("Extra", new Bounds(Vector3.zero, Vector3.one));
        StationDraft reread = registered.Read();
        Assert.Equal(originalName, reread.Name);
        Assert.Equal(originalRoomCount, reread.Rooms.Count);
    }
}
