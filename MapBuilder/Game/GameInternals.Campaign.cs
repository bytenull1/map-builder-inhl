using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using Space;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal static class CampaignGameBindings
{
    private sealed record StockSpawnArea(Vector3 Origin, float Angle);
    private static readonly ConditionalWeakTable<SpaceObject, StockSpawnArea> StockSpawnAreas = new();
    private static readonly ConditionalWeakTable<Gate, ObstructionWarning> ObstructionWarnings = new();
    private static ManualLogSource? campaignLog;
    private static FieldInfo? antiCrasherGate;
    private sealed class ObstructionWarning
    {
        internal float Next;
    }

    internal static (Vector3 Origin, float Angle) StockSpawn(SpaceObject destination) =>
        StockSpawnAreas.TryGetValue(destination, out StockSpawnArea area) ? (area.Origin, area.Angle) : (default, 0f);

    internal static FieldInfo CampaignField(Type owner, string name) => AccessTools.Field(owner, name) ??
        throw new MissingFieldException($"Campaign placement requires {owner.Name}.{name}.");

    internal static MethodInfo CampaignMethod(Type owner, string name, params Type[] arguments) =>
        AccessTools.Method(owner, name, arguments) ??
        throw new MissingMethodException($"Campaign placement requires {owner.Name}.{name}.");

    internal static void HookCampaign(Harmony harmony, ManualLogSource log)
    {
        (Type Owner, string[] Fields)[] fields =
        [
            (typeof(SpaceObject), ["mapIcon", "iconColor", "areaColor", "richPresenceName", "richPresenceImage",
                "randomAngle", "teleportPosition", "contentParent", "optimizedParent", "LODParent"]),
            (typeof(SpaceStation), ["docker", "rooms", "exitAirlock", "environment"]),
            (typeof(Docker), ["dockingPoint", "door", "entryRoom", "fuelRefiller", "oxygenRefiller"]),
            (typeof(PilotDisplay), ["mapIcons", "mapIconPrefab", "mapIconsParent"]),
            (typeof(PlayerDetector), ["onPlayerEnter", "onPlayerExit", "helmetRequired"])
        ];
        foreach (var (owner, names) in fields)
            foreach (string name in names) CampaignField(owner, name);

        campaignLog = log;
        antiCrasherGate = CampaignField(typeof(AntiCrasher), "gate");
        harmony.Patch(CampaignMethod(typeof(AntiCrasher), "OnTriggerEnter", typeof(Collider)),
            prefix: new HarmonyMethod(typeof(CampaignGameBindings), nameof(LogDockObstruction)));

        Prefix(typeof(Docker), "get_DockingOffset", nameof(StationDockingOffset));
        Prefix(typeof(SpaceObject), "CreateData", nameof(CaptureStockSpawn));
        Prefix(typeof(SpaceObject), "ApplyData", nameof(CaptureStockSpawn));
        Prefix(typeof(PilotDisplay), nameof(PilotDisplay.Scan), nameof(AddStationMapIcons));
        CampaignSaveBindings.Hook(harmony, log);

        void Prefix(Type owner, string method, string hook) => harmony.Patch(CampaignMethod(owner, method),
            prefix: new HarmonyMethod(typeof(CampaignGameBindings), hook));
    }

    private static void LogDockObstruction(AntiCrasher __instance, Collider __0)
    {
        if (__0.gameObject.layer == 0 || GameManager.Instance == null ||
            antiCrasherGate?.GetValue(__instance) is not Gate gate || gate == null || gate.FullyOpened || !gate.Opened)
            return;
        SpaceShip ship = GameManager.Instance.PlayerShip;
        if (ship.Autopilot.visibleObject is not CampaignStation station || station == null ||
            (gate != station.Docker.Door && gate != ship.Airlock.OuterDoor && gate != ship.Airlock.InnerDoor)) return;
        ObstructionWarning warning = ObstructionWarnings.GetValue(gate, _ => new ObstructionWarning());
        if (Time.unscaledTime < warning.Next) return;
        warning.Next = Time.unscaledTime + 3f;
        string side = gate == station.Docker.Door ? "station hatch" : gate == ship.Airlock.OuterDoor ? "ship outer hatch" : "ship inner hatch";
        campaignLog?.LogWarning($"[campaign] Dock '{station.name}': {side} sweep contacted '{__0.name}' " +
            $"(root '{__0.transform.root.name}', layer {__0.gameObject.layer}, " +
            $"hatch-local center {gate.transform.InverseTransformPoint(__0.bounds.center).ToString("F3")}).");
    }

    private static void CaptureStockSpawn(SpaceObject __instance)
    {
        if (__instance is CampaignStation) return;
        StockSpawnAreas.GetValue(__instance, destination => new StockSpawnArea(destination.transform.localPosition,
            (float)CampaignField(typeof(SpaceObject), "randomAngle").GetValue(destination)));
    }

    private static bool StationDockingOffset(Docker __instance, ref Vector3 __result)
    {
        if (__instance.Owner is not CampaignStation station) return true;
        // PerformDock applies station-local yaw to this offset before it translates WorldObjects.
        __result = station.transform.InverseTransformPoint(__instance.DockingPoint.position);
        return false;
    }

    private static void AddStationMapIcons(PilotDisplay __instance)
    {
        var icons = (List<MapIcon>)CampaignField(typeof(PilotDisplay), "mapIcons").GetValue(__instance);
        if (icons.Count == 0) return;
        var prefab = (MapIcon)CampaignField(typeof(PilotDisplay), "mapIconPrefab").GetValue(__instance);
        var parent = (Transform)CampaignField(typeof(PilotDisplay), "mapIconsParent").GetValue(__instance);
        foreach (Transform item in GameManager.Instance.WorldObjects)
        {
            if (!item.TryGetComponent(out CampaignStation station) || icons.Exists(icon => icon.Owner == station)) continue;
            MapIcon icon = Object.Instantiate(prefab, parent);
            icon.Init(station);
            icons.Add(icon);
        }
    }

    internal static void PrepareCampaignStation(CampaignStation station, SpaceStation stock, Docker docker, Room[] rooms,
        Environment atmosphere, Transform teleport, GameObject contentParent, GameObject optimizedParent, GameObject lodParent)
    {
        Type spaceObject = typeof(SpaceObject);
        foreach (string name in new[] { "mapIcon", "iconColor", "areaColor", "richPresenceImage" })
        {
            FieldInfo field = CampaignField(spaceObject, name);
            field.SetValue(station, field.GetValue(stock));
        }
        CampaignField(spaceObject, "richPresenceName").SetValue(station, station.name);
        CampaignField(spaceObject, "randomAngle").SetValue(station, 0f);
        CampaignField(spaceObject, "teleportPosition").SetValue(station, teleport);
        CampaignField(spaceObject, "contentParent").SetValue(station, contentParent);
        CampaignField(spaceObject, "optimizedParent").SetValue(station, optimizedParent);
        CampaignField(spaceObject, "LODParent").SetValue(station, lodParent);
        CampaignField(typeof(SpaceStation), "docker").SetValue(station, docker);
        CampaignField(typeof(SpaceStation), "rooms").SetValue(station, rooms);
        CampaignField(typeof(SpaceStation), "environment").SetValue(station, atmosphere);
        // SpaceStation wires these two events on Awake. The prefab boards through the Docker.
        var inactive = StationAssembly.Child(station.transform, "Station airlock events");
        inactive.SetActive(false);
        CampaignField(typeof(SpaceStation), "exitAirlock").SetValue(station, inactive.AddComponent<Airlock>());
    }

    internal static void WireCampaignDoor(PlayerDetector detector, Gate gate)
    {
        var enter = new UnityEvent<Player>();
        enter.AddListener(_ => gate.Open());
        var exit = new UnityEvent<Player>();
        exit.AddListener(_ => gate.Close());
        Type type = typeof(PlayerDetector);
        CampaignField(type, "onPlayerEnter").SetValue(detector, enter);
        CampaignField(type, "onPlayerExit").SetValue(detector, exit);
        CampaignField(type, "helmetRequired").SetValue(detector, false);
    }

    internal static void PrepareCampaignDocker(Docker docker, Transform point, Gate gate, Room entry, Transform root,
        FuelRefiller? fuel, OxygenRefiller? oxygen)
    {
        Type type = typeof(Docker);
        CampaignField(type, "dockingPoint").SetValue(docker, point);
        CampaignField(type, "door").SetValue(docker, gate);
        CampaignField(type, "entryRoom").SetValue(docker, entry);
        if (fuel == null || oxygen == null)
        {
            var services = StationAssembly.Child(root, "Docker controllers");
            services.SetActive(false);
            if (fuel == null) fuel = services.AddComponent<FuelRefiller>();
            if (oxygen == null) oxygen = services.AddComponent<OxygenRefiller>();
        }
        CampaignField(type, "fuelRefiller").SetValue(docker, fuel);
        CampaignField(type, "oxygenRefiller").SetValue(docker, oxygen);
    }

    internal static void RegisterStationIds(CampaignStation station, Environment atmosphere, IEnumerable<Room> rooms)
    {
        StationComponentBindings.RegisterTransient(station);
        StationComponentBindings.RegisterTransient(atmosphere);
        foreach (Room room in rooms) StationComponentBindings.RegisterTransient(room);
    }
}
