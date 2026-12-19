using System;
using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal static class StationControlWiring
{
    internal static void Connect(StationDraft draft, IReadOnlyDictionary<Guid, GameObject> modules,
        IReadOnlyDictionary<Guid, Gate> gates)
    {
        foreach (StationModule module in draft.Modules.Values)
        {
            if (module.Wire is not { } wire || !modules.TryGetValue(module.Id, out GameObject? source) || source == null)
                continue;

            if (wire.Action == WiringAction.ToggleLight && modules.TryGetValue(wire.TargetId, out GameObject? fixture) &&
                fixture != null && fixture.GetComponentInChildren<LightSource>(true) is LightSource light && light != null)
            {
                Interactable control = source.GetComponent<Interactable>();
                control.OnInteracted.AddListener(_ =>
                {
                    if (light == null) return;
                    light.Enabled = !light.Enabled;
                    if (light.Enabled) StationPropBindings.PlayLightSwitchSound(light);
                });
            }
            else if (gates.TryGetValue(wire.TargetId, out Gate? gate) && gate != null)
            {
                if (wire.Action == WiringAction.ReadHatch)
                {
                    if (source.TryGetComponent(out HatchStatusReadout display))
                    {
                        modules.TryGetValue(wire.TargetId, out GameObject? target);
                        display.Connect(gate, target != null ? target.GetComponent<Docker>() : null);
                    }
                }
                else if (wire.Action == WiringAction.OpenDoor && modules.TryGetValue(wire.TargetId, out GameObject? door) &&
                    door != null && door.GetComponentInChildren<PlayerDetector>(true) is PlayerDetector proximity && proximity != null)
                {
                    if (!gate.TryGetComponent(out DoorOpenRequest request))
                    {
                        request = gate.gameObject.AddComponent<DoorOpenRequest>();
                        request.Bind(gate, proximity);
                    }
                    source.GetComponent<Interactable>().OnInteracted.AddListener(_ => request.Open());
                }
            }
        }
    }
}

internal sealed class DoorOpenRequest : MonoBehaviour
{
    private Gate? gate;
    private bool occupied;
    private float? closeAt;

    internal void Bind(Gate target, PlayerDetector detector)
    {
        gate = target;
        detector.OnPlayerEnter.AddListener(_ => { occupied = true; closeAt = null; });
        detector.OnPlayerExit.AddListener(_ => { occupied = false; closeAt = null; });
    }

    internal void Open()
    {
        if (gate == null || !gate.isActiveAndEnabled || !gate.Powered) return;
        if (gate.Locked)
        {
            gate.Open();
            return;
        }
        // The normal approach detector owns the close when a player crosses its zone.
        closeAt = null;
        if (gate.FullyOpened) HoldOpen();
        else gate.Open(HoldOpen);
    }

    private void HoldOpen()
    {
        if (!occupied) closeAt = Time.time + 3f;
    }

    private void Update()
    {
        if (closeAt is not { } deadline || Time.time < deadline) return;
        closeAt = null;
        if (gate != null && !occupied && gate.FullyOpened) gate.Close();
    }

    private void OnDisable() => closeAt = null;
}
