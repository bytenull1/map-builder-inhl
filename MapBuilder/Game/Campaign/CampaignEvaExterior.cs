using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Space.Data;

namespace MapBuilder;

internal static class CampaignEvaExterior
{
    internal const string RoomProperty = "evaRoomId";
    private const string AtmosphereProperty = "evaAtmosphereId";
    private const string AmbiguousProperty = "ambiguousLegacyEva";
    internal const uint LegacyRoomId = uint.MaxValue - 10000u;
    internal const uint LegacyAtmosphereId = LegacyRoomId - 1u;

    internal static (uint Room, uint Atmosphere)? ReadIds(JObject placement)
    {
        JToken? room = placement[RoomProperty];
        JToken? atmosphere = placement[AtmosphereProperty];
        if (room == null && atmosphere == null) return null;
        if (room?.Type != JTokenType.Integer || atmosphere?.Type != JTokenType.Integer)
            throw new InvalidDataException("The placement has incomplete EVA exterior IDs.");
        return ((uint)room, (uint)atmosphere);
    }

    internal static void WriteIds(JObject placement, (uint Room, uint Atmosphere) ids)
    {
        placement[RoomProperty] = ids.Room;
        placement[AtmosphereProperty] = ids.Atmosphere;
    }

    internal static bool HasAmbiguousLegacyIds(JObject placement) =>
        placement[AmbiguousProperty] is JValue { Type: JTokenType.Boolean, Value: true };

    internal static bool IsLegacyPlayer(PlayerData player) =>
        player.currentRoomID == LegacyRoomId || player.currentEnvironmentID == LegacyAtmosphereId;

    internal static bool IsLegacyItem(GrabbableData item) => !item.isDestroyed && item.parentRoomID == LegacyRoomId;

    internal static void Migrate(SaveData save, JArray stations)
    {
        PlayerData[] players = (save.Players ?? []).Where(IsLegacyPlayer).ToArray();
        GrabbableData[] items = save.objectsData.OfType<GrabbableData>().Where(IsLegacyItem).ToArray();
        if (players.Length == 0 && items.Length == 0) return;

        // Old exteriors all shared the same IDs. Preserve unresolved references when ownership cannot be inferred.
        JObject[] candidates = stations.OfType<JObject>().Where(placement => HasAmbiguousLegacyIds(placement) ||
            (placement[RoomProperty] == null && placement[AtmosphereProperty] == null && HasEvaAirlock(placement))).ToArray();
        if (candidates.Length != 1 || HasAmbiguousLegacyIds(candidates[0]))
        {
            foreach (JObject candidate in candidates) candidate[AmbiguousProperty] = true;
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

    private static bool HasEvaAirlock(JObject placement) =>
        placement["prefab"] is JObject prefab && prefab["modules"] is JArray modules &&
        modules.OfType<JObject>().Any(module => module["assetId"] is JValue { Type: JTokenType.String, Value: string id } &&
            StockCatalog.IsEvaAirlock(id));
}
