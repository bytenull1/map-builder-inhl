using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

/// <summary>Authored stock layout for comparison and native source validation. See docs/station-prefabs.md.</summary>
internal sealed class StockStationSource
{
    private readonly HashSet<Transform> roomRoots;
    private readonly Transform? planetoid;
    internal Transform Content { get; }
    internal Pose Layout { get; }

    internal StockStationSource(SpaceStation station, Func<string, StockAsset?> findAsset)
    {
        if (station.ContentParent == null || station.Docker == null)
            throw new InvalidDataException($"{station.name} has no station content or docking collar.");
        StockStationDefaults.Station defaults = StockStationDefaults.Find(station) ??
            throw new InvalidDataException($"The authored layout for {station.name} was not captured when the campaign loaded.");
        Content = defaults.Content;
        Transform collar = defaults.Collar;
        Quaternion turns = Quaternion.Euler(0f, 180f, 0f) * Quaternion.Inverse(Quaternion.Inverse(Content.rotation) * collar.rotation);
        Layout = new Pose(-(turns * Content.InverseTransformPoint(collar.position)), turns);
        roomRoots = new(defaults.Rooms.Select(room => room.ContentParent));
        string? rockId = Content.name switch
        {
            "FuelStationParts" => StockCatalog.FuelPlanetoidId,
            "ShipyardStationParts" => StockCatalog.ShipyardPlanetoidId,
            _ => null
        };
        if (rockId != null && findAsset(rockId) is { } rock &&
            StockCatalog.Resolve(station.gameObject.scene, rock) is Transform liveRock && liveRock != null &&
            StockStationDefaults.CopyOf(liveRock) is Transform attached && attached != null &&
            attached.parent != null && attached.parent.parent == Content)
            planetoid = attached;
    }

    internal Transform? Planetoid => planetoid;

    internal bool CopyChild(Transform parent, Transform child) =>
        (parent != Content || child.name is not ("Asteroids" or "AsteroidCluster")) &&
        (child.gameObject.activeSelf || roomRoots.Contains(child)) &&
        !OriginalStationVisibility.IsVariant(child);

    internal static MeshFilter? VisibleMesh(Transform node) =>
        StockCatalog.SourceMesh(node) is MeshFilter mesh && mesh != null && node.GetComponent<MeshRenderer>().enabled ? mesh : null;

    private static bool IsPinFrame(Transform node)
    {
        foreach (Transform child in node)
        {
            if (child.TryGetComponent(out DoorPinCode pin) && pin.Door != null && pin.Door.transform.parent == node)
                return true;
        }
        return false;
    }

    internal static bool IsNativeSource(Transform node)
    {
        if (!IsInStockStation(node)) return false;
        if (IsPinFrame(node) || IsFuelAirlock(node)) return true;
        Room room = node.GetComponentInParent<Room>(true);
        return room != null && room.ContentParent != node && node.IsChildOf(room.ContentParent) && IsNativeProp(node);
    }

    internal static bool IsInStockStation(Transform node)
    {
        if (StockStationDefaults.Contains(node)) return true;
        if (GameManager.Instance == null || GameManager.Instance.WorldObjects == null) return false;
        foreach (Transform worldObject in GameManager.Instance.WorldObjects)
        {
            if (worldObject.TryGetComponent(out SpaceStation station) && station is not CampaignStation &&
                station.ContentParent != null && node.IsChildOf(station.ContentParent.transform)) return true;
        }
        return false;
    }

    private static bool IsNativeProp(Transform node)
    {
        if (node.GetComponentInChildren<AssistanceBot>(true) != null || node.GetComponentInChildren<Room>(true) != null)
            return false;
        if (node.TryGetComponent(out Light _)) return true;
        if (IsHolographicMonitor(node) || IsOxygenRobot(node)) return true;
        return node.GetComponentsInChildren<MonoBehaviour>(true).Any(component => component is
            LightSource or Switch or Furniture or Grabbable or Mountable or SellStation or Shop or
            VendingMachine or ChipDispenser or DecryptionTable or EquipmentHolder or PlantSpot or
            ResourceManufacturer or Furnace or SolarController or Cleanable or Drill or Poster or CryoPod or SkinChanger or ShipEditor);
    }

    private static bool IsOxygenRobot(Transform node) =>
        node.name == "OxygenBot" && node.parent != null && node.parent.name == "OxygenMainContent";

    internal static bool IsHolographicMonitor(Transform node) =>
        (node.name.StartsWith("CryoPodsMonitor", StringComparison.Ordinal) || node.name == "EquipmentHintMonitor") &&
        node.GetComponentInChildren<Canvas>(true) != null;

    private static bool IsFuelAirlock(Transform node) =>
        node.name is "AirlockMain" or "AirlockRefinery" && node.parent != null && node.parent.parent != null &&
        node.parent.parent.name == "FuelStationParts" && node.TryGetComponent(out Airlock _);

    internal static string Segment(string name, int ordinal) =>
        $"{(NeedsEscaping(name) ? Uri.EscapeDataString(name) : name)}[{ordinal}]";

    private static bool NeedsEscaping(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if ((uint)(c - 'a') <= 'z' - 'a' || (uint)(c - 'A') <= 'Z' - 'A' || (uint)(c - '0') <= '9' - '0' ||
                c is '-' or '_' or '.' or '~')
                continue;
            return true;
        }
        return false;
    }

    internal static string SceneSegment(Transform node)
    {
        int ordinal = 0;
        foreach (Transform sibling in node.parent)
        {
            if (sibling == node) break;
            if (sibling.name == node.name) ordinal++;
        }
        return Segment(node.name, ordinal);
    }

    internal static string ScenePath(Transform node)
    {
        Transform parent = node.parent;
        if (parent != null)
        {
            return ScenePath(parent) + "/" + SceneSegment(node);
        }
        int rootOrdinal = 0;
        foreach (GameObject root in node.gameObject.scene.GetRootGameObjects())
        {
            if (root == node.gameObject) break;
            if (root.name == node.name) rootOrdinal++;
        }
        return Segment(node.name, rootOrdinal);
    }
}
