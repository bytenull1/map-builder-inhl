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

public sealed class PackDiscoveryTests
{
    private static readonly StockAsset[] Catalog = StockCatalog.Read();
    private static readonly ManualLogSource Log = new("World Pack checks");

    [Fact]
    public void PrefabPathsCannotEscapeThePack()
    {
        using var temp = new TestDirectory();
        string config = temp.PathAt("config", "MapBuilder");
        string manifests = InstallPack(temp, config);
        Assert.Throws<InvalidDataException>(() => WorldPacks.PrefabPath(manifests, "../../out.station.json"));
    }

    [Fact]
    public void LibraryListsLocalAndDistributedPrefabsWithDistinctWritePermissions()
    {
        using var temp = new TestDirectory();
        var (_, local, distributed) = OpenLibrary(temp);

        Assert.NotNull(local.WritablePath);
        Assert.Null(distributed.WritablePath);
        Assert.NotEqual(local.Read().Id, distributed.Read().Id);
    }

    [Fact]
    public void OpeningADistributedPrefabStartsWithACleanSavedDraft()
    {
        using var temp = new TestDirectory();
        var (library, _, source) = OpenLibrary(temp);
        StationDraft distributed = source.Read();

        library.Activate(distributed, null, fromRecovery: false, source: source);

        Assert.True(library.HasSavedPrefab);
        Assert.False(library.Dirty);
        Assert.Equal(distributed.Id, library.ReadSaved().Id);
    }

    [Fact]
    public void SavingALocalCopyLeavesTheDistributedPrefabUntouched()
    {
        using var temp = new TestDirectory();
        var (library, _, source) = OpenLibrary(temp);
        library.Activate(source.Read(), null, fromRecovery: false, source: source);

        library.Save(library.PathForName("local-copy"), "local-copy", replace: false);

        Assert.Equal("Solar Annex", source.Read().Name);
    }

    private static (StationLibrary Library, StationLibrary.PrefabEntry Local, StationLibrary.PrefabEntry Distributed)
        OpenLibrary(TestDirectory temp)
    {
        string config = temp.PathAt("config", "MapBuilder");
        InstallPack(temp, config);
        var library = new StationLibrary(config, "0.9.0.5", Catalog, Log, temp.PathAt("plugins"));
        var entries = library.OpenEntries();
        var local = Assert.Single(entries, entry => entry.Label == "Solar Annex");
        string source = Path.Combine("Example", "Nested");
        var distributed = Assert.Single(entries, entry => entry.Label == $"Solar Annex [{source} · read-only]");
        return (library, local, distributed);
    }

    [Theory]
    [InlineData("1.0.0.0", true, "", 2)]
    [InlineData("0.9.0.0", true, "", 0)]
    [InlineData("1.0.0.0", true, "  EXAMPLE.ANNEX, another.pack", 0)]
    [InlineData("1.0.0.0", false, "", 0)]
    public void DiscoversOnlyEnabledCompatiblePacks(string version, bool enabled, string disabled, int count)
    {
        using var temp = new TestDirectory();
        string plugins = temp.PathAt("plugins");
        string config = temp.PathAt("config", "MapBuilder");
        InstallPack(temp, config);

        var packs = new WorldPacks(plugins, config, Version.Parse(version), () => enabled, () => disabled, Log);
        var discovered = packs.Stations(Catalog).ToArray();
        if (!enabled) Assert.Empty(discovered);
        var stations = discovered.Where(station => station.Identity.PackId == "example.annex").ToArray();
        Assert.Equal(count, stations.Length);
        Guid expected = StationFile.Read(FixturePath("Solar Annex.station.json"), Catalog).Id;
        Assert.All(stations, station => Assert.Equal(expected, station.ReadPrefab().Id));
    }

    private static string InstallPack(TestDirectory temp, string config)
    {
        string mod = temp.PathAt("plugins", "Example", "Nested", "MapBuilder");
        string manifests = Path.Combine(mod, "Packs");
        string prefabs = Path.Combine(mod, "Prefabs");
        Directory.CreateDirectory(manifests);
        Directory.CreateDirectory(prefabs);
        Directory.CreateDirectory(Path.Combine(config, "Prefabs"));
        File.Copy(FixturePath("annex.stationpack.json"), Path.Combine(manifests, "annex.stationpack.json"));
        File.Copy(FixturePath("Solar Annex.station.json"), Path.Combine(prefabs, "Solar Annex.station.json"));
        File.Copy(FixturePath("Workshop Annex.station.json"), Path.Combine(config, "Prefabs", "Solar Annex.station.json"));
        return manifests;
    }
}
