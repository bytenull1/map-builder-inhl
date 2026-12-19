using System.Collections.Generic;
using System.IO;
using System.Linq;
using Space.Data;

namespace MapBuilder;

internal static class CampaignEvaExterior
{
    internal const string RoomProperty = "evaRoomId";
    internal const string AtmosphereProperty = "evaAtmosphereId";
    internal const string AmbiguousProperty = "ambiguousLegacyEva";
    internal const uint LegacyRoomId = uint.MaxValue - 10000u;
    internal const uint LegacyAtmosphereId = LegacyRoomId - 1u;

    internal static (uint Room, uint Atmosphere)? ReadIds(CampaignPlacementRecord placement)
    {
        if (placement.IncompleteEvaIds)
            throw new InvalidDataException("The placement has incomplete EVA exterior IDs.");
        return placement.EvaExteriorIds;
    }

    internal static void WriteIds(CampaignPlacementRecord placement, (uint Room, uint Atmosphere) ids)
    {
        placement.EvaExteriorIds = ids;
        placement.IncompleteEvaIds = false;
    }

    internal static bool HasAmbiguousLegacyIds(CampaignPlacementRecord placement) => placement.AmbiguousLegacyEva;

    internal static bool IsLegacyPlayer(PlayerData player) =>
        player.currentRoomID == LegacyRoomId || player.currentEnvironmentID == LegacyAtmosphereId;

    internal static bool IsLegacyItem(GrabbableData item) => !item.isDestroyed && item.parentRoomID == LegacyRoomId;

    internal static void Migrate(SaveData save, IReadOnlyList<CampaignPlacementRecord> stations)
    {
        PlayerData[] players = (save.Players ?? []).Where(IsLegacyPlayer).ToArray();
        GrabbableData[] items = save.objectsData.OfType<GrabbableData>().Where(IsLegacyItem).ToArray();
        if (players.Length == 0 && items.Length == 0) return;

        // Old exteriors all shared the same IDs. Preserve unresolved references when ownership cannot be inferred.
        CampaignPlacementRecord[] candidates = stations.Where(placement => placement.RawFallback == null &&
            (placement.AmbiguousLegacyEva ||
                (placement.EvaExteriorIds == null && !placement.IncompleteEvaIds && placement.HasEvaAirlock()))).ToArray();
        if (candidates.Length != 1 || candidates[0].AmbiguousLegacyEva)
        {
            foreach (CampaignPlacementRecord candidate in candidates) candidate.AmbiguousLegacyEva = true;
            return;
        }

        (uint Room, uint Atmosphere) ids = (save.NextFreeID, save.NextFreeID);
        WriteIds(candidates[0], ids);
        foreach (PlayerData player in players)
        {
            if (player.currentRoomID == LegacyRoomId) player.currentRoomID = ids.Room;
            if (player.currentEnvironmentID == LegacyAtmosphereId) player.currentEnvironmentID = ids.Atmosphere;
        }
        foreach (GrabbableData item in items) item.parentRoomID = ids.Room;
    }
}
