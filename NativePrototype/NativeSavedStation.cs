using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace MapBuilder;

internal static class NativeSavedStation
{
    internal static StationDraft Open(string saveName, string stationName, IReadOnlyList<StockAsset> catalog)
    {
        if (string.IsNullOrEmpty(saveName) || Path.GetFileName(saveName) != saveName)
            throw new IOException("Load a named campaign save first.");

        string save = Path.Combine(SaveParser.SaveFilesPath, saveName);
        using StreamReader reader = File.OpenText(save + ".mapbuilder");
        JObject sidecar = StationFile.ReadJson(reader);
        using SHA256 hash = SHA256.Create();
        byte[] vanilla = Encoding.UTF8.GetBytes(File.ReadAllText(save + ".json"));
        string fingerprint = BitConverter.ToString(hash.ComputeHash(vanilla)).Replace("-", "");
        if ((int?)sidecar["version"] != 1 || !fingerprint.Equals((string?)sidecar["vanillaFingerprint"],
            StringComparison.OrdinalIgnoreCase) || sidecar["stations"] is not JArray placements)
            throw new IOException("The station sidecar does not match the saved campaign.");

        foreach (JToken placement in placements)
        {
            if (placement is not JObject entry || !string.Equals((string?)entry["name"], stationName, StringComparison.OrdinalIgnoreCase) ||
                entry["prefab"] is not JObject prefab) continue;
            ApplyFurniture(prefab, entry, sidecar["objectsData"] as JArray);
            return StationFile.Read(prefab, catalog);
        }
        throw new IOException($"The save has no station named '{stationName}'.");
    }

    private static void ApplyFurniture(JObject prefab, JObject placement, JArray? objects)
    {
        if (objects == null || placement["furniture"] is not JObject bindings ||
            placement["rooms"] is not JObject rooms || prefab["modules"] is not JArray modules) return;

        var roomIds = new Dictionary<uint, string>();
        foreach (JProperty room in rooms.Properties())
            if ((uint?)room.Value is { } id) roomIds.Add(id, room.Name);

        var furniture = new Dictionary<uint, JObject>();
        foreach (JToken item in objects)
        {
            if (item is JObject record && (string?)record["$type"] == "Space.Data.FurnitureData, Assembly-CSharp" &&
                (uint?)record["ID"] is { } id) furniture.Add(id, record);
        }

        foreach (JToken item in modules)
        {
            if (item is not JObject module || (string?)module["id"] is not { } moduleId ||
                (uint?)bindings[moduleId] is not { } id || !furniture.TryGetValue(id, out JObject record) ||
                (uint?)record["ParentRoomID"] is not { } room || !roomIds.TryGetValue(room, out string roomId) ||
                record["GameObjectData"] is not JObject pose) continue;

            // Campaign rooms and their content share the station layout origin.
            module["roomId"] = roomId;
            module["shared"] = false;
            module["position"] = new JArray(Number("PosX"), Number("PosY"), Number("PosZ"));
            module["rotation"] = new JArray(Number("RotX"), Number("RotY"), Number("RotZ"), Number("RotW"));

            float Number(string key) => (float?)pose[key] ?? throw new IOException($"Furniture record {id} has no {key}.");
        }
    }
}
