using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace MapBuilder;

internal static class StationTestFiles
{
    internal static string FixturePath(string file) => Path.Combine(AppContext.BaseDirectory, "Fixtures", file);
    internal static JObject LoadFixture(string file) => LoadJson(FixturePath(file));
    internal static JObject LoadJson(string path)
    {
        using var stream = File.OpenText(path);
        return StationFile.ReadJson(stream);
    }
}
