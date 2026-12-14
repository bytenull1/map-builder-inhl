using FMODUnity;
using TMPro;
using UnityEngine;
using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class StockDeviceBindings
{
    internal static void ResetDrillProgress(Drill drill) =>
        RequiredField(typeof(Drill), "progress").SetValue(drill, (byte)0);

    internal static EventReference ScanSound(LifecareController source) =>
        (EventReference)RequiredField(typeof(LifecareController), "scanningSound").GetValue(source);

    internal static (EventReference Transfer, EventReference Insert, EventReference Eject)
        CellSounds(RefillController source) =>
        (CellSound(source, "refillSound"), CellSound(source, "insertSound"), CellSound(source, "ejectSound"));

    private static EventReference CellSound(RefillController source, string field) =>
        (EventReference)RequiredField(typeof(RefillController), field).GetValue(source);

    internal static EventReference GeneratorSound(FuelGenerator source) =>
        (EventReference)RequiredField(typeof(FuelGenerator), "workingSound").GetValue(source);

    internal static Sprite[] PaintSamples(SkinChanger source) =>
        (Sprite[])RequiredField(typeof(SkinChanger), "skinPreviews").GetValue(source);

    internal static (AnimationCurve Curve, float Speed, float Slide, float Lift,
        EventReference Open, EventReference Close) CryoMotion(CryoPodAnimator source) =>
        ((AnimationCurve)RequiredField(typeof(CryoPodAnimator), "openAnimationCurve").GetValue(source),
            (float)RequiredField(typeof(CryoPodAnimator), "animationSpeed").GetValue(source),
            (float)RequiredField(typeof(CryoPodAnimator), "slideRange").GetValue(source),
            (float)RequiredField(typeof(CryoPodAnimator), "openRange").GetValue(source),
            (EventReference)RequiredField(typeof(CryoPodAnimator), "openEvent").GetValue(source),
            (EventReference)RequiredField(typeof(CryoPodAnimator), "closeEvent").GetValue(source));

    internal static TMP_Text CryoStatus(CryoPodDisplay display) =>
        (TMP_Text)RequiredField(typeof(CryoPodDisplay), "nickname").GetValue(display);

    internal static void UseLocalCryoPadLabel(Interactable control) =>
        RequiredField(typeof(Interactable), "labelSignature").SetValue(control, string.Empty);

    internal static void ApplyPreviewSwitchDefaults(GameObject clone)
    {
        var initiallyEnabled = RequiredField(typeof(Switch), "initiallyEnabled");
        foreach (Switch toggle in clone.GetComponentsInChildren<Switch>(true))
            toggle.Data.active = (bool)initiallyEnabled.GetValue(toggle);
    }

    internal static void HidePilotWarnings(PilotDisplay display)
    {
        var alerts = (Alert[])RequiredField(typeof(PilotDisplay), "alerts").GetValue(display);
        foreach (Alert alert in alerts)
            if (alert != null) alert.gameObject.SetActive(false);
    }
}
