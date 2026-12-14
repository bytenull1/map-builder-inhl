using System;
using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private static readonly WiringAction[] availableWiringActions =
        [WiringAction.ToggleLight, WiringAction.OpenDoor, WiringAction.ReadHatch];
    private (Guid Source, WiringAction Action)? wiringPick;
    private bool showWiring;

    private void DrawWiringInspector(StationModule module)
    {
        bool source = false;
        foreach (WiringAction action in availableWiringActions)
            source |= StationWiring.CanUse(module.AssetId, action);

        bool heading = source;
        if (source)
        {
            gui.Heading("Wiring");
            if (module.Wire is { } wire && Draft.Modules.TryGetValue(wire.TargetId, out StationModule? target))
            {
                DrawWiringEndpoint(StationWiring.Label(wire.Action), target);
                gui.Button("Clear connection", () =>
                {
                    CancelWiring();
                    Draft.SetWire(module.Id, null);
                });
            }

            if (wiringPick is { } pick && pick.Source == module.Id)
            {
                GUILayout.Label("Click an outlined target in the viewport or choose it below.", styles.WrappedLabelStyle);
                gui.Button("Cancel target picking", () => CancelWiring());
                DrawWiringChoices(pick.Action);
            }
            else
            {
                foreach (WiringAction action in availableWiringActions)
                {
                    if (!StationWiring.CanUse(module.AssetId, action)) continue;
                    gui.Button($"{StationWiring.Label(action)} · Pick target", () =>
                    {
                        SetTool(WorkspaceTool.Select);
                        wiringPick = (module.Id, action);
                        status = "Click a compatible target in the viewport. Esc cancels.";
                    });
                }
            }
        }

        foreach (StationModule other in Draft.Modules.Values)
        {
            string? name = other.Wire is { } link && link.TargetId == module.Id ? StationWiring.Label(link.Action) :
                other.ControlsDoorId == module.Id ? "Keypad unlock" : null;
            if (name == null) continue;
            if (!heading)
            {
                gui.Heading("Wiring");
                heading = true;
            }
            DrawWiringEndpoint(name, other);
        }
    }

    private void DrawWiringEndpoint(string action, StationModule endpoint)
    {
        string name = projection.ModuleName(endpoint);
        if (endpoint.RoomId is { } room && Draft.Rooms.TryGetValue(room, out StationRoom? owner))
            name += $" ({owner.Name})";
        gui.Button($"{action} · {name}", () =>
        {
            SetTool(WorkspaceTool.Select);
            if (!InRoomView(Draft, endpoint)) SetIsolatedRoom(null);
            if (hiddenModules.Remove(endpoint.Id)) RefreshObjectVisibility();
            SelectModule(endpoint.Id);
            FrameSelection();
        });
    }

    private bool CancelWiring()
    {
        if (wiringPick == null) return false;
        wiringPick = null;
        status = "";
        return true;
    }

    private bool PickWiringTarget(Ray ray)
    {
        if (wiringPick is not { } pick) return false;
        if (selectedModule != pick.Source || !Draft.Modules.ContainsKey(pick.Source))
        {
            CancelWiring();
            return false;
        }
        Predicate<Guid>? gateTarget = pick.Action == WiringAction.ToggleLight ? null :
            id => Draft.Modules.TryGetValue(id, out StationModule? module) && StationWiring.CanTarget(module.AssetId, pick.Action);
        Guid? target = placement.PickModule(ray, Camera.farClipPlane, unpickableModules, gateTarget);
        if (target is { } id && ConnectWiringTarget(id)) return true;
        status = pick.Action == WiringAction.OpenDoor && target is { } hatch &&
            Draft.Modules[hatch].AssetId == StockCatalog.DockedHatchId
            ? "This docked hatch stays open. It can be linked to a wall status display."
            : $"Choose a compatible target for {StationWiring.Label(pick.Action).ToLowerInvariant()}.";
        return true;
    }

    private bool ConnectWiringTarget(Guid target)
    {
        if (wiringPick is not { } pick || selectedModule != pick.Source ||
            !Draft.SetWire(pick.Source, new ModuleWire(pick.Action, target))) return false;
        CancelWiring();
        status = $"Connected to {projection.ModuleName(Draft.Modules[target])}.";
        return true;
    }

    private void DrawWiringChoices(WiringAction action)
    {
        bool foundCompatible = false;
        foreach (Instance instance in projection.WiringTargets(action, unpickableModules))
        {
            StationModule target = instance.Module;
            bool compatible = StationWiring.CanTarget(target.AssetId, action);
            foundCompatible |= compatible;
            string name = projection.ModuleName(target);
            if (!compatible) name += " · display only";
            Vector3 position = target.Pose.position;
            string label = FormattableString.Invariant($"{name} · ({position.x:0.##}, {position.y:0.##}, {position.z:0.##})");
            gui.Button(label, () => ConnectWiringTarget(target.Id), compatible);
        }
        if (!foundCompatible) GUILayout.Label("No compatible targets are visible.", styles.WrappedLabelStyle);
    }
}
