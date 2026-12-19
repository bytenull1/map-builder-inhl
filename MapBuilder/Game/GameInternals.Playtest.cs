using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Space;
using Space.Data;
using Space.Enums;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MapBuilder;

internal static class PlaytestGameBindings
{
    internal static StationPlaytest? ActivePlaytest { get; set; }
    internal static Scene FailedPlaytestRestoreScene { get; set; }

    internal static void ResolvePlaytestInternals() => PlaytestMenuBindings.Resolve();

    internal static MethodInfo RequiredMethod(Type type, string name, params Type[] arguments) =>
        AccessTools.DeclaredMethod(type, name, arguments) ??
        throw new MissingMethodException($"Map Builder requires {type.Name}.{name}. Check the installed game build.");

    internal static MethodInfo RequiredPropertyGetter(Type type, string property) =>
        AccessTools.DeclaredPropertyGetter(type, property) ??
        throw new MissingMethodException($"Map Builder requires {type.Name}.{property} getter. Check the installed game build.");

    internal static Light? ReadGlobalLight(GameManager game) => game.globalLight;

    internal static void HookPlaytest(Harmony harmony)
    {
        Patch(typeof(GameManager), nameof(GameManager.FindObjectByID), nameof(FindTestObject), typeof(uint));
        Patch(typeof(GameManager), nameof(GameManager.SaveGame), nameof(AllowCampaignSave), typeof(string));
        Patch(typeof(GameManager), nameof(GameManager.Autosave), nameof(AllowCampaignSave), typeof(string));
        Patch(typeof(SpaceShip), nameof(SpaceShip.SetContentEnabled), nameof(AllowCampaignSave), typeof(bool));
        Patch(typeof(SaveParser), nameof(SaveParser.WriteSaveFile), nameof(AllowCampaignSave), typeof(SaveData));
        Patch(typeof(SaveParser), nameof(SaveParser.WriteGlobalData), nameof(AllowCampaignSave), typeof(GlobalData), typeof(bool));
        Patch(typeof(SaveData), nameof(SaveData.SaveObjectData), nameof(AllowCampaignSave), typeof(SaveObjectData));
        Patch(typeof(SaveData), nameof(SaveData.RemoveObjectData), nameof(AllowCampaignSave), typeof(uint));
        harmony.Patch(RequiredPropertyGetter(typeof(SaveData), nameof(SaveData.NextFreeID)),
            new HarmonyMethod(typeof(PlaytestGameBindings), nameof(AllocateTestId)));
        Patch(typeof(GameEventManager), nameof(GameEventManager.NotifyInteraction), nameof(AllowCampaignSave), typeof(string));
        Patch(typeof(GameManager), nameof(GameManager.FixedUpdate), nameof(AllowCampaignSave));
        Patch(typeof(GameManager), nameof(GameManager.SetGravity), nameof(AllowCampaignEnvironment), typeof(float));
        PlaytestAudioBindings.HookSpaceMute(harmony);
        Patch(typeof(MusicManager), nameof(MusicManager.StopMusic), nameof(AllowCampaignEnvironment));
        Patch(typeof(Grabbable), nameof(Grabbable.SetParentRoom), nameof(SetPlaytestItemRoom), typeof(Room));
        PlaytestAudioBindings.HookAirlock(harmony);
        PlaytestMenuBindings.Hook(harmony);
        Patch(typeof(PlayerController), nameof(PlayerController.Leave), nameof(PlayerLeave));
        Patch(typeof(HealthSystem), nameof(HealthSystem.Die), nameof(PlayerDeath), typeof(DeathCause), typeof(bool));

        void Patch(Type owner, string method, string prefix, params Type[] parameters) =>
            harmony.Patch(RequiredMethod(owner, method, parameters), new HarmonyMethod(typeof(PlaytestGameBindings), prefix));
    }

    private static bool FindTestObject(uint __0, ref GameObject __result, bool __runOriginal)
    {
        if (!__runOriginal) return true;
        GameObject? found = ActivePlaytest?.FindObject(__0);
        if (found == null) return true;
        __result = found;
        return false;
    }

    private static bool AllowCampaignSave() => ActivePlaytest == null && !FailedPlaytestRestoreScene.isLoaded;
    private static bool AllowCampaignEnvironment() => ActivePlaytest == null;

    private static bool SetPlaytestItemRoom(Grabbable __instance, Room __0, bool __runOriginal) =>
        !__runOriginal || (ActivePlaytest?.AssignItemRoom(__instance, __0) ?? true);

    private static bool AllocateTestId(ref uint __result, bool __runOriginal)
    {
        if (!__runOriginal || ActivePlaytest is not { } test) return true;
        __result = test.TestId();
        return false;
    }

    internal static void TryPlaytestCleanup(ManualLogSource log, string action, Action cleanup)
    {
        try { cleanup(); }
        catch (Exception error) { log.LogError($"Playtest could not {action}: {error}"); }
    }

    private static bool PlayerLeave(PlayerController __instance, bool __runOriginal)
    {
        if (!__runOriginal || ActivePlaytest is not { } test || test.Pilot == null || test.Pilot != __instance.Player ||
            __instance.IsControlling) return true;
        if (__instance.buildMode)
        {
            if (__instance.PlacePreview is PlacePreview preview && preview != null && preview.Enabled)
                return true;
            __instance.SwitchBuildMode();
            return false;
        }
        test.RequestExit("Playtest ended.");
        return false;
    }

    private static bool PlayerDeath(HealthSystem __instance, bool __runOriginal)
    {
        if (!__runOriginal || ActivePlaytest is not { } test || test.Pilot == null ||
            test.Pilot.HealthSystem != __instance) return true;
        test.RequestExit("The player died in playtest.");
        return false;
    }

    internal static void OpenTestDock(Gate gate)
    {
        gate.Data.enabled = false;
        gate.OpenInstantly();
    }

}
