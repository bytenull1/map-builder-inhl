using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

internal readonly record struct VanillaFallbackContext(
    uint? AirlockOuterDoorId,
    uint FallbackShipRoomId,
    uint FallbackShipEnvironmentId,
    Vector3 FallbackShipPosition,
    Quaternion FallbackShipRotation);

/// <summary>
/// Partitions Map Builder campaign state into a '&lt;save&gt;.mapbuilder' sidecar while writing a
/// vanilla-safe '&lt;save&gt;.json' that loads cleanly if Map Builder is uninstalled.
/// </summary>
internal static class CampaignSaveSidecar
{
    internal const string Extension = ".mapbuilder";
    internal const string FingerprintProperty = "vanillaFingerprint";
    internal const string DockedStationProperty = "dockedStation";
    internal const string AirlockOuterDoorProperty = "airlockOuterDoor";
    internal const string PlayersProperty = "players";
    internal const string WorldGravityProperty = "worldGravity";
    internal const string SpaceMuteProperty = "spaceMute";
    internal const string ObjectsDataProperty = "objectsData";

    internal static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    internal static string PathFor(string saveDirectory, string saveName) =>
        Path.Combine(saveDirectory, saveName + Extension);

    internal static void WriteBaseAndSidecar(string basePath, string vanillaJson, string? sidecarJson, Action<string> logError)
    {
        File.WriteAllText(basePath, vanillaJson);
        string sidecarPath = Path.ChangeExtension(basePath, Extension);
        if (sidecarJson == null)
        {
            TryDelete(sidecarPath);
            return;
        }

        try { WriteAtomically(sidecarPath, sidecarJson); }
        catch (Exception error)
        {
            logError($"[campaign] Could not write sidecar '{sidecarPath}': {error}");
        }
    }

