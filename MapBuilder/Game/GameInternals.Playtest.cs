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

    internal static int ResolvePlaytestFields()
    {
        (Type Owner, string Name)[] fields =
        [
            (typeof(Gate), "gateAnchors"), (typeof(Gate), "startPos"), (typeof(Gate), "openedWidth"),
            (typeof(Room), "content"), (typeof(Room), "detector"), (typeof(InstantItemDetector), "detectionBoxes"),
            (typeof(Powerable), "id"), (typeof(Powerable), "endlessPowered"),
            (typeof(AntiCrasher), "onCollision"), (typeof(AntiCrasher), "gate"),
            (typeof(EntryDetector), "door"), (typeof(EntryDetector), "innerRoom"),
            (typeof(EntryDetector), "outerRoom"), (typeof(EntryDetector), "optimize"),
            (typeof(PlayerDetector), "helmetRequired"), (typeof(SaveObject<RoomData>), "id"),
            (typeof(SaveData), "shipCash"),
            (typeof(EquipmentSystem), "helmetMesh"), (typeof(EquipmentSystem), "chestplateMesh"),
            (typeof(EquipmentSystem), "beltMesh"), (typeof(EquipmentSystem), "backpackMesh"),
            (typeof(HelmetAnimator), "breathImage"), (typeof(HelmetAnimator), "helmetImage"),
            (typeof(HelmetAnimator), "helmetBoundsImage"), (typeof(HelmetAnimator), "helmet"),
            (typeof(HelmetAnimator), "initialHelmetPosition"),
            (typeof(Switch), "switchEvent"), (typeof(LightSource), "switchEvent"),
            (typeof(SellStation), "scanningSoundInstance"),
            (typeof(SaveObject<IntegerData>), "id"), (typeof(SaveObject<StorageData>), "id"),
            (typeof(SaveObject<PlantSpotData>), "id"), (typeof(SaveObject<PositionData>), "id"),
            (typeof(SaveObject<GrabbableData>), "id"), (typeof(SaveObject<StateData>), "id"),
            (typeof(SaveObject<ManufacturerData>), "id"), (typeof(SaveObject<ChipDispenserData>), "id"),
            (typeof(SolarController), "anchor"),
            (typeof(Grabbable), "cachedParentRoom"), (typeof(Grabbable), "initialized"),
            (typeof(Airlock), "insideRoom"), (typeof(Airlock), "insideEnvironment"),
            (typeof(Airlock), "outsideRoom"), (typeof(Airlock), "outsideEnvironment"), (typeof(Airlock), "hatch"),
            (typeof(Elevator), "pointRooms"), (typeof(Elevator), "gates"),
            (typeof(PlayerController), "buildMode"), (typeof(PlayerController), "placePreview"),
            (typeof(PlayerController), "focusedFurniture"), (typeof(PlacePreview), "targetRoom"),
            (typeof(PlayerController), "controlledInteractable"), (typeof(PlayerController), "primaryControlledInteractable"),
            (typeof(PlayerController), "noclip"), (typeof(PlayerController), "ragdollObject"),
            (typeof(PlayerController), "cameraFollowingRoutine"), (typeof(PlayerController), "ragdollPushForce"),
            (typeof(HealthSystem), "currentSpeedModifier"),
            (typeof(GameManager), "globalLight"), (typeof(Furnace), "cellManufacturer")
        ];
        foreach (var (owner, name) in fields) RequiredField(owner, name);
        PlaytestMenuBindings.Resolve();
        return fields.Length + 1;
    }

    internal static FieldInfo RequiredField(Type type, string name) => AccessTools.Field(type, name) ??
        throw new MissingFieldException($"Isolated Inhale playtest requires {type.Name}.{name}. Check the installed game build.");

    internal static MethodInfo RequiredMethod(Type type, string name, params Type[] arguments) =>
        AccessTools.Method(type, name, arguments) ??
        throw new MissingMethodException($"Isolated Inhale playtest requires {type.Name}.{name}. Check the installed game build.");

    internal static Light? ReadGlobalLight(GameManager game) =>
        RequiredField(typeof(GameManager), "globalLight").GetValue(game) as Light;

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
        Patch(typeof(SaveData), "get_NextFreeID", nameof(AllocateTestId));
        Patch(typeof(GameEventManager), nameof(GameEventManager.NotifyInteraction), nameof(AllowCampaignSave), typeof(string));
        Patch(typeof(GameManager), "FixedUpdate", nameof(AllowCampaignSave));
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

    private static bool FindTestObject(uint __0, ref GameObject __result)
    {
        GameObject? found = ActivePlaytest?.FindObject(__0);
        if (found == null) return true;
        __result = found;
        return false;
    }

    private static bool AllowCampaignSave() => ActivePlaytest == null && !FailedPlaytestRestoreScene.isLoaded;
    private static bool AllowCampaignEnvironment() => ActivePlaytest == null;

    private static bool SetPlaytestItemRoom(Grabbable __instance, Room __0) =>
        ActivePlaytest?.AssignItemRoom(__instance, __0) ?? true;

    private static bool AllocateTestId(ref uint __result)
    {
        if (ActivePlaytest is not { } test) return true;
        __result = test.TestId();
        return false;
    }

    internal static void TryPlaytestCleanup(ManualLogSource log, string action, Action cleanup)
    {
        try { cleanup(); }
        catch (Exception error) { log.LogError($"Playtest could not {action}: {error}"); }
    }

    private static bool PlayerLeave(PlayerController __instance)
    {
        if (ActivePlaytest is not { } test || test.Pilot == null || test.Pilot != __instance.Player ||
            __instance.IsControlling) return true;
        if ((bool)RequiredField(typeof(PlayerController), "buildMode").GetValue(__instance))
        {
            if (RequiredField(typeof(PlayerController), "placePreview").GetValue(__instance) is PlacePreview preview &&
                preview != null && preview.Enabled)
                return true;
            __instance.SwitchBuildMode();
            return false;
        }
        test.RequestExit("Playtest ended.");
        return false;
    }

    private static bool PlayerDeath(HealthSystem __instance)
    {
        if (ActivePlaytest is not { } test || test.Pilot == null || test.Pilot.HealthSystem != __instance) return true;
        test.RequestExit("The player died in playtest.");
        return false;
    }

    internal static void OpenTestDock(Gate gate)
    {
        gate.Data.enabled = false;
        gate.OpenInstantly();
    }

}
