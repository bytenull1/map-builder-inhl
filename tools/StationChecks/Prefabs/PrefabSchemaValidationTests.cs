using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabSchemaValidationTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Theory]
    [InlineData("schemaVersion", "2", "Unsupported station schema 2")]
    [InlineData("catalogRevision", "0", "positive catalog revision")]
    [InlineData("catalogRevision", "1.5", "Expected integer 'catalogRevision'")]
    [InlineData("name", "\" \"", "Expected nonempty 'name'")]
    [InlineData("grid.mode", "\"1\"", "Unknown placement mode")]
    [InlineData("grid.mode", "\"99\"", "Unknown placement mode")]
    [InlineData("grid.angleStep", "30", "Angle step")]
    [InlineData("grid.horizontalStep", "2", "Grid steps")]
    [InlineData("grid.verticalStep", "2", "Grid steps")]
    [InlineData("grid", "[]", "Expected 'grid' object")]
    [InlineData("modules", "{}", "Expected 'modules' array")]
    [InlineData("grid.elevation", "\"0.625\"", "finite numeric")]
    [InlineData("entryPoint.rotation", "[0,0,0,2]", "unit quaternion")]
    [InlineData("entryPoint.position", "[0,1]", "needs 3 components")]
    [InlineData("rooms[0]", "0", "Expected 'room' object")]
    [InlineData("rooms[0].bounds.size", "[2,0,2]", "positive bounds")]
    [InlineData("rooms[0].bounds.size", "[1e-45,1,1]", "positive bounds")]
    [InlineData("modules[0]", "0", "Expected 'module' object")]
    [InlineData("modules[0].scale", "[1,-1,1]", "positive scale")]
    [InlineData("modules[0].scale", "[0,1,1]", "positive scale")]
    [InlineData("modules[0].scale", "[1,1,0]", "positive scale")]
    [InlineData("modules[0].shared", "0", "needs a shared flag")]
    [InlineData("doorwayLinks[0]", "0", "Expected 'doorway link' object")]
    [InlineData("modules[0].roomId", "\"11111111-1111-1111-1111-111111111111\"", "unknown room")]
    [InlineData("modules[0].id", "\"00000000-0000-0000-0000-000000000000\"", "Invalid 'id'")]
    public void RejectsInvalidPrefabFields(string field, string value, string message)
    {
        var (library, path, json) = files.SampleJson();
        json.SelectToken(field)!.Replace(JToken.Parse(value));
        File.WriteAllText(path, json.ToString());
        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => library.Read(path)).Message);
    }

    [Fact]
    public void DuplicateJsonPropertiesAreRejected()
    {
        string path = Path.Combine(files.DirectoryPath, "draft.station.json");
        File.WriteAllText(path, "{\"schemaVersion\":1,\"schemaVersion\":1}");
        Assert.Throws<JsonReaderException>(() => files.Open().Read(path));
    }

    [Fact]
    public void RejectsTrailingJsonComment()
    {
        using var input = new StringReader("{} /* trailing content */");
        Assert.Contains("Unexpected content", Assert.Throws<InvalidDataException>(() => StationFile.ReadJson(input)).Message);
    }

    public void Dispose() => files.Dispose();
}
