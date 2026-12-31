using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace MapBuilder;

internal static class NativeSavedStation
{
    internal static (StationDraft Draft, Guid? Airlock) Open(string directory, string saveName, string stationName,
        IReadOnlyList<StockAsset> catalog)
    {
        if (string.IsNullOrEmpty(saveName) || Path.GetFileName(saveName) != saveName)
            throw new IOException("Enter a campaign save filename.");

        string save = Path.Combine(directory, saveName);
        string vanilla = File.ReadAllText(save + ".json");
        string sidecarPath = save + ".mapbuilder";
        JToken? placements;
        JArray? objects;
        if (File.Exists(sidecarPath))
        {
            using StreamReader reader = File.OpenText(sidecarPath);
            JObject sidecar = StationFile.ReadJson(reader);
            using SHA256 hash = SHA256.Create();
            string fingerprint = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(vanilla))).Replace("-", "");
            if (!fingerprint.Equals((string?)sidecar["vanillaFingerprint"], StringComparison.OrdinalIgnoreCase))
                throw new IOException("The station sidecar does not match the saved campaign.");
            placements = sidecar;
            objects = sidecar["objectsData"] as JArray;
        }
        else
        {
            placements = CampaignStationRecords.ReadPropertyToken(vanilla, CampaignStationRecords.SaveProperty);
            objects = CampaignStationRecords.ReadPropertyToken(vanilla, "ObjectsData") as JArray;
        }
        if (placements == null) throw new IOException("The campaign contains no Map Builder placements.");

        CampaignSaveRecords records = CampaignStationRecords.Decode(placements, cloneTokens: false);
        foreach (CampaignPlacementRecord placement in records.Stations)
        {
            if (placement.Prefab is not { } prefab ||
                !string.Equals(placement.Name, stationName, StringComparison.OrdinalIgnoreCase)) continue;
            ApplyFurniture(prefab, placement, objects);
            return (StationFile.Read(prefab, catalog), placement.Airlock);
        }
        throw new IOException($"The save has no station named '{stationName}'.");
    }

    private static void ApplyFurniture(JObject prefab, CampaignPlacementRecord placement, JArray? objects)
    {
        if (objects == null || placement.Furniture.Count == 0 || prefab["modules"] is not JArray modules) return;

        var roomIds = new Dictionary<uint, Guid>();
        foreach (var room in placement.Rooms) roomIds.Add(room.Value, room.Key);

        var furniture = new Dictionary<uint, JObject>();
        foreach (JToken item in objects)
        {
            if (item is JObject record && (string?)record["$type"] == "Space.Data.FurnitureData, Assembly-CSharp" &&
                (uint?)record["ID"] is { } id) furniture.Add(id, record);
        }

        foreach (JToken item in modules)
        {
            if (item is not JObject module || !Guid.TryParse((string?)module["id"], out Guid moduleId) ||
                !placement.Furniture.TryGetValue(moduleId, out uint id) || !furniture.TryGetValue(id, out JObject record) ||
                (uint?)record["ParentRoomID"] is not { } room || !roomIds.TryGetValue(room, out Guid roomId) ||
                record["GameObjectData"] is not JObject pose) continue;

            // Campaign rooms and their content share the station layout origin.
            module["roomId"] = roomId.ToString("D");
            module["shared"] = false;
            module["position"] = new JArray(Number("PosX"), Number("PosY"), Number("PosZ"));
            module["rotation"] = new JArray(Number("RotX"), Number("RotY"), Number("RotZ"), Number("RotW"));

            float Number(string key) => (float?)pose[key] ?? throw new IOException($"Furniture record {id} has no {key}.");
        }
    }
}
