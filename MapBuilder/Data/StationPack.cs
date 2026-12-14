using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MapBuilder;

internal sealed record PackStation(string Key, string PrefabFile, string Name, Guid? Airlock,
    Vector3? Position, float Yaw, float AutoRadius, int Seed);

/// <summary>Schema 1 of the World Pack manifest. See docs/modding-api.md.</summary>
internal sealed record StationPack(string Id, Version Version, Version? MinimumVersion, PackStation[] Stations)
{
    internal const string Extension = ".stationpack.json";
    internal const float DefaultRadius = 2000f;

    internal static StationPack Read(string path)
    {
        using var reader = File.OpenText(path);
        return Read(StationFile.ReadJson(reader));
    }

    internal static StationPack Read(JObject json)
    {
        if (StationFile.Integer(json, "schemaVersion") != 1)
            throw new InvalidDataException("Unsupported World Pack schema. This version of Map Builder reads schema 1.");
        string id = Identifier(StationFile.Name(json, "packId"), "packId");
        Version version = ReadVersion(json, "packVersion");
        Version? minimum = json.ContainsKey("minMapBuilderVersion") ? ReadVersion(json, "minMapBuilderVersion") : null;
        var stations = new List<PackStation>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JToken item in StationFile.Array(json, "stations"))
        {
            if (item is not JObject entry) throw new InvalidDataException("Expected a station object.");
            string name = StationFile.Name(entry, "name");
            if (!CampaignPlacement.ValidName(name))
                throw new InvalidDataException($"Invalid destination name '{name}'. {CampaignPlacement.NameRule}");
            string key = entry.ContainsKey("stationKey") ? Identifier(StationFile.Name(entry, "stationKey"), "stationKey") : name;
            if (!keys.Add(key)) throw new InvalidDataException($"Duplicate stationKey '{key}' in World Pack '{id}'.");

            string prefab = StationFile.Name(entry, "prefabFile");
            if (!prefab.EndsWith(StationFile.Extension, StringComparison.OrdinalIgnoreCase) ||
                prefab.IndexOf(':') >= 0 || prefab[0] is '/' or '\\' || Path.IsPathRooted(prefab))
                throw new InvalidDataException("'prefabFile' needs a relative .station.json path.");
            string airlock = StationFile.Name(entry, "airlock");
            Guid? dock = airlock switch
            {
                "auto" => null,
                _ when Guid.TryParseExact(airlock, "D", out Guid guid) && guid != Guid.Empty => guid,
                _ => throw new InvalidDataException("'airlock' needs a GUID or 'auto'.")
            };
            Vector3? position = entry.ContainsKey("position") ? StationFile.Vector(entry, "position") : (Vector3?)null;
            if (position is { y: not 0f }) throw new InvalidDataException("'position' must have Y = 0.");
            float yaw = OptionalNumber(entry, "yaw", 0f);
            float radius = OptionalNumber(entry, "radius", DefaultRadius);
            if (radius <= 0f) throw new InvalidDataException("'radius' must be positive.");
            int seed = entry.ContainsKey("seed") ? StationFile.Integer(entry, "seed") : 0;
            stations.Add(new PackStation(key, prefab, name, dock, position, yaw, radius, seed));
        }
        return new StationPack(id, version, minimum, stations.ToArray());
    }

    internal static JObject GlobalManifest(string id, string prefab, string name, Guid airlock, Vector3 position, float yaw) => new()
    {
        ["schemaVersion"] = 1,
        ["packId"] = id,
        ["packVersion"] = "1.0.0",
        ["stations"] = new JArray(new JObject
        {
            ["stationKey"] = "station",
            ["prefabFile"] = prefab,
            ["name"] = name,
            ["airlock"] = airlock.ToString("D"),
            ["position"] = new JArray(position.x, position.y, position.z),
            ["yaw"] = yaw
        })
    };

    internal static string Identifier(string value, string field)
    {
        if (value.Length is < 1 or > 128 ||
            !value.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-' or '_'))
            throw new InvalidDataException($"'{field}' needs 1–128 ASCII letters, digits, periods, hyphens or underscores.");
        return value;
    }

    private static Version ReadVersion(JObject json, string field)
    {
        string value = StationFile.Name(json, field);
        if (!value.All(c => c is >= '0' and <= '9' or '.') || !System.Version.TryParse(value, out Version? version))
            throw new InvalidDataException($"'{field}' needs a dotted numeric version.");
        return new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
    }

    private static float OptionalNumber(JObject entry, string field, float fallback) =>
        entry.TryGetValue(field, out JToken? token) ? StationFile.Number(token, field) : fallback;
}
