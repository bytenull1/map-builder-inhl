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

public sealed class PackManifestTests
{

    [Fact]
    public void ManifestReadsPackIdentityAndVersions()
    {
        StationPack pack = StationPack.Read(FixturePath("annex.stationpack.json"));

        Assert.Equal("example.annex", pack.Id);
        Assert.Equal(new Version(1, 2, 3, 0), pack.Version);
        Assert.Equal(new Version(1, 0, 0, 0), pack.MinimumVersion);
    }

    [Fact]
    public void ManifestReadsFixedStationPlacement()
    {
        StationPack pack = StationPack.Read(FixturePath("annex.stationpack.json"));
        Assert.Equal(2, pack.Stations.Length);
        var station = pack.Stations[0];

        Assert.Equal("solar", station.Key);
        Assert.Equal("../Prefabs/Solar Annex.station.json", station.PrefabFile);
        Assert.Equal(Guid.Parse("df7bc926-1446-4ec1-8661-000000000010"), station.Airlock);
        Assert.Equal(new Vector3(-1000, 0, 2500), station.Position);
        Assert.Equal(45f, station.Yaw);
    }

    [Fact]
    public void ManifestReadsAutomaticStationPlacement()
    {
        StationPack pack = StationPack.Read(FixturePath("annex.stationpack.json"));
        Assert.Equal(2, pack.Stations.Length);
        var station = pack.Stations[1];

        Assert.Equal("Relay", station.Key);
        Assert.Null(station.Airlock);
        Assert.Null(station.Position);
        Assert.Equal(2500f, station.AutoRadius);
        Assert.Equal(-17, station.Seed);
    }

    [Theory]
    [InlineData("prefabFile", "\"C:/stations/a.station.json\"")]
    [InlineData("prefabFile", "\"a.json\"")]
    [InlineData("name", "\"a space\"")]
    [InlineData("stationKey", "\"a/b\"")]
    [InlineData("position", "[12,1,4]")]
    [InlineData("position", "[12,0]")]
    [InlineData("yaw", "\"90\"")]
    [InlineData("yaw", "null")]
    [InlineData("airlock", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("seed", "1.5")]
    [InlineData("radius", "0")]
    public void PackRejectsInvalidKnownFields(string field, string value)
    {
        JObject manifest = LoadFixture("annex.stationpack.json");
        manifest["stations"]![0]![field] = JToken.Parse(value);
        Assert.Throws<InvalidDataException>(() => StationPack.Read(manifest));
    }

    [Fact]
    public void RejectsDuplicateJsonProperties()
    {
        using var temp = new TestDirectory();
        string path = temp.PathAt("Duplicate.stationpack.json");
        string json = File.ReadAllText(FixturePath("annex.stationpack.json"));
        File.WriteAllText(path, json.Replace("\"yaw\": 45", "\"yaw\": 45, \"yaw\": 12", StringComparison.Ordinal));
        Assert.Throws<JsonReaderException>(() => StationPack.Read(path));
    }

    [Fact]
    public void RejectsStationKeysThatDifferOnlyByCase()
    {
        JObject manifest = LoadFixture("annex.stationpack.json");
        manifest["stations"]![1]!["stationKey"] = "SOLAR";
        Assert.Throws<InvalidDataException>(() => StationPack.Read(manifest));
    }
}
