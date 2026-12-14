using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private readonly HashSet<Guid> selectedModules = [];
    private readonly HashSet<Guid> hiddenModules = [];
    private readonly HashSet<Guid> unpickableModules = [];
    private Guid? selectedModule;
    private bool localAxes;
    private bool useSelectionCenter = true;

    private StationModule? Selected() => selectedModule is { } id && Draft.Modules.TryGetValue(id, out StationModule? module)
        ? module : null;

    private IEnumerable<StationModule> Selection()
    {
        foreach (Guid id in selectedModules)
            if (Draft.Modules.TryGetValue(id, out StationModule? module)) yield return module;
    }

    private void SelectModule(Guid? id, bool reveal = true, bool toggle = false)
    {
        CancelWiring();
        if (!toggle) selectedModules.Clear();
        if (id is { } module)
        {
            if (toggle && selectedModules.Remove(module))
            {
                if (selectedModule == module) selectedModule = FirstSelectedId();
            }
            else
            {
                selectedModules.Add(module);
                selectedModule = module;
                if (reveal) hierarchy.Reveal(module);
            }
        }
        else if (!toggle) selectedModule = null;
        inspectRoom = false;
        status = "";
    }

    private Guid? FirstSelectedId() => selectedModules.Count == 0 ? null : selectedModules.First();

    private void PickModule(Ray ray, bool toggle)
    {
        Guid? id = placement.PickModule(ray, Camera.farClipPlane, unpickableModules);
        if (id.HasValue || !toggle) SelectModule(id, toggle: toggle);
    }

    private void SelectBox(Rect box, bool additive)
    {
        if (!additive) SelectModule(null);
        foreach (Instance instance in projection.Instances)
        {
            StationModule module = instance.Module;
            if (!instance.Object.activeSelf || instance.Colliders.Length == 0 || unpickableModules.Contains(module.Id))
                continue;
            Vector3 point = Camera.WorldToScreenPoint(Origin + module.Pose.position);
            if (point.z < Camera.nearClipPlane || point.z > Camera.farClipPlane ||
                !box.Contains(WorkspaceViewportInput.ToGui(point))) continue;
            if (selectedModules.Add(module.Id)) selectedModule = module.Id;
        }
        if (selectedModule is { } primary) hierarchy.Reveal(primary);
        inspectRoom = false;
        status = "";
    }

    private void DuplicateSelection()
    {
        CancelGesture();
        Guid? primary = selectedModule;
        StationModule[] originals = Selection().ToArray();
        if (originals.Length == 0) return;
        StationModule[] copies = Draft.DuplicateModules(originals);
        int primaryIndex = Array.FindIndex(originals, module => module.Id == primary);
        SelectModule(copies[Math.Max(0, primaryIndex)].Id);
        foreach (StationModule copy in copies) selectedModules.Add(copy.Id);
        SetTool(WorkspaceTool.Move);
    }

    private Vector3 SelectionPivot(StationModule primary)
    {
        if (!useSelectionCenter || selectedModules.Count == 1) return primary.Pose.position;
        Bounds bounds = ModuleBounds(primary);
        foreach (StationModule module in Selection())
            if (module.Id != primary.Id) bounds.Encapsulate(ModuleBounds(module));
        return bounds.center;
    }

    private Quaternion SelectionAxes(StationModule primary) => localAxes ? primary.Pose.rotation : Quaternion.identity;

    private void RotateSelection(int direction)
    {
        if (Selected() is not { } primary) return;
        Vector3 pivot = SelectionPivot(primary);
        Quaternion rotation = Quaternion.AngleAxis(direction * AngleStep, SelectionAxes(primary) * Vector3.up);
        Draft.SetPoses(Selection().ToDictionary(module => module.Id,
            module => module.TransformedPose(pivot, Vector3.zero, rotation)));
    }

    private void ToggleModuleVisibility(Guid id)
    {
        CancelWiring();
        CancelGesture();
        if (!hiddenModules.Remove(id))
        {
            hiddenModules.Add(id);
            if (selectedModules.Remove(id) && selectedModule == id) selectedModule = FirstSelectedId();
        }
        RefreshObjectVisibility();
    }

    private void ToggleModulePicking(Guid id)
    {
        if (!unpickableModules.Remove(id)) unpickableModules.Add(id);
    }

    private void ResetObjectControls()
    {
        CancelGesture();
        hiddenModules.Clear();
        unpickableModules.Clear();
        RefreshObjectVisibility();
    }

    private void RefreshObjectVisibility()
    {
        RefreshDraftVisibility();
        shading.InvalidateDraft();
        UpdateViewMode();
    }
}
