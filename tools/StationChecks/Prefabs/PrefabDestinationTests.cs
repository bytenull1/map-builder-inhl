using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabDestinationTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void WriteValidatesDraftBeforeCreatingDestination()
    {
        var library = files.Open();
        library.Draft.Place("shipyard.floor.block", Pose.identity, Vector3.zero, null);
        string path = library.PathForName("Invalid draft");
        Assert.Contains("positive scale", Assert.Throws<InvalidDataException>(() => library.Save(path, "Invalid draft", replace: false)).Message);
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ends with dot.")]
    [InlineData("CON")]
    [InlineData("prn.txt")]
    [InlineData("AUX")]
    [InlineData("NUL")]
    [InlineData("COM1")]
    [InlineData("COM¹")]
    [InlineData("LPT9")]
    [InlineData("folder/other")]
    [InlineData("/leading")]
    public void PrefabNamesRejectInvalidOrReservedFileNames(string name)
    {
        Assert.Throws<InvalidDataException>(() => files.Open().PathForName(name));
    }

    [Fact]
    public void PrefabNameLengthIsLimitedTo100Characters()
    {
        string max = new('a', 100);
        Assert.Equal(max + StationFile.Extension, Path.GetFileName(files.Open().PathForName(max)));
        Assert.Throws<InvalidDataException>(() => files.Open().PathForName(max + "a"));
    }

    [Fact]
    public void NonDevicePrefixesAreAllowed()
    {
        Assert.Equal("COM10" + StationFile.Extension, Path.GetFileName(files.Open().PathForName("COM10")));
        Assert.Equal("ABC1" + StationFile.Extension, Path.GetFileName(files.Open().PathForName("ABC1")));
    }

    public void Dispose() => files.Dispose();
}