    internal static void WriteAtomically(string path, string contents)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            Directory.CreateDirectory(directory);
        string tempPath = path + ".tmp";
        try
        {
            File.WriteAllText(tempPath, contents, Utf8NoBom);
            if (File.Exists(path))
                File.Replace(tempPath, path, null);
            else
                File.Move(tempPath, path);
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    internal static string? ReadText(string path) => File.Exists(path) ? File.ReadAllText(path, Utf8NoBom) : null;

    internal static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    internal static void DeleteAll(string saveDirectory)
    {
        if (!Directory.Exists(saveDirectory)) return;
        foreach (string path in Directory.GetFiles(saveDirectory, "*" + Extension))
            TryDelete(path);
    }

    internal static string ComputeFingerprint(string vanillaJson)
    {
        const int ChunkChars = 4096;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Encoder encoder = Utf8NoBom.GetEncoder();
        char[] charBuf = new char[Math.Min(ChunkChars, Math.Max(vanillaJson.Length, 1))];
        byte[] byteBuf = new byte[Utf8NoBom.GetMaxByteCount(charBuf.Length)];
        int offset = 0;
        while (offset < vanillaJson.Length)
        {
            int count = Math.Min(charBuf.Length, vanillaJson.Length - offset);
            vanillaJson.CopyTo(offset, charBuf, 0, count);
            offset += count;
            bool flush = offset >= vanillaJson.Length;
            int bytes = encoder.GetBytes(charBuf, 0, count, byteBuf, 0, flush);
            if (bytes > 0) sha.AppendData(byteBuf, 0, bytes);
        }
        byte[] hash = sha.GetHashAndReset();
        const string Hex = "0123456789abcdef";
        char[] chars = new char[hash.Length * 2];
        for (int i = 0; i < hash.Length; i++)
        {
            chars[i * 2] = Hex[hash[i] >> 4];
            chars[i * 2 + 1] = Hex[hash[i] & 0xF];
        }
        return new string(chars);
    }

    internal static (string VanillaJson, string SidecarJson) Partition(SaveData save, CampaignSaveRecords records,
        Formatting formatting, JsonSerializerSettings settings, VanillaFallbackContext context)
    {
        CollectStationSets(records, out HashSet<string> stationNames, out HashSet<uint> stationRooms,
            out HashSet<uint> stationAtmospheres);
        HashSet<uint> partitionedIds = CollectPartitionedObjectIds(save, stationRooms);

        var serializer = JsonSerializer.Create(settings);
        JObject vanilla = JObject.FromObject(save, serializer);
        JObject sidecar = CampaignStationRecords.WritePlacements(records);

        if (!string.IsNullOrEmpty(save.dockedStation) && stationNames.Contains(save.dockedStation))
        {
            sidecar[DockedStationProperty] = save.dockedStation;
            vanilla["DockedStation"] = string.Empty;
            SanitizeAirlockOuterDoor(vanilla, sidecar, context.AirlockOuterDoorId);
        }

        SanitizePlayers(save, vanilla, sidecar, stationRooms, stationAtmospheres, context);
        PartitionObjectsData(vanilla, sidecar, partitionedIds);

        string vanillaJson = vanilla.ToString(formatting);
        sidecar[FingerprintProperty] = ComputeFingerprint(vanillaJson);
        return (vanillaJson, sidecar.ToString(formatting));
    }

    internal static bool Restore(SaveData save, string vanillaJson, string sidecarJson, JsonSerializerSettings settings,
        Action<string>? info = null, Action<string>? warning = null)
    {
        using var reader = new StringReader(sidecarJson);
        return Restore(save, vanillaJson, reader, settings, info, warning);
    }

    internal static bool Restore(SaveData save, string vanillaJson, TextReader sidecarReader,
        JsonSerializerSettings settings, Action<string>? info = null, Action<string>? warning = null)
    {
        JObject sidecar;
        try
        {
            using var json = new JsonTextReader(sidecarReader)
            {
                DateParseHandling = DateParseHandling.None,
                PropertyNameTable = StationFile.PropertyNames
            };
            sidecar = JObject.Load(json, new JsonLoadSettings { LineInfoHandling = LineInfoHandling.Ignore });
        }
        catch (JsonException error)
        {
            warning?.Invoke($"[campaign] Could not parse sidecar for '{save.fileName}': {error.Message}");
            return false;
        }

        CampaignStationRecords.ReadPlacements(save, sidecar, cloneTokens: false);

        string? savedFingerprint = sidecar[FingerprintProperty] is JValue { Type: JTokenType.String, Value: string fp }
            ? fp : null;
        bool vanillaUnchanged = string.IsNullOrEmpty(savedFingerprint) ||
            string.Equals(savedFingerprint, ComputeFingerprint(vanillaJson), StringComparison.OrdinalIgnoreCase);

        if (vanillaUnchanged)
        {
            if (sidecar[DockedStationProperty] is JValue { Type: JTokenType.String, Value: string docked })
                save.dockedStation = docked;
            RestoreAirlockOuterDoor(save, sidecar);
            RestorePlayers(save, sidecar);
        }
        else
        {
            info?.Invoke($"[campaign] Save '{save.fileName}' was modified without Map Builder; restored stations while keeping the newer ship and player state.");
        }

        RestoreObjectsData(save, sidecar, settings, warning);
        return true;
    }

    private static void CollectStationSets(CampaignSaveRecords records, out HashSet<string> names,
        out HashSet<uint> rooms, out HashSet<uint> atmospheres)
    {
        names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        rooms = [];
        atmospheres = [];
        foreach (CampaignPlacementRecord station in records.Stations)
        {
            if (station.RawFallback != null) continue;
            if (!string.IsNullOrEmpty(station.Name)) names.Add(station.Name);
            if (station.AtmosphereId is >= 1000000) atmospheres.Add(station.AtmosphereId.Value);
            if (station.LooseItemExteriorId is >= 1000000) rooms.Add(station.LooseItemExteriorId.Value);
            if (station.EvaExteriorIds is { } eva)
            {
                if (eva.Room >= 1000000) rooms.Add(eva.Room);
                if (eva.Atmosphere >= 1000000) atmospheres.Add(eva.Atmosphere);
            }
            foreach (uint roomId in station.Rooms.Values)
            {
                if (roomId >= 1000000) rooms.Add(roomId);
            }
        }
    }

    private static HashSet<uint> CollectPartitionedObjectIds(SaveData save, HashSet<uint> stationRooms)
    {
        var partitioned = new HashSet<uint>();
        if (save.objectsData == null || save.objectsData.Count == 0) return partitioned;

        var byId = new Dictionary<uint, SaveObjectData>(save.objectsData.Count);
        foreach (SaveObjectData entry in save.objectsData)
        {
            if (entry != null && entry.ID != 0) byId[entry.ID] = entry;
        }

        // Items carried by a player (equipped or inside carried bags) stay in vanilla.
        var protectedIds = CollectPlayerCarriedIds(save, byId);

        foreach (SaveObjectData entry in save.objectsData)
        {
            switch (entry)
            {
                case FurnitureData furniture when stationRooms.Contains(furniture.parentRoomID) || furniture.ID >= 1000000:
                    partitioned.Add(furniture.ID);
                    break;
                case GrabbableData item when stationRooms.Contains(item.parentRoomID) && !protectedIds.Contains(item.ID):
                    partitioned.Add(item.ID);
                    break;
            }
        }

        if (partitioned.Count == 0) return partitioned;

        // Protect items stored inside any non-partitioned inventory (e.g., ship lockers/crates).
        var stationAttachments = new HashSet<uint>();
        foreach (uint id in partitioned)
        {
            if (byId.TryGetValue(id, out SaveObjectData obj) && obj is GrabbableData { attachedObjectID: not 0 } g)
                stationAttachments.Add(g.attachedObjectID);
        }
        foreach (SaveObjectData entry in save.objectsData)
        {
            if (entry == null || partitioned.Contains(entry.ID) || stationAttachments.Contains(entry.ID)) continue;
            if (entry is ArrayInventoryData or ListInventoryData)
            {
                var inventoryQueue = new Queue<uint>();
                VisitOwnedChildren(entry, id =>
                {
                    if (id != 0 && protectedIds.Add(id)) inventoryQueue.Enqueue(id);
                });
                DrainObjectGraph(inventoryQueue, byId, protectedIds);
            }
        }
        partitioned.ExceptWith(protectedIds);

        // Transitively pull attachments and contents of partitioned station items.
        DrainObjectGraph(new Queue<uint>(partitioned), byId, partitioned, id => !protectedIds.Contains(id));
        return partitioned;
    }

    private static HashSet<uint> CollectPlayerCarriedIds(SaveData save, Dictionary<uint, SaveObjectData> byId)
    {
        var carried = new HashSet<uint>();
        var queue = new Queue<uint>();
        void Enqueue(uint id)
        {
            if (id != 0 && carried.Add(id)) queue.Enqueue(id);
        }
        void CollectEquipment(PlayerData? player)
        {
            if (player?.equipmentSystemData is not { } equipment) return;
            Enqueue(equipment.suitID);
            Enqueue(equipment.beltID);
            Enqueue(equipment.backpackID);
            Enqueue(equipment.leftHandItemID);
            Enqueue(equipment.rightHandItemID);
        }

        foreach (PlayerData player in save.Players ?? []) CollectEquipment(player);
        CollectEquipment(save.PlayerData);
        DrainObjectGraph(queue, byId, carried);
        return carried;
    }

    private static void DrainObjectGraph(Queue<uint> queue, Dictionary<uint, SaveObjectData> byId,
        HashSet<uint> visited, Func<uint, bool>? canInclude = null)
    {
        void Enqueue(uint id)
        {
            if (id != 0 && (canInclude == null || canInclude(id)) && visited.Add(id))
                queue.Enqueue(id);
        }

        while (queue.Count > 0)
        {
            if (byId.TryGetValue(queue.Dequeue(), out SaveObjectData obj))
                VisitOwnedChildren(obj, Enqueue);
        }
    }

    private static void VisitOwnedChildren(SaveObjectData obj, Action<uint> visit)
    {
        switch (obj)
        {
            case GrabbableData { attachedObjectID: not 0 } item:
                visit(item.attachedObjectID);
                break;
            case ArrayInventoryData { items: { } slots }:
                foreach (uint child in slots) visit(child);
                break;
            case ListInventoryData { items: { } list }:
                foreach (uint child in list) visit(child);
                break;
        }
    }

    private static void SanitizeAirlockOuterDoor(JObject vanilla, JObject sidecar, uint? outerDoorId)
    {
        if (outerDoorId is not { } doorId || vanilla["ObjectsData"] is not JArray objects) return;
        foreach (JObject entry in objects.OfType<JObject>())
        {
            if (entry["ID"]?.Value<uint>() != doorId) continue;
            if (entry["Enabled"] is JValue { Type: JTokenType.Boolean, Value: bool wasEnabled })
            {
                sidecar[AirlockOuterDoorProperty] = new JObject
                {
                    ["id"] = doorId,
                    ["enabled"] = wasEnabled
                };
                // Gate.ApplyData closes the door when Enabled is true, unlocking the airlock in vanilla.
                entry["Enabled"] = true;
            }
            return;
        }
    }

    private static void SanitizePlayers(SaveData save, JObject vanilla, JObject sidecar, HashSet<uint> stationRooms,
        HashSet<uint> stationAtmospheres, VanillaFallbackContext context)
    {
        var stashed = new JArray();
        var affectedIds = new HashSet<ulong>();
        foreach (PlayerData player in save.Players ?? [])
        {
            if (player == null) continue;
            if (!stationRooms.Contains(player.currentRoomID) && !stationAtmospheres.Contains(player.currentEnvironmentID))
                continue;
            affectedIds.Add(player.playerID);
            Vector3 pos = player.GameObjectData?.Position ?? Vector3.zero;
            Quaternion rot = player.GameObjectData?.Rotation ?? Quaternion.identity;
            stashed.Add(new JObject
            {
                ["playerId"] = player.playerID,
                ["currentRoomId"] = player.currentRoomID,
                ["currentEnvironmentId"] = player.currentEnvironmentID,
                ["gravity"] = player.gravity,
                ["position"] = new JArray(pos.x, pos.y, pos.z),
                ["rotation"] = new JArray(rot.x, rot.y, rot.z, rot.w)
            });
        }
        if (affectedIds.Count == 0) return;

        sidecar[PlayersProperty] = stashed;
        sidecar[WorldGravityProperty] = save.gravity;
        sidecar[SpaceMuteProperty] = save.spaceMute;
        vanilla["Gravity"] = 9.81f;
        vanilla["SpaceMute"] = 0f;
        if (vanilla["Players"] is JArray playersArray)
        {
            foreach (JObject entry in playersArray.OfType<JObject>())
            {
                if (entry["PlayerID"] is JValue playerIdValue && affectedIds.Contains(playerIdValue.Value<ulong>()))
                    ApplyVanillaPlayerFallback(entry, context);
            }
        }
        if (vanilla["PlayerData"] is JObject legacyPlayer && affectedIds.Contains(0uL))
            ApplyVanillaPlayerFallback(legacyPlayer, context);
    }

    private static void ApplyVanillaPlayerFallback(JObject playerJson, VanillaFallbackContext context)
    {
        playerJson["CurrentRoomID"] = context.FallbackShipRoomId;
        playerJson["CurrentEnvironmentID"] = context.FallbackShipEnvironmentId;
        playerJson["Gravity"] = 9.81f;
        if (playerJson["GameObjectData"] is JObject pose)
        {
            pose["PosX"] = context.FallbackShipPosition.x;
            pose["PosY"] = context.FallbackShipPosition.y;
            pose["PosZ"] = context.FallbackShipPosition.z;
            pose["RotX"] = context.FallbackShipRotation.x;
            pose["RotY"] = context.FallbackShipRotation.y;
            pose["RotZ"] = context.FallbackShipRotation.z;
            pose["RotW"] = context.FallbackShipRotation.w;
        }
    }

    private static void PartitionObjectsData(JObject vanilla, JObject sidecar, HashSet<uint> partitionedIds)
    {
        if (partitionedIds.Count == 0 || vanilla["ObjectsData"] is not JArray objects) return;
        var kept = new JArray();
        var moved = new JArray();
        foreach (JToken token in objects)
        {
            if (token is JObject entry && entry["ID"] is JValue idValue && partitionedIds.Contains(idValue.Value<uint>()))
                moved.Add(entry);
            else
                kept.Add(token);
        }
        if (moved.Count == 0) return;
        vanilla["ObjectsData"] = kept;
        sidecar[ObjectsDataProperty] = moved;
    }

    private static void RestoreAirlockOuterDoor(SaveData save, JObject sidecar)
    {
        if (sidecar[AirlockOuterDoorProperty] is not JObject doorJson) return;
        if (doorJson["id"] is not JValue idValue ||
            doorJson["enabled"] is not JValue { Type: JTokenType.Boolean, Value: bool enabled })
            return;
        uint id = idValue.Value<uint>();
        if (save.GetObjectData(id) is PowerableData powerable)
            powerable.enabled = enabled;
    }

    private static void RestorePlayers(SaveData save, JObject sidecar)
    {
        if (sidecar[WorldGravityProperty] is JValue worldGravity) save.gravity = worldGravity.Value<float>();
        if (sidecar[SpaceMuteProperty] is JValue spaceMute) save.spaceMute = spaceMute.Value<float>();
        if (sidecar[PlayersProperty] is not JArray players) return;
        foreach (JObject entry in players.OfType<JObject>())
        {
            if (entry["playerId"] is not JValue playerIdValue) continue;
            ulong playerId = playerIdValue.Value<ulong>();
            PlayerData? player = save.GetPlayer(playerId);
            if (player == null) continue;
            if (entry["currentRoomId"] is JValue roomIdValue) player.currentRoomID = roomIdValue.Value<uint>();
            if (entry["currentEnvironmentId"] is JValue envIdValue)
                player.currentEnvironmentID = envIdValue.Value<uint>();
            if (entry["gravity"] is JValue gravityValue) player.gravity = gravityValue.Value<float>();
            if (player.GameObjectData != null)
            {
                if (entry["position"] is JArray { Count: 3 } pos)
                    player.GameObjectData.Position = new Vector3(pos[0].Value<float>(), pos[1].Value<float>(), pos[2].Value<float>());
                if (entry["rotation"] is JArray { Count: 4 } rot)
                    player.GameObjectData.Rotation = new Quaternion(rot[0].Value<float>(), rot[1].Value<float>(),
                        rot[2].Value<float>(), rot[3].Value<float>());
            }
        }
    }

    private static void RestoreObjectsData(SaveData save, JObject sidecar, JsonSerializerSettings settings,
        Action<string>? warning)
    {
        if (sidecar[ObjectsDataProperty] is not JArray objects || objects.Count == 0) return;
        var serializer = JsonSerializer.Create(settings);
        List<SaveObjectData>? restored;
        try { restored = objects.ToObject<List<SaveObjectData>>(serializer); }
        catch (JsonException error)
        {
            warning?.Invoke($"[campaign] Could not deserialize sidecar objects for '{save.fileName}': {error.Message}");
            return;
        }
        if (restored == null) return;
        foreach (SaveObjectData entry in restored)
        {
            if (entry == null || entry.ID == 0) continue;
            if (save.GetObjectData(entry.ID) == null)
                save.SaveObjectData(entry);
        }
    }
}
