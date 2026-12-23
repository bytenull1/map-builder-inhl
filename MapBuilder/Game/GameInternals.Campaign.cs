using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using Space;
using Space.Data;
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
    private sealed class ObstructionWarning
    {
        internal float Next;
    }

    internal static (Vector3 Origin, float Angle) StockSpawn(SpaceObject destination) =>
        StockSpawnAreas.TryGetValue(destination, out StockSpawnArea area) ? (area.Origin, area.Angle) : (default, 0f);

    internal static MethodInfo CampaignMethod(Type owner, string name, params Type[] arguments) =>
        AccessTools.DeclaredMethod(owner, name, arguments) ??
        throw new MissingMethodException($"Campaign placement requires {owner.Name}.{name}.");

    internal static MethodInfo CampaignPropertyGetter(Type owner, string property) =>
        AccessTools.DeclaredPropertyGetter(owner, property) ??
        throw new MissingMethodException($"Campaign placement requires {owner.Name}.{property} getter.");

    internal static void HookCampaign(Harmony harmony, ManualLogSource log)
    {
        campaignLog = log;
        harmony.Patch(CampaignMethod(typeof(AntiCrasher), nameof(AntiCrasher.OnTriggerEnter), typeof(Collider)),
            prefix: new HarmonyMethod(typeof(CampaignGameBindings), nameof(LogDockObstruction)));

        harmony.Patch(CampaignPropertyGetter(typeof(Docker), nameof(Docker.DockingOffset)),
            prefix: new HarmonyMethod(typeof(CampaignGameBindings), nameof(StationDockingOffset)));
        Prefix(typeof(SpaceObject), nameof(SpaceObject.CreateData), nameof(CaptureStockSpawn));
        Prefix(typeof(SpaceObject), nameof(SpaceObject.ApplyData), nameof(CaptureStockSpawn));
        Prefix(typeof(PilotDisplay), nameof(PilotDisplay.Scan), nameof(AddStationMapIcons));
        CampaignSaveBindings.Hook(harmony, log);

        void Prefix(Type owner, string method, string hook) => harmony.Patch(CampaignMethod(owner, method),
            prefix: new HarmonyMethod(typeof(CampaignGameBindings), hook));
    }

    private static void LogDockObstruction(AntiCrasher __instance, Collider __0, bool __runOriginal)
    {
        if (!__runOriginal) return;
        Gate? gate = __instance.gate;
        if (__0.gameObject.layer == 0 || GameManager.Instance == null ||
            gate == null || gate.FullyOpened || !gate.Opened)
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
            $"hatch-local center {gate.transform.InverseTransformPoint(__0.bounds.center).ToString("F3", CultureInfo.InvariantCulture)}).");
    }

    private static void CaptureStockSpawn(SpaceObject __instance)
    {
        if (__instance is CampaignStation) return;
        StockSpawnAreas.GetValue(__instance, destination => new StockSpawnArea(destination.transform.localPosition,
            destination.randomAngle));
    }

    private static bool StationDockingOffset(Docker __instance, ref Vector3 __result, bool __runOriginal)
    {
        if (!__runOriginal || __instance.Owner is not CampaignStation station) return true;
        // PerformDock applies station-local yaw to this offset before it translates WorldObjects.
        __result = station.transform.InverseTransformPoint(__instance.DockingPoint.position);
        return false;
    }

    private static void AddStationMapIcons(PilotDisplay __instance, bool __runOriginal)
    {
        if (!__runOriginal) return;
        List<MapIcon> icons = __instance.mapIcons;
        if (icons.Count == 0) return;
        foreach (Transform item in GameManager.Instance.WorldObjects)
        {
            if (!item.TryGetComponent(out CampaignStation station) || icons.Exists(icon => icon.Owner == station))
                continue;
            MapIcon icon = Object.Instantiate(__instance.mapIconPrefab, __instance.mapIconsParent);
            icon.Init(station);
            icons.Add(icon);
        }
    }

    internal static void PrepareCampaignStation(CampaignStation station, SpaceStation stock, Docker docker, Room[] rooms,
        Environment atmosphere, Transform teleport, GameObject contentParent, GameObject optimizedParent, GameObject lodParent)
    {
        station.mapIcon = stock.mapIcon;
        station.iconColor = stock.iconColor;
        station.areaColor = stock.areaColor;
        station.richPresenceImage = stock.richPresenceImage;
        station.richPresenceName = station.name;
        station.randomAngle = 0f;
        station.teleportPosition = teleport;
        station.contentParent = contentParent;
        station.optimizedParent = optimizedParent;
        station.LODParent = lodParent;
        station.docker = docker;
        station.rooms = rooms;
        station.environment = atmosphere;
        // SpaceStation wires these two events on Awake. The prefab boards through the Docker.
        var inactive = StationAssembly.Child(station.transform, "Station airlock events");
        inactive.SetActive(false);
        station.exitAirlock = inactive.AddComponent<Airlock>();
    }

    internal static void WireCampaignDoor(PlayerDetector detector, Gate gate)
    {
        var enter = new UnityEvent<Player>();
        enter.AddListener(_ => gate.Open());
        var exit = new UnityEvent<Player>();
        exit.AddListener(_ => gate.Close());
        detector.onPlayerEnter = enter;
        detector.onPlayerExit = exit;
        detector.helmetRequired = false;
    }

    internal static void PrepareCampaignDocker(Docker docker, Transform point, Gate gate, Room entry, Transform root,
        FuelRefiller? fuel, OxygenRefiller? oxygen)
    {
        docker.dockingPoint = point;
        docker.door = gate;
        docker.entryRoom = entry;
        if (fuel == null || oxygen == null)
        {
            var services = StationAssembly.Child(root, "Docker controllers");
            services.SetActive(false);
            if (fuel == null) fuel = services.AddComponent<FuelRefiller>();
            if (oxygen == null) oxygen = services.AddComponent<OxygenRefiller>();
        }
        docker.fuelRefiller = fuel;
        docker.oxygenRefiller = oxygen;
    }

    internal static void CacheSceneObject<T>(GameManager game, SaveObject<T> item) where T : SaveObjectData
    {
        uint id = item.EditorID;
        if (id != 0 && ReferenceEquals(item.GetComponent<ISavable>(), item))
            game.foundObjects[id] = item.gameObject;
    }

    internal static void RegisterSceneObject<T>(GameManager game, SaveObject<T> item, CampaignSceneIds? sceneIds = null)
        where T : SaveObjectData
    {
        StationComponentBindings.RegisterTransient(item);
        CacheSceneObject(game, item);
        sceneIds?.Add(item.EditorID);
    }

    internal static void RegisterStationIds(GameManager game, CampaignStation station, Environment atmosphere,
        IEnumerable<Room> rooms, CampaignSceneIds? sceneIds = null)
    {
        RegisterSceneObject(game, station, sceneIds);
        RegisterSceneObject(game, atmosphere, sceneIds);
        foreach (Room room in rooms) RegisterSceneObject(game, room, sceneIds);
    }
}

/// <summary>Single-pass index of existing scene ISavable IDs to avoid repeated full-scene walks during restore.</summary>
internal sealed class CampaignSceneIds
{
    private readonly HashSet<uint> ids;

    private CampaignSceneIds(HashSet<uint> ids) => this.ids = ids;

    internal static CampaignSceneIds Capture(GameManager game)
    {
        var ids = new HashSet<uint>();
        foreach (GameObject root in game.gameObject.scene.GetRootGameObjects())
            Collect(root.transform, ids);
        return new CampaignSceneIds(ids);
    }

    internal bool Contains(uint id) => ids.Contains(id);

    internal void Add(uint id)
    {
        if (id != 0) ids.Add(id);
    }

    private static void Collect(Transform node, HashSet<uint> ids)
    {
        if (node.TryGetComponent(out ISavable savable) && savable.EditorID != 0)
            ids.Add(savable.EditorID);
        int count = node.childCount;
        for (int index = 0; index < count; index++)
            Collect(node.GetChild(index), ids);
    }
}
