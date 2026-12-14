using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine.Events;

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class PlaytestMenuBindings
{
    private static readonly HashSet<string> BlockedPlaytestCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "save", "load", "start_sequence", "complete_sequence",
        "start_event", "reset_events", "teleport_ship", "dock",
        "set_creature_reputation", "set_creature_enabled",
        "add_upgrade_points", "set_tick_time"
    };

    private static MethodInfo? prepareEvent;
    private static MethodInfo? invokeListener;
    private static MethodInfo? setMenuClosed;
    private static FieldInfo? inventoryMoving;

    internal static void Resolve()
    {
        inventoryMoving = RequiredField(typeof(EquipmentSystem), "moving");
        prepareEvent = RequiredMethod(typeof(UnityEventBase), "PrepareInvoke");
        invokeListener = RequiredMethod(prepareEvent.ReturnType.GetGenericArguments()[0], "Invoke", typeof(object[]));
        setMenuClosed = RequiredMethod(typeof(Menu), "set_OnClosed", typeof(UnityEvent<Menu>));
    }

    internal static void Hook(Harmony harmony)
    {
        harmony.Patch(RequiredMethod(typeof(Menu), nameof(Menu.Open)),
            new HarmonyMethod(typeof(PlaytestMenuBindings), nameof(AllowMenu)));
        harmony.Patch(RequiredMethod(typeof(ConsoleMenu), nameof(ConsoleMenu.InputCommand), typeof(string)),
            new HarmonyMethod(typeof(PlaytestMenuBindings), nameof(FilterPlaytestCommand)));
    }

    internal static bool InventoryMoving(EquipmentSystem equipment) =>
        (bool)inventoryMoving!.GetValue(equipment); // Verified before Playtest is enabled.

    internal static void NotifyRestored(UnityEventBase notification, object[] args, string name, ManualLogSource log)
    {
        TryPlaytestCleanup(log, $"prepare {name} notification", () =>
        {
            // PrepareInvoke supplies Unity's ordered runtime and persistent calls. Snapshot before invoking listeners.
            var calls = (IEnumerable)prepareEvent!.Invoke(notification, null); // Verified before Playtest is enabled.
            foreach (object call in calls.Cast<object>().ToArray())
                TryPlaytestCleanup(log, $"notify {name} subscriber", () => invokeListener!.Invoke(call, [args]));
        });
    }

    internal static void ClosePlaytestMenus(ManualLogSource log)
    {
        while (UINavigator.TopMenu is Menu top && (top is InventoryMenu or ConsoleMenu))
        {
            WithSafeMenuClose(top, log, top.Close);
            if (UINavigator.TopMenu == top) break;
        }
    }

    internal static void WithSafeMenuClose(Menu menu, ManualLogSource log, Action close)
    {
        UnityEvent<Menu> listeners = menu.OnClosed;
        var safeClosed = new UnityEvent<Menu>();
        safeClosed.AddListener(closed => NotifyRestored(listeners, [closed], "menu close", log));
        // Preserve the point inside native Close at which the game sends OnClosed.
        setMenuClosed!.Invoke(menu, [safeClosed]); // Verified before Playtest is enabled.
        try { close(); }
        finally { setMenuClosed.Invoke(menu, [listeners]); }
    }

    private static bool AllowMenu(Menu __instance) => ActivePlaytest == null || __instance is InventoryMenu or ConsoleMenu;

    private static bool FilterPlaytestCommand(ConsoleMenu __instance, string __0)
    {
        if (ActivePlaytest == null || string.IsNullOrWhiteSpace(__0)) return true;
        string[] parts = __0.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return true;
        string cmd = parts[0];
        bool blockSpaceTeleport = cmd.Equals("teleport", StringComparison.OrdinalIgnoreCase) && parts.Length == 2;
        if (!BlockedPlaytestCommands.Contains(cmd) && !blockSpaceTeleport) return true;
        RequiredMethod(typeof(ConsoleMenu), "Print", typeof(string)).Invoke(__instance,
            [$"<color=#ffa555>Playtest:</color> '{cmd}' is disabled during playtest to protect campaign state."]);
        return false;
    }

}
