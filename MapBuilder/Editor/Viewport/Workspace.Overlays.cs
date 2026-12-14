using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private bool showGuides;

    private void DrawOverlays()
    {
        if (Event.current.type != EventType.Repaint) return;
        bool placing = tool == WorkspaceTool.Place;
        GameObject? preview = Preview;
        PlacementPose? visiblePlacement = placing && preview != null && preview.activeSelf ? placementPreview.Candidate : null;
        (StationDraft Layout, Vector3 Offset)? reference = comparison.IsVisible && comparison.Layout is { } layout
            ? (layout, comparison.Offset) : null;
        Vector3? pivot = null;
        Quaternion axes = Quaternion.identity;
        if (transformGesture.Active)
        {
            pivot = transformGesture.Pivot;
            axes = transformGesture.Axes;
        }
        else if (tool is WorkspaceTool.Move or WorkspaceTool.Rotate && Selected() is { } primary &&
            projection.TryGetInstance(primary.Id, out Instance? instance) && instance.Object.activeSelf)
        {
            pivot = SelectionPivot(primary);
            axes = SelectionAxes(primary);
        }
        Rect view = panelLayout.Viewport;
        bool meshShading = ViewMode != ViewportViewMode.Wireframe;
        var (outlined, previewOutlined) = selectionOutline.Draw(Camera, projection, view,
            meshShading && !placing ? selectedModules : null,
            meshShading && preview != null && visiblePlacement is { } candidate
                ? (preview, ViewportGuides.PlacementColor(candidate)) : null);
        guides.Draw(Draft, new(selectedModules, activeRoom, isolatedRoom, showGuides, showWiring, roomTool.Preview, entryTool.Preview, placing,
            visiblePlacement, visiblePlacement.HasValue ? projection.KnownGeometry(catalog[assetIndex].Id) : null,
            previewOutlined, Mode == PlacementMode.Connector, pivot, axes,
            tool == WorkspaceTool.Move, SpawnModelPose()), view, styles.WorldLabelStyle, reference, outlined);
        if (wiringPick is { } pick) guides.DrawWiringTargets(pick.Action, unpickableModules);
        if (viewportInput.SelectionBox is { } box)
        {
            FillRect(box, new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.15f));
            FillRect(new Rect(box.xMin, box.yMin, box.width, 1f), AccentColor);
            FillRect(new Rect(box.xMin, box.yMax - 1f, box.width, 1f), AccentColor);
            FillRect(new Rect(box.xMin, box.yMin, 1f, box.height), AccentColor);
            FillRect(new Rect(box.xMax - 1f, box.yMin, 1f, box.height), AccentColor);
        }
    }

    /// <summary>
    /// Show the player model at the hovered spawn, or at the saved spawn while guides are shown or the Entry tool
    /// is active. Returns the model pose, or null when the arrow fallback applies.
    /// </summary>
    private Pose? SpawnModelPose()
    {
        bool saved = (showGuides || tool == WorkspaceTool.Entry) &&
            Draft.UniqueRoomAt(Draft.EntryPoint.position) is { } entryRoom &&
            (!isolatedRoom.HasValue || entryRoom.Id == isolatedRoom);
        Pose? shown = entryTool.Preview ?? (saved ? Draft.EntryPoint : null);
        return spawnMarker.Show(shown) ? shown : null;
    }
}
