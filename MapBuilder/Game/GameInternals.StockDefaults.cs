using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

namespace MapBuilder;

internal static class StockDefaultsBindings
{
    private static ManualLogSource? log;
    private static FieldInfo? initiallyDisabled;
    private static FieldInfo? maintenanceBotInitiallyEnabled;

    internal static void Hook(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        initiallyDisabled = AccessTools.Field(typeof(Grabbable), "initiallyDisabled") ??
            throw new MissingFieldException("Original station sources require Grabbable.initiallyDisabled.");
        maintenanceBotInitiallyEnabled = PlaytestGameBindings.RequiredField(typeof(MaintenanceBot), "initiallyEnabled");
        MethodInfo awake = AccessTools.DeclaredMethod(typeof(GameManager), "Awake") ??
            throw new MissingMethodException("Original station sources require GameManager.Awake.");
        harmony.Patch(awake, prefix: new HarmonyMethod(typeof(StockDefaultsBindings), nameof(Capture)));
    }

    internal static bool StartsDisabled(Grabbable item) => initiallyDisabled?.GetValue(item) is true;

    internal static bool StartsDisabled(MaintenanceBot bot) => maintenanceBotInitiallyEnabled?.GetValue(bot) is false;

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
