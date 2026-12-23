using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;

using static MapBuilder.CampaignGameBindings;

namespace MapBuilder;

internal static class CampaignSaveBindings
{
    private sealed record CampaignItemLoad(HashSet<uint> RoomIds)
    {
        internal HashSet<Grabbable> Items { get; } = [];
    }
    private static readonly ConditionalWeakTable<SaveData, CampaignItemLoad> CampaignItemLoads = new();
    private static readonly ConditionalWeakTable<SaveData, Dictionary<uint, Grabbable>> CampaignItemLookup = new();
    private static int loadGameDepth;

    private static ManualLogSource? campaignLog;

    internal static void Hook(Harmony harmony, ManualLogSource log)
    {
        campaignLog = log;
        harmony.Patch(CampaignMethod(typeof(Grabbable), nameof(Grabbable.ApplyData)),
            prefix: new HarmonyMethod(typeof(CampaignSaveBindings), nameof(DeferCampaignItemParent)));
        harmony.Patch(CampaignMethod(typeof(GameManager), nameof(GameManager.FindObjectByID), typeof(uint)),
            prefix: new HarmonyMethod(typeof(CampaignSaveBindings), nameof(FindCampaignItem)));
        harmony.Patch(CampaignMethod(typeof(SceneLoader), nameof(SceneLoader.LoadGame), typeof(string)),
            prefix: new HarmonyMethod(typeof(CampaignSaveBindings), nameof(BeginLoadGame)),
            finalizer: new HarmonyMethod(typeof(CampaignSaveBindings), nameof(EndLoadGame)));
        Transpile(nameof(SaveParser.WriteSaveFile), typeof(SaveData), nameof(RouteSaveWrite));
        Transpile(nameof(SaveParser.ReadSaveFile), typeof(string), nameof(RouteSaveRead));

        void Transpile(string method, Type parameter, string hook) => harmony.Patch(
            CampaignMethod(typeof(SaveParser), method, parameter), transpiler: new HarmonyMethod(typeof(CampaignSaveBindings), hook));
    }

    internal static void RegisterCampaignItem(GameManager game, SaveData save, Grabbable item, CampaignSceneIds? sceneIds = null)
    {
        StationComponentBindings.RegisterTransient(item);
        sceneIds?.Add(item.EditorID);
        // The game's search checks only the first ISavable on a GameObject. Some foods put
        // their serving data component ahead of the Grabbable used by the inventory.
        if (ReferenceEquals(item.GetComponent<ISavable>(), item))
            CampaignGameBindings.CacheSceneObject(game, item);
        else
            CampaignItemLookup.GetOrCreateValue(save).Add(item.EditorID, item);
    }

    private static bool FindCampaignItem(GameManager __instance, uint __0, ref GameObject __result, bool __runOriginal)
    {
        if (!__runOriginal || __0 < 1000000) return true;
        SceneLoader loader = SceneLoader.Instance;
        if (loader == null || !CampaignItemLookup.TryGetValue(loader.SaveData, out var items) ||
            !items.TryGetValue(__0, out Grabbable item)) return true;
        if (item == null || item.EditorID != __0 || item.gameObject.scene != __instance.gameObject.scene)
        {
            items.Remove(__0);
            return true;
        }
        __result = item.gameObject;
        return false;
    }

    private static IEnumerable<CodeInstruction> RouteSaveWrite(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo write = SymbolExtensions.GetMethodInfo(() =>
            JsonConvert.SerializeObject(new object(), Formatting.None, (JsonSerializerSettings?)null));
        MethodInfo replacement = ((Delegate)SerializeStations).Method;
        return ReplaceSaveCall(instructions, write, replacement);
    }

    private static IEnumerable<CodeInstruction> RouteSaveRead(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo read = SymbolExtensions.GetMethodInfo(() =>
            JsonConvert.DeserializeObject<SaveData>(string.Empty, (JsonSerializerSettings?)null));
        MethodInfo replacement = ((Delegate)DeserializeStations).Method;
        return ReplaceSaveCall(instructions, read, replacement);
    }

