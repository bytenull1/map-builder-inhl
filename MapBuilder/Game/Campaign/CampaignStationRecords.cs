using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

internal static partial class CampaignStationRecords
{
    private static readonly ConditionalWeakTable<SaveData, CampaignSaveRecords> Records = new();

    internal static CampaignSaveRecords? SavedPlacements(SaveData save) =>
        Records.TryGetValue(save, out CampaignSaveRecords data) ? data : null;

    internal static void ReadPlacements(SaveData save, JToken? token, bool cloneTokens = true)
    {
        if (token != null) Records.Add(save, Decode(token, cloneTokens));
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
}
