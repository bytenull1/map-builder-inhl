using System.Runtime.CompilerServices;
using FMODUnity;
using HarmonyLib;
using UnityEngine;

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class PlaytestAudioBindings
{
    private static readonly ConditionalWeakTable<Airlock, object> TestAirlocks = new();

    internal static void HookSpaceMute(Harmony harmony) =>
        harmony.Patch(RequiredMethod(typeof(GameManager), nameof(GameManager.SetSpaceMute), typeof(float)),
            new HarmonyMethod(typeof(PlaytestAudioBindings), nameof(SetPlaytestSpaceMute)));

    internal static void HookAirlock(Harmony harmony) =>
        harmony.Patch(RequiredMethod(typeof(Airlock), "OnDestroy"),
            prefix: new HarmonyMethod(typeof(PlaytestAudioBindings), nameof(CaptureAirlockMute)),
            finalizer: new HarmonyMethod(typeof(PlaytestAudioBindings), nameof(RestoreAirlockMute)));

    private static bool SetPlaytestSpaceMute(float __0, bool __runOriginal)
    {
        if (!__runOriginal || ActivePlaytest == null) return true;
        RuntimeManager.StudioSystem.setParameterByName("spacemut", Mathf.Clamp01(__0));
        return false;
    }

    internal static void ProtectAirlockAudio(Airlock airlock) => TestAirlocks.Add(airlock, new object());

    [HarmonyWrapSafe]
    private static void CaptureAirlockMute(Airlock __instance, bool __runOriginal, out float? __state)
    {
        __state = null;
        if (__runOriginal && TestAirlocks.TryGetValue(__instance, out _) &&
            RuntimeManager.StudioSystem.getParameterByName("spacemut", out float value, out _) == FMOD.RESULT.OK)
            __state = value;
    }

    [HarmonyWrapSafe]
    private static void RestoreAirlockMute(float? __state, bool __runOriginal)
    {
        // Native Airlock.OnDestroy resets the global parameter, including during async scene unload.
        if (__runOriginal && __state is { } value)
            RuntimeManager.StudioSystem.setParameterByName("spacemut", value, ignoreseekspeed: true);
    }

}
