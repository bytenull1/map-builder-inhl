using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;
using static MapBuilder.StationAssembly;

namespace MapBuilder;

internal sealed class DockedHatch : MonoBehaviour
{
    internal Gate? Leaves { get; set; }

    private void Start()
    {
        if (Leaves is { } gate && gate != null)
        {
            gate.Data.enabled = false;
            gate.OpenInstantly();
        }
    }
}

internal static class StationDoors
{
    /// <summary>
    /// Build a stock optimizing gate and wire its detector while the station root is inactive.
    /// </summary>
    internal static EntryDetector CreateDoor(Transform source, Transform frame, Room back, Room front, uint id)
    {
        if (source.TryGetComponent(out Docker docker))
        {
            Gate hatch = CloneGate(docker.Door, frame, id);
            var boardingZone = CreateBoardingZone<EntryDetector>(source, frame, hatch.transform.localPosition);
            StationComponentBindings.PrepareEntryDetector(boardingZone, hatch, back, front);
            return boardingZone;
        }

        if (source.GetComponentInChildren<EntryDetector>(true) is not { } stockDetector ||
            stockDetector == null || stockDetector.Door == null || stockDetector.Door.transform.parent != source ||
            stockDetector.transform.parent != source || stockDetector.GetComponent<Collider>() is not MeshCollider trigger)
            throw new InvalidDataException("The Shipyard doorway gate and entry detector could not be found.");

        Gate gate = CloneGate(stockDetector.Door, frame, id);
        CreateDoorIndicator(source, frame, gate);
        var detector = CopyPlayerZone<EntryDetector>(frame, stockDetector, trigger);
        StationComponentBindings.PrepareEntryDetector(detector, gate, back, front);
        return detector;
    }

    internal static void CreateDoorIndicator(Transform source, Transform frame, Gate gate)
    {
        Detector[] stockDetectors = source.GetComponentsInChildren<Detector>(true)
            .Where(detector => detector != null && detector.transform.parent == source).ToArray();
        if (stockDetectors.Length == 0 && source.TryGetComponent(out Detector rootDetector))
            stockDetectors = [rootDetector];
        if (stockDetectors.Length == 0) return;

        for (int index = 0; index < stockDetectors.Length; index++)
        {
            Detector stock = stockDetectors[index];
            Detector indicator = Object.Instantiate(stock, frame, false);
            indicator.name = index == 0 ? "Door indicator" : $"Door indicator ({index + 1})";
            StationTraversalBindings.PrepareDoorIndicator(indicator, gate);
            indicator.gameObject.SetActive(true);
        }

        // If a stock doorway source ever exposes only one Detector face, mirror a second synced
        // indicator onto the opposite Z face without touching the gate sweep or player clearance.
        if (stockDetectors.Length == 1)
        {
            Detector stock = stockDetectors[0];
            Detector mirrored = Object.Instantiate(stock, frame, false);
            mirrored.name = "Door indicator (2)";
            Vector3 pos = stock.transform.localPosition;
            mirrored.transform.SetLocalPositionAndRotation(
                new Vector3(pos.x, pos.y, -pos.z),
                Quaternion.Euler(0f, 180f, 0f) * stock.transform.localRotation);
            mirrored.transform.localScale = stock.transform.localScale;
            StationTraversalBindings.PrepareDoorIndicator(mirrored, gate);
            mirrored.gameObject.SetActive(true);
        }
    }

    internal static PlayerDetector CreateDoorProximity(Transform source, Transform frame)
    {
        if (source.TryGetComponent(out Docker docker))
            return CreateBoardingZone<PlayerDetector>(source, frame, docker.Door.transform.localPosition);

        if (source.GetComponentInChildren<EntryDetector>(true) is not { } stock || stock == null ||
            stock.GetComponent<Collider>() is not MeshCollider trigger)
            throw new InvalidDataException("The Shipyard doorway player detector could not be found.");
        return CopyPlayerZone<PlayerDetector>(frame, stock, trigger);
    }

    private static T CreateBoardingZone<T>(Transform source, Transform frame, Vector3 hatch) where T : PlayerDetector
    {
        EntryDetector stock = source.GetComponentInChildren<EntryDetector>(true);
        if (stock == null) throw new InvalidDataException("The Shipyard docking hatch entry detector could not be found.");
        GameObject playerZone = Child(frame, "Boarding hatch approach", stock.gameObject.layer);
        var trigger = playerZone.AddComponent<BoxCollider>();
        trigger.center = hatch + Vector3.up * 0.85f;
        trigger.size = new Vector3(1.25f, 1.7f, 2.5f);
        trigger.isTrigger = true;
        AddZoneBody(playerZone);
        return playerZone.AddComponent<T>();
    }

