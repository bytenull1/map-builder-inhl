using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

internal sealed class CampaignSaveRecords
{
    internal List<CampaignPlacementRecord> Stations { get; } = [];
    internal List<PackIdentity> RemovedPackStations { get; } = [];
    internal bool PendingRemovalChecked { get; set; }
    internal bool HasData => Stations.Count > 0 || RemovedPackStations.Count > 0;
}

internal sealed class CampaignPlacementRecord
{
    internal string? Name { get; set; }
    internal Vector3? Position { get; set; }
    internal float? Yaw { get; set; }
    internal bool AlignFlightPlane { get; set; }
    internal Guid? Airlock { get; set; }
    internal string? RawAirlock { get; set; }
    internal uint? ObjectId { get; set; }
    internal uint? AtmosphereId { get; set; }
    internal Dictionary<Guid, uint> Rooms { get; } = [];
    internal bool HasInvalidRooms { get; set; }
    internal JObject? Prefab { get; set; }
    internal PackIdentity? SourcePack { get; set; }
    internal bool PendingRemoval { get; set; }
    internal (uint Room, uint Atmosphere)? EvaExteriorIds { get; set; }
    internal bool IncompleteEvaIds { get; set; }
    internal bool AmbiguousLegacyEva { get; set; }
    internal uint? LooseItemExteriorId { get; set; }
    internal Dictionary<Guid, uint> LooseItems { get; } = [];
    internal Dictionary<Guid, uint> LockerContents { get; } = [];
    internal Dictionary<Guid, uint> Furniture { get; } = [];
    internal JToken? RawFallback { get; set; }

    internal bool HasEvaAirlock() =>
        Prefab?["modules"] is JArray modules &&
        modules.OfType<JObject>().Any(module =>
            module["assetId"] is JValue { Type: JTokenType.String, Value: string id } &&
            StockCatalog.IsEvaAirlock(id));
}

internal static class CampaignStationRecords
{
    internal const string SaveProperty = "MapBuilderStations";
    internal const string LooseItemExteriorProperty = "looseItemExteriorId";
    internal const string LooseItemsProperty = "looseItems";
    internal const string LockerContentsProperty = "lockerContents";
    internal const string FurnitureProperty = "furniture";
    internal const string PendingRemovalProperty = "pendingRemoval";
    internal const string RemovedPackStationsProperty = "removedPackStations";
    private const int Version = 1;
    private static readonly ConditionalWeakTable<SaveData, CampaignSaveRecords> Records = new();

    internal static CampaignSaveRecords? SavedPlacements(SaveData save) =>
        Records.TryGetValue(save, out CampaignSaveRecords data) ? data : null;

