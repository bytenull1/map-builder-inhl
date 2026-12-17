using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

namespace MapBuilder;

internal static class StockDefaultsBindings
{
    private static ManualLogSource? log;

    internal static void Hook(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        MethodInfo awake = AccessTools.DeclaredMethod(typeof(GameManager), nameof(GameManager.Awake)) ??
            throw new MissingMethodException("Original station sources require GameManager.Awake.");
        harmony.Patch(awake, prefix: new HarmonyMethod(typeof(StockDefaultsBindings), nameof(Capture)));
    }

    internal static bool StartsDisabled(Grabbable item) => item.initiallyDisabled;

    internal static bool StartsDisabled(MaintenanceBot bot) => !bot.initiallyEnabled;

    private static void Capture(GameManager __instance)
    {
        try { StockStationDefaults.Capture(__instance); }
        catch (Exception error)
        {
            StockStationDefaults.Clear();
            log?.LogError($"[assets] Could not capture original station defaults: {error}");
        }
    }
}
