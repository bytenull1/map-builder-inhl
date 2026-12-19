using System;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal static class StockDeviceAssembly
{
    internal const string ScreenPath = "DisplayCanvas/Display";

    internal static void Build(Transform source, Transform module, StockAsset asset, Vector3 scale)
    {
        // Match the normalized model's transform, including nonuniform authored scales.
        module.localScale = scale;
        GameObject clone = Object.Instantiate(source.gameObject, module, false);
        clone.transform.SetLocalPositionAndRotation(asset.Offset, asset.Orientation);
        clone.transform.localScale = Vector3.one;

        // Ship controllers can discover the suspended campaign ship in Awake. Strip the
        // clone under the inactive Playtest root before binding or activating any controls.
        // LoadingAnimator requires FadingAnimator. Remove the dependent before stripping unused faders.
        foreach (LoadingAnimator loading in clone.GetComponentsInChildren<LoadingAnimator>(true))
            Object.DestroyImmediate(loading);
        foreach (MonoBehaviour behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null) continue;
            Type type = behaviour.GetType();
            if (type.Assembly == typeof(Controller).Assembly && !Retain(type, behaviour, asset.Id))
                Object.DestroyImmediate(behaviour);
        }

        foreach (Interactable control in clone.GetComponentsInChildren<Interactable>(true))
            StationPropBindings.ClearControlEvents(control);
        foreach (GraphicRaycaster raycaster in clone.GetComponentsInChildren<GraphicRaycaster>(true))
            raycaster.enabled = false;
        foreach (Selectable selectable in clone.GetComponentsInChildren<Selectable>(true))
            selectable.interactable = false;
        StationPropPresentationBindings.DisconnectOriginalSceneEvents(clone);
        StationPropBindings.PrepareStationProp(clone, null, source);
        StockDeviceBindings.ApplyPreviewSwitchDefaults(clone);

        if (asset.Id is StockCatalog.ClimatePanelId or StockCatalog.OxygenPanelId)
            StationDevicePreview.Bind(clone, asset.Id);
        else if (asset.Id is StockCatalog.FuelRefillerId or StockCatalog.OxygenRefillerId)
            DisableRefiller(clone);
        else
            clone.AddComponent<EquipmentPreview>().Bind(source, asset.Id);
    }

    private static bool Retain(Type type, MonoBehaviour behaviour, string id)
    {
        if (type == typeof(Interactable) || type == typeof(Space.Button) || type == typeof(Switch) ||
            type == typeof(MovementAnimator) || type == typeof(Space.PointLight) ||
            type == typeof(AntiMirror) || type == typeof(Translation))
            return true;

        return id switch
        {
            StockCatalog.ClimatePanelId => type == typeof(ClimateDisplay),
            StockCatalog.OxygenPanelId => type == typeof(OxygenDisplay),
            StockCatalog.CellLoaderId => type == typeof(ItemDetector) || type == typeof(ResourceControllerDisplay),
            StockCatalog.CryoCapsuleId => type == typeof(CryoPodDisplay) || type == typeof(FadingAnimator),
            StockCatalog.SuitTerminalId or StockCatalog.ShipSkinChangerId => type == typeof(SkinChangerDisplay),
            StockCatalog.BreakerPanelId => type == typeof(BatteryDisplay) || type == typeof(FadingAnimator) ||
                type == typeof(Gate) && behaviour.name == "ElectricityPanelGate",
            StockCatalog.FuelGeneratorId => type == typeof(ShakeAnimator),
            StockCatalog.StatusScreenId => type == typeof(FadingAnimator),
            StockCatalog.PilotConsoleId => type == typeof(PilotDisplay) || type == typeof(FadingAnimator) ||
                type == typeof(Alert),
            _ => false
        };
    }

    internal static void DisableRefiller(GameObject terminal)
    {
        var screen = terminal.transform.Find(ScreenPath);
        if (screen != null)
            screen.gameObject.SetActive(false);
        foreach (Interactable control in terminal.GetComponentsInChildren<Interactable>(true))
        {
            StationPropBindings.ClearControlEvents(control);
            control.OnInteracted.AddListener(_ => ShipyardBindings.ShowDisabledTerminal("Requires a docked campaign ship."));
        }
    }

    internal static Transform Find(Transform root, string path)
    {
        Transform? node = root.Find(path);
        if (node != null) return node;
        throw new InvalidDataException($"Device preview '{root.name}' is missing '{path}'.");
    }

    internal static T Require<T>(Transform root, string path) where T : Component
    {
        Transform node = Find(root, path);
        if (node.TryGetComponent(out T component)) return component;
        throw new InvalidDataException($"Device preview '{root.name}' is missing {typeof(T).Name} at '{path}'.");
    }

    internal static TMP_Text LocalLabel(Transform root, string path)
    {
        TMP_Text label = Require<TMP_Text>(root, path);
        if (label.TryGetComponent(out Translation translation)) Object.DestroyImmediate(translation);
        return label;
    }
}
