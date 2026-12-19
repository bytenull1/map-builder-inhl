using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Space;
using Space.Data;

namespace MapBuilder;

internal static class CampaignStationRemoval
{
    private const string Pending = "pendingRemoval";
    private const string RemovedPackStations = "removedPackStations";

    internal readonly record struct Entry(uint Id, string Name, bool Pending);

    internal static Entry[] Entries(SaveData save) => Placements(save)
        .Select(record => new Entry(record.Value<uint>("objectId"), record.Value<string>("name")!, IsPending(record)))
        .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    internal static void SetPending(GameManager game, SaveData save, uint id, bool pending)
    {
        JObject record = Placements(save).SingleOrDefault(record => record.Value<uint>("objectId") == id)
            ?? throw new InvalidDataException("This campaign placement is no longer available.");
        if (!pending)
        {
            record.Remove(Pending);
            return;
        }

        string name = record.Value<string>("name")!;
        var autopilot = game.PlayerShip.Autopilot;
        if (autopilot.Busy || string.Equals(autopilot.DockedStation, name, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Finish flight or docking and undock from this station first.");
        var (rooms, atmospheres) = ReferenceIds(record);
        foreach (Player player in Players.All)
        {
            if ((player.CurrentRoom != null && rooms.Contains(player.CurrentRoom.EditorID)) ||
                (player.CurrentEnvironment != null && atmospheres.Contains(player.CurrentEnvironment.EditorID)))
                throw new InvalidDataException("Return to the ship before removing this station.");
        }
        record[Pending] = true;
    }

    // Apply during load, before the station and its native room and map objects exist.
    internal static void FinishPending(SaveData save, Action<string> info, Action<string> warning)
    {
        if (CampaignStationRecords.SavedPlacements(save) is not { } records) return;
        foreach (JObject record in Placements(save).Where(IsPending).ToArray())
        {
            string name = record.Value<string>("name")!;
            record.Remove(Pending);
            string? problem;
            try { problem = RemovalProblem(save, record, name); }
            catch (Exception error) when (error is InvalidDataException or ArgumentException or FormatException or
                OverflowException or InvalidCastException)
            {
                warning($"[campaign] Kept '{name}' because its removal references could not be read: {error.Message}");
                continue;
            }
            if (problem != null)
            {
                warning($"[campaign] Kept '{name}' because {problem}");
                continue;
            }

            if (ReadIdentity(record) is { } identity)
            {
                JArray removed = records[RemovedPackStations] as JArray ?? new JArray();
                if (removed.Parent == null) records[RemovedPackStations] = removed;
                if (!removed.OfType<JObject>().Any(entry => ReadIdentity(entry)?.ComparisonKey == identity.ComparisonKey))
                {
                    removed.Add(new JObject
                    {
                        ["sourcePackId"] = identity.PackId,
                        ["stationKey"] = identity.StationKey
                    });
                }
            }
            record.Remove();
            info($"[campaign] Removed '{name}' from this campaign.");
        }
    }

    internal static IEnumerable<PackIdentity> SuppressedPacks(JObject? records) =>
        records?[RemovedPackStations] is JArray removed
            ? removed.OfType<JObject>().Select(ReadIdentity).OfType<PackIdentity>()
            : [];

    internal static bool HasSuppressedPacks(JObject records) => records[RemovedPackStations] is JArray { Count: > 0 };

    internal static PackIdentity? ReadIdentity(JObject record) =>
        record["sourcePackId"] is JValue { Type: JTokenType.String, Value: string packId } &&
        record["stationKey"] is JValue { Type: JTokenType.String, Value: string stationKey }
            ? new PackIdentity(packId, stationKey) : null;

    private static IEnumerable<JObject> Placements(SaveData save) =>
        CampaignStationRecords.SavedPlacements(save)?["stations"] is JArray stations
            ? stations.OfType<JObject>().Where(record =>
                record["name"] is JValue { Type: JTokenType.String, Value: string } &&
                record["objectId"] is JValue { Type: JTokenType.Integer } id &&
                uint.TryParse(id.ToString(CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            : [];

    private static bool IsPending(JObject record) =>
        record[Pending] is JValue { Type: JTokenType.Boolean, Value: true };

    private static (HashSet<uint> Rooms, HashSet<uint> Atmospheres) ReferenceIds(JObject record)
    {
        if (record["rooms"] is not JObject entries || entries.Count == 0)
            throw new InvalidDataException("The placement has no saved room IDs.");
        var rooms = entries.Properties().Select(room => (uint)room.Value).ToHashSet();
        if (record.Value<uint?>(CampaignStationRecords.LooseItemExteriorProperty) is { } exterior) rooms.Add(exterior);
        uint atmosphere = record.Value<uint?>("atmosphereId")
            ?? throw new InvalidDataException("The placement has no saved atmosphere ID.");
        HashSet<uint> atmospheres = [atmosphere];
        if (CampaignEvaExterior.ReadIds(record) is { } eva)
        {
            rooms.Add(eva.Room);
            atmospheres.Add(eva.Atmosphere);
        }
        return (rooms, atmospheres);
    }

    private static string? RemovalProblem(SaveData save, JObject record, string name)
    {
        if (string.Equals(save.dockedStation, name, StringComparison.OrdinalIgnoreCase))
            return "the saved ship is docked there. Undock and schedule removal again.";
        if (CampaignEvaExterior.HasAmbiguousLegacyIds(record) &&
            (save.Players.Any(CampaignEvaExterior.IsLegacyPlayer) ||
                save.objectsData.OfType<GrabbableData>().Any(CampaignEvaExterior.IsLegacyItem)))
            return "an older save still has EVA references that could belong to this station. Clear them and schedule removal again.";
        var (rooms, atmospheres) = ReferenceIds(record);
        if (save.Players.Any(player => rooms.Contains(player.currentRoomID) || atmospheres.Contains(player.currentEnvironmentID)))
            return "a saved player is still there. Return to the ship and schedule removal again.";
        if (save.objectsData.OfType<GrabbableData>().Any(item => !item.isDestroyed && rooms.Contains(item.parentRoomID)))
            return "saved loose items still use its rooms. Clear those items and schedule removal again.";
        if (record[CampaignStationRecords.LooseItemsProperty] is JObject slots &&
            slots.Properties().Any(slot => save.GetObjectData((uint)slot.Value) is GrabbableData { isDestroyed: false }))
            return "station-owned items still use its prefab to load. Remove those items in-game before scheduling removal again.";
        return null;
    }
}
