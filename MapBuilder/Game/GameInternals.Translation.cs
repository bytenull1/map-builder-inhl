using System;
using HarmonyLib;
using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class TranslationBindings
{
    private static Func<bool> logMissing = () => false;

    internal static void Hook(Harmony harmony, Func<bool> logMissingSignatures)
    {
        logMissing = logMissingSignatures;
        harmony.Patch(RequiredMethod(typeof(SceneLoader), nameof(SceneLoader.GetTranslatedText), typeof(string)),
            prefix: new HarmonyMethod(typeof(TranslationBindings), nameof(UseQuietFallback)));
    }

    private static bool UseQuietFallback(SceneLoader __instance, string __0, ref string __result)
    {
        if (logMissing()) return true;
        if (__instance.TranslationData == null) __instance.LoadCurrentTranslationData();
        if (__instance.TranslationData?.ContainsKey(__0) != false) return true;
        __result = "NO_DATA";
        return false;
    }
}
