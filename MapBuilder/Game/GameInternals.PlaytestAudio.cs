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
            postfix: new HarmonyMethod(typeof(PlaytestAudioBindings), nameof(RestoreAirlockMute)));

    private static bool SetPlaytestSpaceMute(float __0)
    {
        if (ActivePlaytest == null) return true;
        RuntimeManager.StudioSystem.setParameterByName("spacemut", Mathf.Clamp01(__0));
        return false;
    }

    internal static void ProtectAirlockAudio(Airlock airlock) => TestAirlocks.Add(airlock, new object());

    private static void CaptureAirlockMute(Airlock __instance, out float? __state)
    {
        __state = null;
        if (TestAirlocks.TryGetValue(__instance, out _) &&
            RuntimeManager.StudioSystem.getParameterByName("spacemut", out float value, out _) == FMOD.RESULT.OK)
            __state = value;
    }

    private static void RestoreAirlockMute(float? __state)
    {
        // Native Airlock.OnDestroy resets the global parameter, including during async scene unload.
        if (__state is { } value) RuntimeManager.StudioSystem.setParameterByName("spacemut", value, ignoreseekspeed: true);
    }

}
