using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabImportTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void ImportCopiesTheFullJsonSnapshot()
    {
        var (library, source, shared) = files.SampleJson();
        shared["extension"] = "metadata from another version";
        StationFile.WriteJson(source, shared, replace: true);

        var imported = library.PrepareImport($"\"{source}\"", "Shared copy");
        imported.Write();
        Assert.True(JToken.DeepEquals(shared, JObject.Parse(File.ReadAllText(imported.Destination))));
    }

    [Fact]
    public void ImportKeepsTheStationIdentity()
    {
        var (library, source, shared) = files.SampleJson();
        var imported = library.PrepareImport(source, "Shared copy");
        imported.Write();

        Assert.Equal((Guid)shared["stationId"]!, library.Read(imported.Destination).Id);
    }

    [Fact]
    public void PreparedImportKeepsTheEntryPose()
    {
        var (library, source, _) = files.SampleJson();

        var imported = library.PrepareImport(source, "Shared copy");

        Assert.Equal(library.Read(source).EntryPoint, imported.Draft.EntryPoint);
    }

    [Fact]
    public void ImportRejectsExistingName()
    {
        var library = files.Open();
        string source = PrefabTestLibrary.InstallSample(library);
        Assert.Throws<InvalidDataException>(() => library.PrepareImport(source, ""));
    }

    [Fact]
    public void BlankImportNameUsesTheSourceFilename()
    {
        var library = files.Open();
        string source = Path.Combine(files.DirectoryPath, "Shared filename" + StationFile.Extension);
        File.Copy(PrefabTestLibrary.InstallSample(library), source);
        var import = library.PrepareImport(source, "");
        Assert.Equal(library.PathForName("Shared filename"), import.Destination);
    }

    [Fact]
    public void ImportKeepsTheNameInsideThePrefab()
    {
        var library = files.Open();
        string source = PrefabTestLibrary.InstallSample(library);

        var import = library.PrepareImport(source, "Different filename");
        import.Write();

        Assert.Equal("Workshop and Stores", library.Read(import.Destination).Name);
    }

    [Fact]
    public void ConcurrentImportKeepsFirstCopy()
    {
        var library = files.Open();
        string source = PrefabTestLibrary.InstallSample(library);
        var first = library.PrepareImport(source, "Shared copy");
        var second = library.PrepareImport(source, "Shared copy");
        first.Write();
        Assert.Throws<InvalidDataException>(second.Write);
    }

    public void Dispose() => files.Dispose();
}
