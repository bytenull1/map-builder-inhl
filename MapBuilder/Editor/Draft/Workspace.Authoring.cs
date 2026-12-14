using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using InputKeyboard = UnityEngine.InputSystem.Keyboard;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private int assetIndex;
    private WorkspaceTool tool = WorkspaceTool.Place;
    private Guid? activeRoom;
    private readonly PlacementStroke stroke;
    private readonly PlacementPreview placementPreview;
    private string status = "";

    internal PlacementMode Mode
    {
        get => Draft.Grid.Mode;
        set => Draft.Grid = Draft.Grid with { Mode = value };
    }

    internal float AngleStep
    {
        get => Draft.Grid.AngleStep;
        set => Draft.Grid = Draft.Grid with { AngleStep = value };
    }

    internal float Elevation
    {
        get => Draft.Grid.Elevation;
        set
        {
            Draft.Grid = Draft.Grid with { Elevation = value };
            if (tool == WorkspaceTool.Place) UpdatePreview(null);
            ApplyGridElevation();
        }
    }

    private void ChangeElevation(float amount) => Elevation += amount;

    private void ApplyGridElevation()
    {
        float height = tool == WorkspaceTool.Place && catalog[assetIndex].Category == StockCategory.Ceiling
            ? placementPreview.Candidate?.Pose.position.y ?? Elevation + ViewportPlacement.RoomHeightAtElevation(Draft, activeRoom)
            : Elevation;
        workspaceGrid.SetElevation(height);
    }

    internal void ShowAsset(int index, bool recordRecent = false)
    {
        assetIndex = index;
        SetTool(WorkspaceTool.Place);
        StockAsset asset = catalog[assetIndex];
        if (!placementPreview.Rebuild(asset, Elevation, showCeilings,
            ViewMode == ViewportViewMode.Wireframe ? shading.Wireframe : null,
            ViewMode == ViewportViewMode.Clay ? shading.Clay : null))
        {
            status = $"Stock source unavailable for {asset.Name}.";
            return;
        }
        if (recordRecent) assetBrowser.RecordRecent(asset.Id);
        ApplyGridElevation();
    }

    private void SetTool(WorkspaceTool next)
    {
        CancelWiring();
        CancelGesture();
        tool = next;
        placementPreview.Candidate = null;
        status = "";
        if (tool == WorkspaceTool.Place && !showCeilings && catalog[assetIndex].Category == StockCategory.Ceiling)
            ToggleCeilings();
        placementPreview.SetToolActive(next == WorkspaceTool.Place);
        ApplyGridElevation();
    }

    internal static void ApplyPose(Transform transform, Pose pose) =>
        transform.SetLocalPositionAndRotation(pose.position, pose.rotation);

    private void SynchronizeProjection()
    {
        if (!projection.Synchronize(Draft)) return;
        selectedModules.RemoveWhere(id => !Draft.Modules.ContainsKey(id));
        if (selectedModule is { } selected && !selectedModules.Contains(selected)) selectedModule = FirstSelectedId();
        if (wiringPick is { } pick && selectedModule != pick.Source) CancelWiring();
        if (activeRoom is { } room && !Draft.Rooms.ContainsKey(room)) activeRoom = null;
        if (isolatedRoom is { } isolated && !Draft.Rooms.ContainsKey(isolated)) SetIsolatedRoom(null);
        else if (isolatedRoom.HasValue && isolatedVisibilityVersion != Draft.Version) RefreshDraftVisibility();
    }

    private void StyleInstance(GameObject visual, StockAsset? asset, StationModule module, StationDraft draft)
    {
        visual.SetActive(IsModuleVisible(draft, module, asset));
        if (asset == null) return;
        if (asset.Category == StockCategory.Room) StockGeometry.SetShellRoof(visual, showCeilings);
        if (ViewMode == ViewportViewMode.Lod) shading.ApplyModuleLod(visual, module.AssetId, showCeilings);
        else if (ViewMode == ViewportViewMode.Wireframe) shading.ApplyModuleWireframe(visual, asset);
        else if (ViewMode == ViewportViewMode.Clay) shading.ApplyModuleClay(visual, asset);
    }

    internal Ray StationRay(Vector2 pixel)
    {
        Vector2 offset = (pixel - Camera.pixelRect.center) * (2f / Mathf.Max(1, Camera.pixelHeight));
        // Form the ray in workspace coordinates so the campaign offset does not affect picking.
        Transform view = Camera.transform;
        if (Camera.orthographic)
        {
            Vector3 start = new(offset.x * Camera.orthographicSize, offset.y * Camera.orthographicSize, Camera.nearClipPlane);
            return new Ray(view.localPosition + view.rotation * start, view.forward);
        }
        offset *= Mathf.Tan(Camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
        Vector3 direction = view.rotation * new Vector3(offset.x, offset.y, 1f);
        return new Ray(view.localPosition + direction * Camera.nearClipPlane, direction);
    }

    internal PlacementPose? GetPlacement(Ray ray) =>
        placement.FindPose(Draft, catalog[assetIndex], placementPreview.Yaw, activeRoom, ray, Camera.farClipPlane);

    private void UpdatePreview(PlacementPose? next)
    {
        placementPreview.Candidate = next;
        if (catalog[assetIndex].Category == StockCategory.Ceiling) ApplyGridElevation();
        placementPreview.Refresh(catalog[assetIndex], showCeilings);
    }

    private void RefreshEditor()
    {
        SynchronizeProjection();
        UpdateViewMode();
        UpdateRecovery();
        UpdateViewport();
        workspaceGrid.Update(Draft, Camera);
        if (panelLayout.ShowsCatalog) thumbnails.Update(catalog[assetIndex], assetBrowser.MatchingAssets);
    }

    private bool HasActiveGesture() => transformGesture.Active || stroke.Active || roomTool.Active ||
        viewportInput?.Selecting == true;

    private void UpdateRoomGesture(Mouse mouse, Ray ray, bool inViewport) =>
        roomTool.Update(Draft, Elevation, mouse, ray, inViewport);

    private void UpdateEntryGesture(Mouse mouse, Ray ray, bool inViewport)
    {
        entryTool.Update(Draft, mouse, ray, inViewport);
        SpawnModelPose();
    }

    private void HandleShortcuts(InputKeyboard keys)
    {
        bool control = keys.leftCtrlKey.isPressed || keys.rightCtrlKey.isPressed;
        if (!control && keys.shiftKey.isPressed && keys.spaceKey.wasPressedThisFrame)
        {
            ToggleMaximized();
            return;
        }
        if (control && keys.zKey.wasPressedThisFrame)
        {
            if (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed) Draft.Redo();
            else Draft.Undo();
        }
        else if (control && keys.yKey.wasPressedThisFrame) Draft.Redo();
        else if (control && keys.dKey.wasPressedThisFrame) DuplicateSelection();
        else if (keys.deleteKey.wasPressedThisFrame) DeleteSelection();
        else if (keys.fKey.wasPressedThisFrame) FrameSelection();
        else if (!control)
        {
            if (keys.digit1Key.wasPressedThisFrame) SetTool(WorkspaceTool.Select);
            else if (keys.digit2Key.wasPressedThisFrame) SetTool(WorkspaceTool.Move);
            else if (keys.digit3Key.wasPressedThisFrame) SetTool(WorkspaceTool.Rotate);
            else if (keys.digit4Key.wasPressedThisFrame) SetTool(WorkspaceTool.Place);
            else if (keys.bKey.wasPressedThisFrame) SetTool(WorkspaceTool.Room);
            else if (keys.pKey.wasPressedThisFrame) SetTool(WorkspaceTool.Entry);
            else if (keys.numpadPlusKey.wasPressedThisFrame)
                ChangeElevation(StockCatalog.SlabHeight);
            else if (keys.numpadMinusKey.wasPressedThisFrame)
                ChangeElevation(-StockCatalog.SlabHeight);
            else if (keys.gKey.wasPressedThisFrame) AngleStep = AngleStep == 15f ? 90f : 15f;
            else if (keys.mKey.wasPressedThisFrame) Mode = (PlacementMode)(((int)Mode + 1) % WorkspaceToolbar.PlacementModeCount);
            else if (keys.rKey.wasPressedThisFrame)
            {
                if (tool == WorkspaceTool.Place) RotatePlacement(keys.shiftKey.isPressed ? -1 : 1);
                else RotateSelection(keys.shiftKey.isPressed ? -1 : 1);
            }
        }
        SynchronizeProjection();
    }

    private void RotatePlacement(int direction) => placementPreview.Rotate(direction * AngleStep);

    private void DeleteSelection()
    {
        if (inspectRoom && activeRoom is { } room)
        {
            Draft.DeleteRoom(room);
            inspectRoom = false;
            return;
        }
        if (selectedModules.Count == 0) return;
        CancelGesture();
        Draft.DeleteModules(selectedModules);
        SelectModule(null);
    }

    private bool BeginGesture(Ray ray, Vector2 pointer)
    {
        if (tool is not (WorkspaceTool.Move or WorkspaceTool.Rotate) || Selected() is not { } primary ||
            !projection.TryGetInstance(primary.Id, out Instance? instance) || !instance.Object.activeSelf) return false;
        Vector3 pivot = SelectionPivot(primary);
        Quaternion axes = SelectionAxes(primary);
        bool move = tool == WorkspaceTool.Move;
        return guides.TryHandle(pivot, axes, pointer, move, out int axis) &&
            transformGesture.Begin(Selection().ToArray(), pivot, axes, axis, localAxes, move, ray);
    }

    private void FinishGesture()
    {
        transformGesture.Commit(Draft);
        SynchronizeProjection();
    }

    private void CancelGesture()
    {
        inspector.CancelScale();
        EndStroke(commit: false);
        roomTool?.Cancel();
        entryTool?.Cancel();
        transformGesture.Cancel();
        viewportInput?.CancelSelection();
    }
}
