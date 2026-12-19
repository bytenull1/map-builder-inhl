using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class HatchStatusReadout : MonoBehaviour
{
    // Build binds these stock controls before the station is activated.
    private TMP_Text hatchLabel = null!;
    private TMP_Text lockLabel = null!;
    private TMP_Text movementLabel = null!;
    private TMP_Text rotationLabel = null!;
    private TMP_Text pressureLabel = null!;
    private Slider pressureGauge = null!;
    private Image lockIcon = null!;
    private Image lockGlow = null!;
    private Image movementGlow = null!;
    private Image rotationGlow = null!;
    private bool configured;
    private Gate? hatch;
    private Docker? dock;
    private SpaceShip? observedShip;
    private Slider? shipPressure;
    private bool pressureInitialized;
    private int? pressurePercent;

    internal static void Build(Transform source, GameObject module, bool configured)
    {
        Transform? canvas = source.Find("DisplayCanvas");
        if (canvas == null) throw new InvalidDataException("Wall status display is missing its stock canvas.");
        Transform screen = Object.Instantiate(canvas, module.transform, false);
        screen.name = canvas.name;
        Transform? panel = screen.Find("Display");
        if (panel == null) throw new InvalidDataException("Wall status display is missing its stock panel.");

        var readout = module.AddComponent<HatchStatusReadout>();
        readout.configured = configured;
        readout.hatchLabel = Require<TMP_Text>(panel, "Bottom/StatusLabel (1)");
        if (readout.hatchLabel.TryGetComponent(out Translation stockTitle)) Object.DestroyImmediate(stockTitle);
        readout.hatchLabel.enableAutoSizing = false;
        readout.hatchLabel.fontSize = 3.2f;
        readout.lockLabel = Require<TMP_Text>(panel, "LockValue");
        readout.movementLabel = Require<TMP_Text>(panel, "PositionValue");
        readout.rotationLabel = Require<TMP_Text>(panel, "RotationValue");
        readout.lockIcon = Require<Image>(panel, "Bottom/Lock");
        readout.lockGlow = Require<Image>(panel, "LockGlowBack/PositionGlow");
        readout.movementGlow = Require<Image>(panel, "PositionGlowBack/PositionGlow");
        readout.rotationGlow = Require<Image>(panel, "RotationGlowBack/PositionGlow");
        readout.pressureGauge = Require<Slider>(panel, "ValueSlider");
        readout.pressureLabel = Object.Instantiate(readout.lockLabel, readout.pressureGauge.transform, false);
        readout.pressureLabel.name = "PressureValue";
        // Fit the readout inside the vertical stock gauge, in front of the fill.
        Require<Image>(panel, "ValueSlider/Image").enabled = false;
        RectTransform pressure = readout.pressureLabel.rectTransform;
        pressure.anchorMin = Vector2.zero;
        pressure.anchorMax = Vector2.one;
        pressure.offsetMin = new Vector2(0.2f, 0.5f);
        pressure.offsetMax = new Vector2(-0.2f, -0.5f);
        pressure.anchoredPosition3D = new Vector3(pressure.anchoredPosition.x, pressure.anchoredPosition.y, -0.5f);
        readout.pressureLabel.alignment = TextAlignmentOptions.Center;
        readout.pressureLabel.enableAutoSizing = false;
        readout.pressureLabel.fontSize = 1.55f;
        readout.pressureLabel.color = Color.white;
        readout.pressureLabel.gameObject.SetActive(true);

        StationPropPresentationBindings.StabilizeWorldSpaceUI(screen.gameObject);
        readout.LateUpdate();
    }

    private static T Require<T>(Transform panel, string path) where T : Component
    {
        Transform? node = panel.Find(path);
        if (node != null && node.TryGetComponent(out T component)) return component;
        throw new InvalidDataException($"Wall status display is missing {typeof(T).Name} at '{path}'.");
    }

    internal void Connect(Gate target, Docker? owner)
    {
        hatch = target;
        dock = owner;
    }

    private void LateUpdate()
    {
        Gate? gate = hatch;
        Set(hatchLabel, gate == null ? (configured ? "HATCH N/A" : "HATCH UNLINKED") :
            gate.FullyOpened ? "HATCH OPEN" : gate.Opened ? "HATCH MOVING" : "HATCH CLOSED");
        bool locked = gate != null && gate.Locked;
        Set(lockLabel, gate == null ? "N/A" : locked ? "LOCKED" : "UNLOCKED");
        lockIcon.enabled = locked;
        lockGlow.enabled = gate != null && !locked;

        SpaceShip? ship = dock != null ? dock.DockedShip : null;
        if (ship != observedShip)
        {
            observedShip = ship;
            Airlock? airlock = ship != null ? ship.Airlock : null;
            AirlockDisplay? screen = airlock != null ? airlock.Display : null;
            shipPressure = screen != null ? screen.GetComponentInChildren<Slider>(true) : null;
        }

        // Read the same normalized pressure gauge shown inside the docked ship's airlock.
        int? percent = ship != null && shipPressure != null ? Mathf.RoundToInt(shipPressure.value * 100f) : null;
        if (!pressureInitialized || percent != pressurePercent)
        {
            pressureInitialized = true;
            pressurePercent = percent;
            pressureGauge.SetValueWithoutNotify(percent is { } value ? Mathf.Max(0, value) / 100f : 0f);
            pressureLabel.text = percent is { } display ? $"PRESSURE {display}%" : "PRESSURE N/A";
        }

        ShipMovementManager? movement = ship != null ? ship.ShipMovementManager : null;
        bool translating = movement != null && movement.CurrentVelocity != 0f;
        bool rotating = movement != null && movement.TotalCurrentSteer != 0f;
        Set(movementLabel, movement == null ? "N/A" : translating ? "DYNAMIC" : "STATIC");
        Set(rotationLabel, movement == null ? "N/A" : rotating ? "DYNAMIC" : "STATIC");
        movementGlow.enabled = movement != null && !translating;
        rotationGlow.enabled = movement != null && !rotating;
    }

    private static void Set(TMP_Text label, string value)
    {
        if (label.text != value) label.text = value;
    }
}
