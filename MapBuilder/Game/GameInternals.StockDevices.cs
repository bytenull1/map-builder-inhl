using FMODUnity;
using TMPro;
using UnityEngine;

namespace MapBuilder;

internal static class StockDeviceBindings
{
    internal static void ResetDrillProgress(Drill drill) => drill.progress = 0;

    internal static EventReference ScanSound(LifecareController source) => source.scanningSound;

    internal static (EventReference Transfer, EventReference Insert, EventReference Eject)
        CellSounds(RefillController source) =>
        (source.refillSound, source.insertSound, source.ejectSound);

    internal static EventReference GeneratorSound(FuelGenerator source) => source.workingSound;

    internal static Sprite[] PaintSamples(SkinChanger source) => source.skinPreviews;

    internal static (AnimationCurve Curve, float Speed, float Slide, float Lift,
        EventReference Open, EventReference Close) CryoMotion(CryoPodAnimator source) =>
        (source.openAnimationCurve,
            source.animationSpeed,
            source.slideRange,
            source.openRange,
            source.openEvent,
            source.closeEvent);

    internal static TMP_Text CryoStatus(CryoPodDisplay display) => display.nickname;

    internal static void UseLocalCryoPadLabel(Interactable control) => control.labelSignature = string.Empty;

    internal static void ApplyPreviewSwitchDefaults(GameObject clone)
    {
        foreach (Switch toggle in clone.GetComponentsInChildren<Switch>(true))
            toggle.Data.active = toggle.initiallyEnabled;
    }

    internal static void HidePilotWarnings(PilotDisplay display)
    {
        foreach (Alert alert in display.alerts)
            if (alert != null) alert.gameObject.SetActive(false);
    }
}
