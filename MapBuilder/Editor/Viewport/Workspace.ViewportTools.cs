using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private readonly ViewportRoomTool roomTool;
    private readonly ViewportEntryTool entryTool;
    private bool showCeilings = true;

    private bool IsHiddenWithRoof(StockAsset asset, StationModule module, StationDraft draft)
    {
        if (OriginalStationVisuals.Category(asset) == StockCategory.Ceiling ||
            OriginalStationVisuals.IsCeilingFixture(asset, module.Pose) ||
            OriginalStationVisuals.IsRoofAttachment(asset, module.Pose)) return true;
        return module.RoomId is { } roomId && draft.Rooms.TryGetValue(roomId, out StationRoom? room) &&
            OriginalStationVisuals.IsWire(asset.Name) && projection.KnownGeometry(asset.Id) is { } geometry &&
            OriginalStationVisuals.IsCeilingWire(asset, module, geometry, room);
    }

    private void ToggleCeilings()
    {
        showCeilings = !showCeilings;
        StockAsset activeAsset = catalog[assetIndex];
        if (!showCeilings && tool == WorkspaceTool.Place && activeAsset.Category == StockCategory.Ceiling)
        {
            SetTool(WorkspaceTool.Select);
        }
        RefreshDraftVisibility();
        if (Preview != null && activeAsset.Category == StockCategory.Room)
            StockGeometry.SetShellRoof(Preview, showCeilings);
        if (ViewMode == ViewportViewMode.Lod)
        {
            shading.RestoreLodRenderers();
            shading.RefreshLodPreview(Draft, showCeilings, refreshComparisonView, force: true);
        }
        RefreshComparisonView();
    }

    private bool CanPaint => (Mode is PlacementMode.Grid or PlacementMode.Connector ||
        (Mode == PlacementMode.Surface && catalog[assetIndex].Category == StockCategory.Ceiling)) &&
        catalog[assetIndex].TileConnectors &&
        catalog[assetIndex].Category is StockCategory.Floor or StockCategory.Wall or StockCategory.Ceiling;

    private void UpdatePlacement(Mouse mouse, Vector2 pixel, Ray ray, bool inViewport)
    {
        UpdatePreview(inViewport ? GetPlacement(ray) : null);
        if (mouse.leftButton.wasPressedThisFrame && inViewport)
        {
            if (placementPreview.Candidate == null)
            {
                string name = catalog[assetIndex].Name;
                status = projection.KnownGeometry(catalog[assetIndex].Id) != null
                    ? $"Cannot place {name} here. Aim at the construction plane or change Floor Y."
                    : $"Cannot place {name}. Its stock source is missing from this installation.";
                return;
            }
            status = "";
            if (!CanPaint)
            {
                if (placementPreview.Candidate is { } single) CommitSinglePlacement(single);
                return;
            }

            stroke.Begin(Draft, catalog[assetIndex].Id);
        }
        if (!stroke.Active) return;

        if (inViewport)
        {
            if (stroke.LastPixel is { } last)
            {
                int samples = Mathf.Min(64, Mathf.CeilToInt(Vector2.Distance(last, pixel) / 6f));
                for (int step = 1; step < samples; step++)
                {
                    Vector2 intermediate = Vector2.Lerp(last, pixel, (float)step / samples);
                    if (panelLayout.IsViewportInput(WorkspaceViewportInput.ToGui(intermediate)) && GetPlacement(StationRay(intermediate)) is { } stamp)
                        stroke.Stamp(stamp, catalog[assetIndex], activeRoom);
                }
            }
            if (placementPreview.Candidate is { } placement) stroke.Stamp(placement, catalog[assetIndex], activeRoom);
        }
        stroke.LastPixel = inViewport ? (Vector2?)pixel : null;
        if (!mouse.leftButton.isPressed) EndStroke(commit: true);
    }

    private void EndStroke(bool commit)
    {
        if (stroke.Finish(Draft, commit, id => SelectModule(id))) SynchronizeProjection();
    }

    private void CommitSinglePlacement(PlacementPose placement)
    {
        StockAsset asset = catalog[assetIndex];
        bool dock = asset.Category == StockCategory.Dock;
        var geometry = projection.KnownGeometry(asset.Id)
            ?? throw new InvalidOperationException("Missing placement geometry.");
        StationModule module = Draft.Place(asset.Id, placement.Pose, geometry.Scale, activeRoom, shared: dock);
        SelectModule(module.Id);
        SynchronizeProjection();
        if (asset.Id == StockCatalog.DoorId)
        {
            SetTool(WorkspaceTool.Select);
            status = "Door placed. Use Link nearby rooms in the Inspector to connect it.";
        }
        else if (dock)
        {
            SetTool(WorkspaceTool.Select);
            status = "Airlock placed. Use Test dock approach in the Inspector to walk through the hatch.";
        }
    }

    private bool HasWalkableFloor(Vector3 point)
    {
        Guid? room = isolatedRoom;
        if (!room.HasValue && !HasHiddenModules()) return placement.HasWalkableFloor(Draft, point, Camera.farClipPlane);
        // Playtest and dock validation use the full draft, including editor-hidden pieces.
        validatingLayout = true;
        isolatedRoom = null;
        try
        {
            RefreshDraftVisibility();
            return placement.HasWalkableFloor(Draft, point, Camera.farClipPlane);
        }
        finally
        {
            validatingLayout = false;
            isolatedRoom = room;
            RefreshDraftVisibility();
        }
    }

    private Guid? RoomAt(Vector3 position) => Draft.UniqueRoomAt(position)?.Id;
}