    private static IEnumerable<CodeInstruction> ReplaceSaveCall(IEnumerable<CodeInstruction> instructions,
        MethodInfo original, MethodInfo replacement)
    {
        bool found = false;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(original))
            {
                instruction.operand = replacement;
                found = true;
            }
            yield return instruction;
        }
        if (!found) throw new MissingMethodException($"Campaign placement requires a save parser call to {original}.");
    }

    private static string SerializeStations(object value, Formatting formatting, JsonSerializerSettings settings)
    {
        if (value is not SaveData save || CampaignStationRecords.SavedPlacements(save) is not { HasData: true } records)
            return JsonConvert.SerializeObject(value, formatting, settings);
        JObject file = JObject.FromObject(save, JsonSerializer.Create(settings));
        file[CampaignStationRecords.SaveProperty] = CampaignStationRecords.WritePlacements(records);
        return file.ToString(formatting);
    }

    private static SaveData? DeserializeStations(string json, JsonSerializerSettings settings)
    {
        SaveData? save = JsonConvert.DeserializeObject<SaveData>(json, settings);
        if (save != null && json.Contains(CampaignStationRecords.SaveProperty, StringComparison.Ordinal))
        {
            JToken? token = CampaignStationRecords.ReadPropertyToken(json, CampaignStationRecords.SaveProperty);
            CampaignStationRecords.ReadPlacements(save, token, cloneTokens: false);
            if (CampaignStationRecords.SavedPlacements(save) is { } records)
            {
                CampaignEvaExterior.Migrate(save, records.Stations);
                if (loadGameDepth > 0)
                {
                    CampaignStationRemoval.FinishPending(save,
                        message => campaignLog?.LogInfo(message),
                        message => campaignLog?.LogWarning(message));
                    records.PendingRemovalChecked = true;
                }
                var rooms = new HashSet<uint>();
                foreach (CampaignPlacementRecord station in records.Stations)
                {
                    if (station.RawFallback != null) continue;
                    AddRoom(station.LooseItemExteriorId);
                    AddRoom(station.EvaExteriorIds?.Room);
                    foreach (uint roomId in station.Rooms.Values)
                        AddRoom(roomId);
                }
                if (rooms.Count > 0) CampaignItemLoads.Add(save, new CampaignItemLoad(rooms));

                void AddRoom(uint? id)
                {
                    if (id is >= 1000000) rooms.Add(id.Value);
                }
            }
        }
        return save;
    }

    private static void BeginLoadGame() => loadGameDepth++;

    private static Exception? EndLoadGame(Exception? __exception)
    {
        if (loadGameDepth > 0) loadGameDepth--;
        return __exception;
    }

    [HarmonyPriority(Priority.Low)]
    private static bool DeferCampaignItemParent(Grabbable __instance, bool __runOriginal)
    {
        // GameManager.Awake binds saved item IDs before the scene-loaded callback can register authored rooms.
        if (!__runOriginal) return true;
        SceneLoader loader = SceneLoader.Instance;
        if (loader == null || !loader.initializationStage || __instance.Data is not { Preplaced: false } data ||
            !CampaignItemLoads.TryGetValue(loader.SaveData, out CampaignItemLoad load) ||
            !load.RoomIds.Contains(data.parentRoomID) || !ReferenceEquals(loader.SaveData.GetObjectData(data.ID), data))
            return true;
        load.Items.Add(__instance);
        return false;
    }

    internal static void RestoreCampaignItemParents(SaveData save, List<Grabbable> imported)
    {
        if (CampaignItemLoads.TryGetValue(save, out CampaignItemLoad load))
        {
            CampaignItemLoads.Remove(save);
            imported.AddRange(load.Items);
        }
        foreach (Grabbable item in imported)
        {
            if (item == null) continue;
            try { item.ApplyData(); }
            catch (Exception error)
            {
                campaignLog?.LogError($"[campaign] Could not apply saved item '{item.name}' ({item.EditorID}) " +
                    $"in room {item.Data.parentRoomID}: {error}");
            }
        }
        if (imported.Count > 0)
            campaignLog?.LogDebug($"[campaign] Applied native data for {imported.Count} item(s) after station restore.");
    }

}
