using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Space;
using Space.Data;

namespace MapBuilder;

internal static class CampaignStationRemoval
{
    internal readonly record struct Entry(uint Id, string Name, bool Pending);

    // Placements filters out records without an object ID or name.
    internal static Entry[] Entries(SaveData save) => Placements(save)
        .Select(record => new Entry(record.ObjectId!.Value, record.Name!, record.PendingRemoval))
        .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    internal static void SetPending(GameManager game, SaveData save, uint id, bool pending)
    {
        CampaignPlacementRecord record = Placements(save).SingleOrDefault(candidate => candidate.ObjectId == id)
            ?? throw new InvalidDataException("This campaign placement is no longer available.");
        if (!pending)
        {
            record.PendingRemoval = false;
            return;
        }

        string name = record.Name!; // Placements excludes unnamed records.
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
        record.PendingRemoval = true;
    }

    // Apply during load, before the station and its native room and map objects exist.
    internal static void FinishPending(SaveData save, Action<string> info, Action<string> warning)
    {
        if (CampaignStationRecords.SavedPlacements(save) is not { } records) return;
        foreach (CampaignPlacementRecord record in Placements(save).Where(candidate => candidate.PendingRemoval).ToArray())
        {
            string name = record.Name!; // Placements excludes unnamed records.
            record.PendingRemoval = false;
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

            if (record.SourcePack is { } identity &&
                !records.RemovedPackStations.Any(entry => PackIdentity.IgnoreCaseComparer.Equals(entry, identity)))
                records.RemovedPackStations.Add(identity);
            records.Stations.Remove(record);
            info($"[campaign] Removed '{name}' from this campaign.");
        }
    }

    internal static IEnumerable<PackIdentity> SuppressedPacks(CampaignSaveRecords? records) =>
        records?.RemovedPackStations ?? [];

    internal static bool HasSuppressedPacks(CampaignSaveRecords records) => records.RemovedPackStations.Count > 0;

    private static IEnumerable<CampaignPlacementRecord> Placements(SaveData save) =>
        CampaignStationRecords.SavedPlacements(save) is { } records
            ? records.Stations.Where(record => record.RawFallback == null && record.Name != null && record.ObjectId.HasValue)
            : [];

    private static (HashSet<uint> Rooms, HashSet<uint> Atmospheres) ReferenceIds(CampaignPlacementRecord record)
    {
        if (record.HasInvalidRooms || record.Rooms.Count == 0)
            throw new InvalidDataException("The placement has no saved room IDs.");
        var rooms = record.Rooms.Values.ToHashSet();
        if (record.LooseItemExteriorId is { } exterior) rooms.Add(exterior);
        uint atmosphere = record.AtmosphereId
            ?? throw new InvalidDataException("The placement has no saved atmosphere ID.");
        HashSet<uint> atmospheres = [atmosphere];
        if (CampaignEvaExterior.ReadIds(record) is { } eva)
        {
            rooms.Add(eva.Room);
            atmospheres.Add(eva.Atmosphere);
        }
        return (rooms, atmospheres);
    }

    private static string? RemovalProblem(SaveData save, CampaignPlacementRecord record, string name)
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
        if (record.LooseItems.Values.Any(itemId => save.GetObjectData(itemId) is GrabbableData { isDestroyed: false }))
            return "station-owned items still use its prefab to load. Remove those items in-game before scheduling removal again.";
        return null;
    }
}
