using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

internal static class CampaignStationRecords
{
    internal const string SaveProperty = "MapBuilderStations";
    internal const string LooseItemExteriorProperty = "looseItemExteriorId";
    internal const string LooseItemsProperty = "looseItems";
    private const int Version = 1;
    private static readonly ConditionalWeakTable<SaveData, JObject> Records = new();

    internal static JObject? SavedPlacements(SaveData save) => Records.TryGetValue(save, out JObject data) ? data : null;

    internal static void ReadPlacements(SaveData save, JToken? token)
    {
        if (token == null) return;
        if (token is not JObject data || (int?)data["version"] != Version || data["stations"] is not JArray)
            throw new InvalidDataException("Unsupported Map Builder campaign station data.");
        Records.Add(save, data);
    }

    internal static bool SavedNameTaken(SaveData save, string name) => SavedPlacements(save)?["stations"] is JArray saved &&
        saved.OfType<JObject>().Any(record => record["name"] is JValue { Type: JTokenType.String, Value: string savedName } &&
            string.Equals(savedName, name, StringComparison.OrdinalIgnoreCase));

    internal static (JArray Stations, JObject Placement, uint StationId, uint AtmosphereId, Dictionary<Guid, uint> RoomIds)
        Prepare(SaveData save, StationDraft draft, Guid airlock, string name, Vector3 position, float yaw, PackIdentity? pack)
    {
        JObject records = Records.GetValue(save, _ => new JObject { ["version"] = Version, ["stations"] = new JArray() });
        var stations = (JArray)records["stations"]!;
        uint stationId = save.NextFreeID;
        uint atmosphereId = save.NextFreeID;
        var roomIds = draft.Rooms.Keys.ToDictionary(id => id, _ => save.NextFreeID);
        var placement = new JObject
        {
            ["name"] = name,
            ["position"] = new JArray(position.x, position.y, position.z),
            ["yaw"] = yaw,
            ["alignFlightPlane"] = true,
            ["airlock"] = airlock.ToString("D"),
            ["objectId"] = stationId,
            ["atmosphereId"] = atmosphereId,
            ["rooms"] = new JObject(roomIds.Select(room => new JProperty(room.Key.ToString("D"), room.Value))),
            ["prefab"] = StationFile.Record(draft, draft.Name)
        };
        if (pack is { } source)
        {
            placement["sourcePackId"] = source.PackId;
            placement["stationKey"] = source.StationKey;
        }
        return (stations, placement, stationId, atmosphereId, roomIds);
    }

    internal static (StationDraft Draft, Vector3 Position, float Yaw, Guid Airlock, uint Id, uint Atmosphere,
        Dictionary<Guid, uint> Rooms) ReadPlacement(GameManager game, SaveData save, JObject placement, IReadOnlyList<StockAsset> catalog)
    {
        var draft = StationFile.Read((JObject)placement["prefab"]!, catalog);
        var xyz = (JArray)placement["position"]!;
        var position = new Vector3((float)xyz[0], (float)xyz[1], (float)xyz[2]);
        float yaw = placement.Value<float>("yaw");
        if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z) ||
            !float.IsFinite(yaw) || position == Vector3.zero)
            throw new InvalidDataException("Invalid campaign position or yaw.");
        Guid airlock = Guid.Parse(placement.Value<string>("airlock") ?? "");
        uint id = placement.Value<uint>("objectId");
        uint atmosphere = placement.Value<uint>("atmosphereId");
        var rooms = ((JObject)placement["rooms"]!).Properties()
            .ToDictionary(room => Guid.Parse(room.Name), room => (uint)room.Value);
        uint[] ids = [id, atmosphere, .. rooms.Values];
        if (rooms.Count != draft.Rooms.Count || draft.Rooms.Keys.Any(room => !rooms.ContainsKey(room)) ||
            ids.Distinct().Count() != ids.Length || ids.Any(value => value < 1000000 ||
                game.FindObjectByID(value) != null || save.GetObjectData(value) != null))
            throw new InvalidDataException("Campaign station IDs conflict with this save.");
        return (draft, position, yaw, airlock, id, atmosphere, rooms);
    }
}
