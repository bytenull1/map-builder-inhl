using System;
using System.IO;
using System.Linq;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class SampleInstallationTests : IDisposable
{
    private static readonly string[] Names =
    [
        "Fuel Service Depot", "FuelStation (Original)",
        "Oxygen Conservatory", "OxygenStation (Original)",
        "Shipyard Workshop", "ShipyardStation (Original)",
        "Solar Operations", "SolarStation (Original)"
    ];
    private readonly PrefabTestLibrary files = new();

    public static TheoryData<string> Samples => new(Names);

    [Fact]
    public void EnumeratesBundledSamples() => Assert.Equal(Names, StationLibrary.SampleNames());

    [Fact]
    public void SamplesHaveDistinctStationIds()
    {
        var library = files.Open();
        var ids = Names.Select(name => library.ReadSample(name).Id).ToArray();

        Assert.Equal(Names.Length, ids.Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void SamplesKeepTheirNameAndSourceBuild(string name)
    {
        StationDraft draft = files.Open().ReadSample(name);

        Assert.Equal(name, draft.Name);
        Assert.Equal("0.9.0.5", draft.SourceBuild);
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void SampleContainsAPlayableLayout(string name)
    {
        StationDraft draft = files.Open().ReadSample(name);

        Assert.Single(draft.Modules.Values, module => module.AssetId == StockCatalog.DockId);
        Assert.NotNull(draft.UniqueRoomAt(draft.EntryPoint.position));
        Assert.NotEmpty(draft.Links);
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void SampleAssetIdsResolve(string name)
    {
        StationDraft draft = files.Open().ReadSample(name);

        Assert.All(draft.Modules.Values, module =>
            Assert.True(StockCatalog.Find(files.Catalog, module.AssetId) != null, $"Missing asset {module.AssetId}."));
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void ReopeningAChosenSampleDiscardsDraftEdits(string name)
    {
        var library = files.Open();
        StationDraft draft = library.ReadSample(name);
        Pose entry = draft.EntryPoint;
        draft.SetEntryPoint(new Pose(Vector3.up, Quaternion.identity));

        StationDraft reopened = library.ReadSample(name);

        Assert.Equal(draft.Id, reopened.Id);
        Assert.Equal(entry, reopened.EntryPoint);
    }

    [Fact]
    public void FuelDepotRoofCutawayKeepsWallLights()
    {
        StationDraft draft = files.Open().ReadSample("Fuel Service Depot");
        var strips = draft.Modules.Values.Where(module => module.AssetId == "stock.lighting.strip").ToArray();
        StockAsset strip = Assert.Single(files.Catalog, asset => asset.Id == "stock.lighting.strip");
        StockAsset panel = Assert.Single(files.Catalog, asset => asset.Id == "stock.lighting.panel");

        var tankLights = strips.Where(module => module.Shared).ToArray();
        Assert.Equal(3, tankLights.Length);
        Assert.All(tankLights, module => Assert.False(strip.IsDownwardLightPanel(module.Pose)));

        StationModule refineryLight = Assert.Single(strips, module =>
            module.RoomId is { } id && draft.Rooms[id].Name == "Refinery");
        Assert.False(strip.IsDownwardLightPanel(refineryLight.Pose));

        var ceilingLights = strips.Where(module => !module.Shared && module.Id != refineryLight.Id).ToArray();
        Assert.Equal(3, ceilingLights.Length);
        Assert.All(ceilingLights, module => Assert.True(strip.IsDownwardLightPanel(module.Pose)));
        Assert.All(draft.Modules.Values.Where(module => module.AssetId == panel.Id),
            module => Assert.True(panel.IsDownwardLightPanel(module.Pose)));
        Assert.False(panel.IsDownwardLightPanel(new Pose(Vector3.zero, Quaternion.identity)));
    }

    [Fact]
    public void ReadingSamplesDoesNotCreateLibraryFiles()
    {
        var library = files.Open();
        foreach (string name in Names) library.ReadSample(name);

        Assert.Empty(library.Prefabs());
    }

    public void Dispose() => files.Dispose();
}

internal static class SmallStationFixture
{
    internal static void Write(StationLibrary library)
    {
        string path = library.PathForName("Workshop and Stores");
        using Stream sample = typeof(StationLibrary).Assembly.GetManifestResourceStream(
            "StationChecks.Fixtures.WorkshopAndStores.station.json") ?? throw new InvalidDataException("Missing test fixture.");
        StationFile.WriteAtomic(path, replace: false, sample.CopyTo);
    }
}
