using System;
using System.IO;
using BepInEx.Logging;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MapBuilder;

internal sealed class PrefabTestLibrary : IDisposable
{
    internal string DirectoryPath { get; } = Directory.CreateTempSubdirectory("map-builder-checks-").FullName;
    internal StockAsset[] Catalog { get; } = StockCatalog.Read();

    internal StationLibrary Open() => new(DirectoryPath, "0.9.0.1", Catalog, new ManualLogSource("StationChecks"));

    internal static string InstallSample(StationLibrary library)
    {
        SmallStationFixture.Write(library);
        return Assert.Single(library.Prefabs());
    }

    internal (StationLibrary Library, string Path, JObject Json) SampleJson()
    {
        StationLibrary library = Open();
        string path = InstallSample(library);
        return (library, path, JObject.Parse(File.ReadAllText(path)));
    }

    public void Dispose() => Directory.Delete(DirectoryPath, recursive: true);
}
