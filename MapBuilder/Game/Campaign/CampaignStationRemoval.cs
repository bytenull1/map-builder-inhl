using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Space;
using Space.Data;

namespace MapBuilder;

internal static class CampaignStationRemoval
{
    internal readonly record struct Entry(uint Id, string Name, bool Pending, int LooseItemCount);
    private readonly record struct Problem(string Kind, string Message);
    private const int MaxWarningsPerKind = 3;

    // Placements filters out records without an object ID or name.
    internal static Entry[] Entries(SaveData save) => Placements(save)
        .Select(record => new Entry(record.ObjectId!.Value, record.Name!, record.PendingRemoval,
            BoundItemCount(save, record)))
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
        var warningCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        void Warn(Problem problem, string name)
        {
            int count = warningCounts.GetValueOrDefault(problem.Kind);
            warningCounts[problem.Kind] = count + 1;
            if (count < MaxWarningsPerKind)
            {
                warning($"[campaign] Kept '{name}' because {problem.Message} The removal remains scheduled for the next load.");
            }
            else if (count == MaxWarningsPerKind)
            {
                warning($"[campaign] Further scheduled station removals are waiting for the same reason: {problem.Message}");
            }
        }

        foreach (CampaignPlacementRecord record in Placements(save).Where(candidate => candidate.PendingRemoval).ToArray())
        {
            string name = record.Name!; // Placements excludes unnamed records.
            Problem? problem;
            HashSet<uint> rooms;
            try { problem = RemovalProblem(save, record, name, out rooms); }
            catch (Exception error) when (error is InvalidDataException or ArgumentException or FormatException or
                OverflowException or InvalidCastException)
            {
                Warn(new Problem("invalid", $"its removal references could not be read: {error.Message}."), name);
                continue;
            }
            if (problem is { } kept)
            {
                Warn(kept, name);
                continue;
            }

            int removedItems;
            try { removedItems = RemoveBoundItems(save, record, rooms); }
            catch (Exception error)
            {
                Warn(new Problem("items", $"its bound item records could not be cleared: {error.Message}."), name);
                continue;
            }
            if (record.SourcePack is { } identity &&
                !records.RemovedPackStations.Any(entry => PackIdentity.IgnoreCaseComparer.Equals(entry, identity)))
                records.RemovedPackStations.Add(identity);
            records.Stations.Remove(record);
            info($"[campaign] Removed '{name}' from this campaign. Applied scheduled removal; deleted {removedItems} saved item record(s) bound to its rooms.");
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

    private static Problem? RemovalProblem(SaveData save, CampaignPlacementRecord record, string name,
        out HashSet<uint> rooms)
    {
        rooms = [];
        if (string.Equals(save.dockedStation, name, StringComparison.OrdinalIgnoreCase))
            return new("dock", "the saved ship is docked there. Undock and save, then reload to retry.");
        if (CampaignEvaExterior.HasAmbiguousLegacyIds(record) &&
            (save.Players.Any(CampaignEvaExterior.IsLegacyPlayer) ||
                save.objectsData.OfType<GrabbableData>().Any(CampaignEvaExterior.IsLegacyItem)))
            return new("legacy",
                "an older save still has EVA references that could belong to this station. Return to the ship, save, and reload before retrying.");
        var (referenceRooms, atmospheres) = ReferenceIds(record);
        rooms = referenceRooms;
        HashSet<uint> roomIds = referenceRooms;
        if (save.Players.Any(player => roomIds.Contains(player.currentRoomID) || atmospheres.Contains(player.currentEnvironmentID)))
            return new("player", "a saved player is still there. Return to the ship, save, and reload to retry.");
        return null;
    }

    /// <summary>
    /// Removing a station deletes every saved item record bound to its rooms or authored item slots,
    /// including attachments and references held by equipment or inventories.
    /// </summary>
    private static int RemoveBoundItems(SaveData save, CampaignPlacementRecord record, HashSet<uint> rooms)
    {
        var owned = new HashSet<uint>();
        var removed = new HashSet<uint>();
        uint[] slots = [.. record.LooseItems.Values, .. record.LockerContents.Values];
        HashSet<uint> stationFurniture = record.Furniture.Values.ToHashSet();
        foreach (SaveObjectData data in save.objectsData.ToArray())
        {
            if (data is FurnitureData furniture &&
                (rooms.Contains(furniture.parentRoomID) || stationFurniture.Contains(furniture.ID)))
            {
                removed.Add(furniture.ID);
                continue;
            }
            if (data is not GrabbableData item) continue;
            if (!rooms.Contains(item.parentRoomID) && !slots.Contains(item.ID)) continue;
            owned.Add(item.ID);
            removed.Add(item.ID);
            if (item.attachedObjectID != 0) removed.Add(item.attachedObjectID);
        }
        if (removed.Count == 0) return 0;

        foreach (SaveObjectData data in save.objectsData.ToArray())
        {
            switch (data)
            {
                case ArrayInventoryData { items: { } slotsArray }:
                    for (int i = 0; i < slotsArray.Length; i++)
                        if (removed.Contains(slotsArray[i])) slotsArray[i] = 0;
                    break;
                case ListInventoryData { items: { } list }:
                    list.RemoveAll(removed.Contains);
                    break;
            }
        }
        void Clear(PlayerData? player)
        {
            if (player?.equipmentSystemData is not { } equipment) return;
            if (removed.Contains(equipment.suitID)) equipment.suitID = 0;
            if (removed.Contains(equipment.beltID)) equipment.beltID = 0;
            if (removed.Contains(equipment.backpackID)) equipment.backpackID = 0;
            if (removed.Contains(equipment.leftHandItemID)) equipment.leftHandItemID = 0;
            if (removed.Contains(equipment.rightHandItemID)) equipment.rightHandItemID = 0;
        }
        foreach (PlayerData player in save.Players ?? []) Clear(player);
        Clear(save.PlayerData);
        foreach (uint id in removed) save.RemoveObjectData(id);
        return owned.Count;
    }

    private static int BoundItemCount(SaveData save, CampaignPlacementRecord record)
    {
        var rooms = record.Rooms.Values.ToHashSet();
        if (record.LooseItemExteriorId is { } exterior) rooms.Add(exterior);
        if (record.IncompleteEvaIds) return 0;
        if (record.EvaExteriorIds is { } eva) rooms.Add(eva.Room);
        uint[] slots = [.. record.LooseItems.Values, .. record.LockerContents.Values];
        return save.objectsData.OfType<GrabbableData>()
            .Count(item => rooms.Contains(item.parentRoomID) || slots.Contains(item.ID));
    }
}
