using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Space.Data;

using static MapBuilder.CampaignGameBindings;

namespace MapBuilder;

internal static class CampaignSaveBindings
{
    private sealed record CampaignItemLoad(HashSet<uint> RoomIds)
    {
        internal HashSet<Grabbable> Items { get; } = [];
    }
    private static readonly ConditionalWeakTable<SaveData, CampaignItemLoad> CampaignItemLoads = new();

    private static ManualLogSource? campaignLog;

    internal static void Hook(Harmony harmony, ManualLogSource log)
    {
        campaignLog = log;
        harmony.Patch(CampaignMethod(typeof(Grabbable), nameof(Grabbable.ApplyData)),
            prefix: new HarmonyMethod(typeof(CampaignSaveBindings), nameof(DeferCampaignItemParent)));
        Transpile(nameof(SaveParser.WriteSaveFile), typeof(SaveData), nameof(RouteSaveWrite));
        Transpile(nameof(SaveParser.ReadSaveFile), typeof(string), nameof(RouteSaveRead));

        void Transpile(string method, Type parameter, string hook) => harmony.Patch(
            CampaignMethod(typeof(SaveParser), method, parameter), transpiler: new HarmonyMethod(typeof(CampaignSaveBindings), hook));
    }

    private static IEnumerable<CodeInstruction> RouteSaveWrite(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo write = SymbolExtensions.GetMethodInfo(() =>
            JsonConvert.SerializeObject((object)null!, Formatting.None, (JsonSerializerSettings?)null));
        MethodInfo replacement = SymbolExtensions.GetMethodInfo(() => SerializeStations(null!, Formatting.None, null!));
        return ReplaceSaveCall(instructions, write, replacement);
    }

    private static IEnumerable<CodeInstruction> RouteSaveRead(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo read = SymbolExtensions.GetMethodInfo(() =>
            JsonConvert.DeserializeObject<SaveData>(string.Empty, (JsonSerializerSettings?)null));
        MethodInfo replacement = SymbolExtensions.GetMethodInfo(() => DeserializeStations(string.Empty, null!));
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
            using var text = new StringReader(json);
            using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None };
            JToken? token = JObject.Load(reader)[CampaignStationRecords.SaveProperty];
            CampaignStationRecords.ReadPlacements(save, token);
            if (CampaignStationRecords.SavedPlacements(save) is { } records)
            {
                CampaignEvaExterior.Migrate(save, records.Stations);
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