    internal static JToken? ReadPropertyToken(string json, string propertyName)
    {
        using var text = new StringReader(json);
        using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None };
        if (!reader.Read() || reader.TokenType != JsonToken.StartObject) return null;
        while (reader.Read())
        {
            if (reader.TokenType == JsonToken.EndObject) return null;
            if (reader.TokenType != JsonToken.PropertyName) continue;
            bool match = string.Equals(reader.Value as string, propertyName, StringComparison.Ordinal);
            if (!reader.Read()) return null;
            if (match) return JToken.ReadFrom(reader);
            reader.Skip();
        }
        return null;
    }

    internal static void ReadPlacements(SaveData save, JToken? token, bool cloneTokens = true)
    {
        if (token == null) return;
        if (token is not JObject data || (int?)data["version"] != Version || data["stations"] is not JArray stations)
            throw new InvalidDataException("Unsupported Map Builder campaign station data.");

        var records = new CampaignSaveRecords();
        foreach (JToken entry in stations)
            records.Stations.Add(ReadRecord(entry, cloneTokens));

        if (data[RemovedPackStationsProperty] is JArray removed)
        {
            foreach (JObject entry in removed.OfType<JObject>())
            {
                if (ReadIdentity(entry) is { } identity)
                    records.RemovedPackStations.Add(identity);
            }
        }
        Records.Add(save, records);
    }

    internal static JObject WritePlacements(CampaignSaveRecords records)
    {
        var result = new JObject
        {
            ["version"] = Version,
            ["stations"] = new JArray(records.Stations.Select(WriteRecord))
        };
        if (records.RemovedPackStations.Count > 0)
        {
            result[RemovedPackStationsProperty] = new JArray(records.RemovedPackStations.Select(identity => new JObject
            {
                ["sourcePackId"] = identity.PackId,
                ["stationKey"] = identity.StationKey
            }));
        }
        return result;
    }

    internal static IEnumerable<string> SavedAssetIds(SaveData save)
    {
        if (SavedPlacements(save) is not { } records) yield break;
        foreach (CampaignPlacementRecord record in records.Stations)
        {
            JToken? root = record.RawFallback ?? record.Prefab;
            if (root is JContainer container)
            {
                foreach (JValue token in container.DescendantsAndSelf().OfType<JValue>())
                {
                    if (token.Value is string id) yield return id;
                }
            }
            else if (root is JValue { Value: string singleId })
            {
                yield return singleId;
            }
        }
    }

    internal static bool SavedNameTaken(SaveData save, string name) =>
        SavedPlacements(save) is { } saved &&
        saved.Stations.Any(record => record.Name != null &&
            string.Equals(record.Name, name, StringComparison.OrdinalIgnoreCase));

    internal static string[] StationNamesUsingPrefab(SaveData save, Guid prefabId)
    {
        if (SavedPlacements(save) is not { } saved) return [];
        return saved.Stations
            .Where(record => record.RawFallback == null && record.Prefab?["stationId"] is JValue
            { Type: JTokenType.String, Value: string raw } &&
                Guid.TryParseExact(raw, "D", out Guid id) && id == prefabId)
            .Select(record => record.Name ?? "<unnamed>")
            .ToArray();
    }

    internal static (CampaignSaveRecords Records, CampaignPlacementRecord Placement, uint StationId, uint AtmosphereId,
        Dictionary<Guid, uint> RoomIds)
        Prepare(SaveData save, StationDraft draft, Guid airlock, string name, Vector3 position, float yaw, PackIdentity? pack)
    {
        CampaignSaveRecords records = Records.GetValue(save, _ => new CampaignSaveRecords());
        uint stationId = save.NextFreeID;
        uint atmosphereId = save.NextFreeID;
        var roomIds = draft.Rooms.Keys.ToDictionary(id => id, _ => save.NextFreeID);
        var placement = new CampaignPlacementRecord
        {
            Name = name,
            Position = position,
            Yaw = yaw,
            AlignFlightPlane = true,
            Airlock = airlock,
            RawAirlock = airlock.ToString("D"),
            ObjectId = stationId,
            AtmosphereId = atmosphereId,
            Prefab = StationFile.Record(draft, draft.Name),
            SourcePack = pack
        };
        foreach (KeyValuePair<Guid, uint> room in roomIds)
            placement.Rooms[room.Key] = room.Value;
        return (records, placement, stationId, atmosphereId, roomIds);
    }

    internal static (StationDraft Draft, Vector3 Position, float Yaw, Guid Airlock, uint Id, uint Atmosphere,
        Dictionary<Guid, uint> Rooms) ReadPlacement(GameManager game, SaveData save, CampaignPlacementRecord placement,
        IReadOnlyList<StockAsset> catalog, StationDraft? prefab = null, Func<uint, bool>? sceneHasId = null)
    {
        if (placement.Prefab == null)
            throw new InvalidDataException("Missing campaign station prefab snapshot.");
        StationDraft draft = prefab ?? StationFile.Read(placement.Prefab, catalog);
        if (placement.Position is not { } position || placement.Yaw is not { } yaw ||
            !float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z) ||
            !float.IsFinite(yaw) || position == Vector3.zero)
            throw new InvalidDataException("Invalid campaign position or yaw.");
        Guid airlock = placement.Airlock ?? Guid.Parse(placement.RawAirlock ?? "");
        if (placement.ObjectId is not { } id || placement.AtmosphereId is not { } atmosphere || placement.HasInvalidRooms)
            throw new InvalidDataException("Invalid campaign station IDs.");
        var rooms = new Dictionary<Guid, uint>(placement.Rooms);
        uint[] ids = [id, atmosphere, .. rooms.Values];
        if (rooms.Count != draft.Rooms.Count || draft.Rooms.Keys.Any(room => !rooms.ContainsKey(room)) ||
            ids.Distinct().Count() != ids.Length || ids.Any(value => value < 1000000 ||
                (sceneHasId != null ? sceneHasId(value) : game.FindObjectByID(value) != null) ||
                save.GetObjectData(value) != null))
            throw new InvalidDataException("Campaign station IDs conflict with this save.");
        return (draft, position, yaw, airlock, id, atmosphere, rooms);
    }

    private static CampaignPlacementRecord ReadRecord(JToken token, bool cloneTokens)
    {
        if (token is not JObject obj)
            return new CampaignPlacementRecord { RawFallback = cloneTokens ? token.DeepClone() : token };

        var record = new CampaignPlacementRecord
        {
            Name = obj["name"] is JValue { Type: JTokenType.String, Value: string name } ? name : null,
            AlignFlightPlane = obj["alignFlightPlane"] is JValue { Type: JTokenType.Boolean, Value: true },
            PendingRemoval = obj[PendingRemovalProperty] is JValue { Type: JTokenType.Boolean, Value: true },
            AmbiguousLegacyEva = obj[CampaignEvaExterior.AmbiguousProperty] is JValue { Type: JTokenType.Boolean, Value: true },
            SourcePack = ReadIdentity(obj)
        };

        if (obj["position"] is { } positionToken)
        {
            if (positionToken is JArray { Count: 3 } xyz &&
                TryReadFloat(xyz[0], out float x) && TryReadFloat(xyz[1], out float y) && TryReadFloat(xyz[2], out float z))
                record.Position = new Vector3(x, y, z);
            else
                return new CampaignPlacementRecord { RawFallback = obj.DeepClone() };
        }

        if (obj["yaw"] is { } yawToken)
        {
            if (TryReadFloat(yawToken, out float yaw)) record.Yaw = yaw;
            else return new CampaignPlacementRecord { RawFallback = obj.DeepClone() };
        }

        if (obj["airlock"] is { } airlockToken)
        {
            if (airlockToken is JValue { Type: JTokenType.String, Value: string rawAirlock })
            {
                record.RawAirlock = rawAirlock;
                if (Guid.TryParse(rawAirlock, out Guid airlock)) record.Airlock = airlock;
            }
            else if (airlockToken.Type != JTokenType.Null)
            {
                return new CampaignPlacementRecord { RawFallback = obj.DeepClone() };
            }
        }

        if (TryReadUInt(obj["objectId"], out uint objectId)) record.ObjectId = objectId;
        if (TryReadUInt(obj["atmosphereId"], out uint atmosphereId)) record.AtmosphereId = atmosphereId;

        if (obj["rooms"] is { } roomsToken)
        {
            if (roomsToken is JObject roomsObj)
            {
                foreach (JProperty room in roomsObj.Properties())
                {
                    if (Guid.TryParse(room.Name, out Guid roomId) && TryReadUInt(room.Value, out uint nativeId))
                        record.Rooms[roomId] = nativeId;
                    else
                        record.HasInvalidRooms = true;
                }
            }
            else if (roomsToken.Type != JTokenType.Null)
            {
                record.HasInvalidRooms = true;
            }
        }

        if (obj["prefab"] is { } prefabToken)
        {
            if (prefabToken is JObject prefabObj) record.Prefab = cloneTokens ? (JObject)prefabObj.DeepClone() : prefabObj;
            else if (prefabToken.Type != JTokenType.Null)
                return new CampaignPlacementRecord { RawFallback = cloneTokens ? obj.DeepClone() : obj };
        }

        JToken? evaRoom = obj[CampaignEvaExterior.RoomProperty];
        JToken? evaAtmosphere = obj[CampaignEvaExterior.AtmosphereProperty];
        if (evaRoom != null || evaAtmosphere != null)
        {
            if (TryReadUInt(evaRoom, out uint evaRoomId) && TryReadUInt(evaAtmosphere, out uint evaAtmosphereId))
                record.EvaExteriorIds = (evaRoomId, evaAtmosphereId);
            else
                record.IncompleteEvaIds = true;
        }

        if (obj[LooseItemExteriorProperty] is { } exteriorToken)
        {
            if (TryReadUInt(exteriorToken, out uint exteriorId)) record.LooseItemExteriorId = exteriorId;
            else if (exteriorToken.Type != JTokenType.Null)
                return new CampaignPlacementRecord { RawFallback = obj.DeepClone() };
        }

        if (!TryReadGuidUIntMap(obj[LooseItemsProperty], record.LooseItems) ||
            !TryReadGuidUIntMap(obj[LockerContentsProperty], record.LockerContents) ||
            !TryReadGuidUIntMap(obj[FurnitureProperty], record.Furniture))
            return new CampaignPlacementRecord { RawFallback = obj.DeepClone() };

        return record;
    }

    private static JToken WriteRecord(CampaignPlacementRecord record)
    {
        if (record.RawFallback != null) return record.RawFallback.DeepClone();

        var obj = new JObject();
        if (record.Name != null) obj["name"] = record.Name;
        if (record.Position is { } pos) obj["position"] = new JArray(pos.x, pos.y, pos.z);
        if (record.Yaw is { } yaw) obj["yaw"] = yaw;
        if (record.AlignFlightPlane) obj["alignFlightPlane"] = true;
        if (record.Airlock is { } airlock) obj["airlock"] = airlock.ToString("D");
        else if (record.RawAirlock != null) obj["airlock"] = record.RawAirlock;
        if (record.ObjectId is { } objectId) obj["objectId"] = objectId;
        if (record.AtmosphereId is { } atmosphereId) obj["atmosphereId"] = atmosphereId;
        if (record.Rooms.Count > 0)
            obj["rooms"] = new JObject(record.Rooms.Select(room => new JProperty(room.Key.ToString("D"), room.Value)));
        if (record.Prefab != null) obj["prefab"] = record.Prefab.DeepClone();
        if (record.SourcePack is { } source)
        {
            obj["sourcePackId"] = source.PackId;
            obj["stationKey"] = source.StationKey;
        }
        if (record.PendingRemoval) obj[PendingRemovalProperty] = true;
        if (record.EvaExteriorIds is { } eva)
        {
            obj[CampaignEvaExterior.RoomProperty] = eva.Room;
            obj[CampaignEvaExterior.AtmosphereProperty] = eva.Atmosphere;
        }
        if (record.AmbiguousLegacyEva) obj[CampaignEvaExterior.AmbiguousProperty] = true;
        if (record.LooseItemExteriorId is { } exterior) obj[LooseItemExteriorProperty] = exterior;
        if (record.LooseItems.Count > 0)
            obj[LooseItemsProperty] = new JObject(record.LooseItems.Select(item => new JProperty(item.Key.ToString("D"), item.Value)));
        if (record.LockerContents.Count > 0)
            obj[LockerContentsProperty] = new JObject(record.LockerContents.Select(item => new JProperty(item.Key.ToString("D"), item.Value)));
        if (record.Furniture.Count > 0)
            obj[FurnitureProperty] = new JObject(record.Furniture.Select(item => new JProperty(item.Key.ToString("D"), item.Value)));
        return obj;
    }

    private static PackIdentity? ReadIdentity(JObject record) =>
        record["sourcePackId"] is JValue { Type: JTokenType.String, Value: string packId } &&
        record["stationKey"] is JValue { Type: JTokenType.String, Value: string stationKey }
            ? new PackIdentity(packId, stationKey) : null;

    private static bool TryReadGuidUIntMap(JToken? token, Dictionary<Guid, uint> target)
    {
        if (token == null || token.Type == JTokenType.Null) return true;
        if (token is not JObject obj) return false;
        foreach (JProperty entry in obj.Properties())
        {
            if (!Guid.TryParse(entry.Name, out Guid id) || !TryReadUInt(entry.Value, out uint value))
                return false;
            target[id] = value;
        }
        return true;
    }

    private static bool TryReadUInt(JToken? token, out uint value)
    {
        if (token is JValue { Type: JTokenType.Integer } integer &&
            uint.TryParse(integer.ToString(CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            return true;
        value = 0;
        return false;
    }

    private static bool TryReadFloat(JToken? token, out float value)
    {
        if (token?.Type is JTokenType.Integer or JTokenType.Float)
        {
            value = (float)token;
            return true;
        }
        value = 0f;
        return false;
    }
}