    private static T CopyPlayerZone<T>(Transform frame, EntryDetector stockDetector, MeshCollider trigger)
        where T : PlayerDetector
    {
        GameObject playerZone = Child(frame, stockDetector.name, stockDetector.gameObject.layer);
        playerZone.transform.SetLocalPositionAndRotation(stockDetector.transform.localPosition, stockDetector.transform.localRotation);
        playerZone.transform.localScale = stockDetector.transform.localScale;
        StockGeometry.CopyCollider(playerZone, trigger);
        AddZoneBody(playerZone);
        return playerZone.AddComponent<T>();
    }

    private static void AddZoneBody(GameObject playerZone)
    {
        var body = playerZone.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
    }

    internal static Gate CloneGate(Gate stock, Transform frame, uint id)
    {
        MonoBehaviour[] scripts = stock.GetComponentsInChildren<MonoBehaviour>(true);
        if (scripts.Any(component => component is not (Gate or AntiCrasher or NavNode)))
            throw new InvalidOperationException("Unexpected Shipyard gate scripts: " +
                string.Join(", ", scripts.Select(component => component == null ? "<missing>" : component.GetType().Name)));
        Gate gate = Object.Instantiate(stock, frame, false);
        gate.name = stock.name;
        // The game adds navigation nodes to the live door. Strip them while the clone is inactive,
        // before activating the copy, so the copy does not register stock navigation nodes.
        foreach (NavNode node in gate.GetComponentsInChildren<NavNode>(true)) Object.DestroyImmediate(node);
        gate.gameObject.SetActive(true);
        if (gate.transform.Find("PlaceRestrictionArea") is { } restriction && restriction != null)
            restriction.gameObject.SetActive(false);
        StationComponentBindings.PrepareGate(stock, gate, id);

        return gate;
    }

    internal static (FuelRefiller? Fuel, OxygenRefiller? Oxygen) CloneDockRefillers(Transform stockDocker, Transform dockModule)
    {
        Transform? stockContent = stockDocker.Find("Content");
        if (stockContent == null) return (null, null);
        GameObject content = Child(dockModule, "Content", stockContent.gameObject.layer);
        FuelRefiller? fuel = CloneTerminal<FuelRefiller>(stockContent.Find("RefillingTerminalFuel"));
        OxygenRefiller? oxygen = CloneTerminal<OxygenRefiller>(stockContent.Find("RefillingTerminalOxygen"));
        return (fuel, oxygen);

        T? CloneTerminal<T>(Transform? src) where T : Refiller
        {
            if (src == null) return null;
            GameObject copy = Object.Instantiate(src.gameObject, content.transform, false);
            copy.name = src.name;
            copy.transform.SetLocalPositionAndRotation(src.localPosition, src.localRotation);
            copy.transform.localScale = src.localScale;
            StationPropBindings.PrepareStationProp(copy, null, src);
            copy.SetActive(true);
            return copy.GetComponent<T>();
        }
    }

    /// <summary>
    /// Bind each authored wall keypad and lock the doorway it controls, when assigned.
    /// See docs/stock-assets.md.
    /// </summary>
    internal static void WireKeypads(StationDraft draft, IReadOnlyDictionary<Guid, GameObject> modules,
        IReadOnlyDictionary<Guid, Gate> gates)
    {
        foreach (StationModule module in draft.Modules.Values)
        {
            if (module.AssetId != StockCatalog.KeypadId ||
                !modules.TryGetValue(module.Id, out GameObject? instance) || instance == null) continue;
            if (instance.GetComponentInChildren<PinCodeTemp>(true) is not { } keypad || keypad == null) continue;

            string expected = string.IsNullOrWhiteSpace(module.PinCode) ? StockCatalog.DefaultPinCode : module.PinCode;
            Gate? gate = module.ControlsDoorId is { } doorId && gates.TryGetValue(doorId, out var target)
                ? target : null;
            keypad.gameObject.AddComponent<StationKeypad>().Bind(keypad, StationPropBindings.KeypadInput(keypad), expected, gate);
        }
    }
}
