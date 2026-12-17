using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Linq;
using System.IO;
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
        MethodInfo write = CampaignMethod(typeof(JsonConvert), nameof(JsonConvert.SerializeObject),
            typeof(object), typeof(Formatting), typeof(JsonSerializerSettings));
        return ReplaceSaveCall(instructions, write, nameof(SerializeStations));
    }

    private static IEnumerable<CodeInstruction> RouteSaveRead(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo read = typeof(JsonConvert).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method => method.Name == nameof(JsonConvert.DeserializeObject) && method.IsGenericMethodDefinition &&
                method.GetGenericArguments().Length == 1 &&
                method.GetParameters().Select(parameter => parameter.ParameterType)
                    .SequenceEqual(new[] { typeof(string), typeof(JsonSerializerSettings) }))
            .MakeGenericMethod(typeof(SaveData));
        return ReplaceSaveCall(instructions, read, nameof(DeserializeStations));
    }

    private static IEnumerable<CodeInstruction> ReplaceSaveCall(IEnumerable<CodeInstruction> instructions,
        MethodInfo original, string replacement)
    {
        bool found = false;
        MethodInfo method = AccessTools.Method(typeof(CampaignSaveBindings), replacement);
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(original))
            {
                instruction.operand = method;
                found = true;
            }
            yield return instruction;
        }
        if (!found) throw new MissingMethodException($"Campaign placement requires a save parser call to {original}.");
    }

    private static string SerializeStations(object value, Formatting formatting, JsonSerializerSettings settings)
    {
        if (value is not SaveData save || CampaignStationRecords.SavedPlacements(save) is not { } records ||
            (records["stations"] is not JArray { Count: > 0 } && !CampaignStationRemoval.HasSuppressedPacks(records)))
            return JsonConvert.SerializeObject(value, formatting, settings);
        JObject file = JObject.FromObject(save, JsonSerializer.Create(settings));
        file[CampaignStationRecords.SaveProperty] = records.DeepClone();
        return file.ToString(formatting);
    }

    private static SaveData? DeserializeStations(string json, JsonSerializerSettings settings)
    {
        SaveData? save = JsonConvert.DeserializeObject<SaveData>(json, settings);
        if (save != null && json.IndexOf(CampaignStationRecords.SaveProperty, StringComparison.Ordinal) >= 0)
        {
            using var text = new StringReader(json);
            using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None };
            JToken? records = JObject.Load(reader)[CampaignStationRecords.SaveProperty];
            CampaignStationRecords.ReadPlacements(save, records);
            if (records?["stations"] is JArray stations)
            {
                CampaignEvaExterior.Migrate(save, stations);
                var rooms = new HashSet<uint>();
                foreach (JObject station in stations.OfType<JObject>())
                {
                    AddRoom(station[CampaignStationRecords.LooseItemExteriorProperty]);
                    AddRoom(station[CampaignEvaExterior.RoomProperty]);
                    if (station["rooms"] is not JObject ids) continue;
                    foreach (JProperty room in ids.Properties())
                        AddRoom(room.Value);
                }
                if (rooms.Count > 0) CampaignItemLoads.Add(save, new CampaignItemLoad(rooms));

                void AddRoom(JToken? value)
                {
                    if (value?.Type == JTokenType.Integer && uint.TryParse(value.ToString(), out uint id) && id >= 1000000)
                        rooms.Add(id);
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
