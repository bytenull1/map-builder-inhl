using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class PrefabJsonFormatTests : IDisposable
{
    private readonly PrefabTestLibrary files = new();

    [Fact]
    public void PrefabJsonUsesCompactUtf8AndLf()
    {
        var library = files.Open();
        string path = library.PathForName("Portable station");
        library.Save(path, "Portable station", replace: false);
        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal((byte)'{', bytes[0]);
        string json = System.Text.Encoding.UTF8.GetString(bytes);
        Assert.StartsWith("{\"schemaVersion\":1,", json);
        Assert.Single(json.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.DoesNotContain('\r', json);
        Assert.EndsWith("}\n", json);
    }

    public void Dispose() => files.Dispose();
}
