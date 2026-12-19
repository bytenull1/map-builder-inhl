using System;
using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private enum CameraView { Perspective, Top, Bottom, Front, Back, Right, Left }

    private readonly record struct CameraAxis(Vector3 Direction, CameraView View, CameraView Opposite, string Label, Color Color);
    private readonly record struct AxisTip(CameraAxis Axis, Vector2 Point, float Depth);

    private static readonly Color XAxisColor = new(0.94f, 0.42f, 0.39f);
    private static readonly Color YAxisColor = new(0.59f, 0.81f, 0.40f);
    private static readonly Color ZAxisColor = new(0.41f, 0.65f, 0.97f);
    private static readonly CameraAxis[] CameraAxes =
    [
        new(Vector3.right, CameraView.Right, CameraView.Left, "X", XAxisColor),
        new(Vector3.left, CameraView.Left, CameraView.Right, "", XAxisColor),
        new(Vector3.up, CameraView.Top, CameraView.Bottom, "Y", YAxisColor),
        new(Vector3.down, CameraView.Bottom, CameraView.Top, "", YAxisColor),
        new(Vector3.forward, CameraView.Back, CameraView.Front, "Z", ZAxisColor),
        new(Vector3.back, CameraView.Front, CameraView.Back, "", ZAxisColor)
    ];
    private readonly AxisTip[] cameraTips = new AxisTip[CameraAxes.Length];
    private CameraView? pressedAxis;

    private CameraView cameraView;
    private Pose perspectivePose;

    private void SetCameraView(CameraView next)
    {
        if (cameraView == next) return;
        ResetFlight();
        placementPreview.Candidate = null;
        Transform view = Camera.transform;
        if (next == CameraView.Perspective)
        {
            Camera.orthographic = false;
            view.SetLocalPositionAndRotation(perspectivePose.position, perspectivePose.rotation);
        }
        else
        {
            if (cameraView == CameraView.Perspective) perspectivePose = new Pose(view.localPosition, view.localRotation);
            Camera.orthographic = true;
            view.localRotation = next switch
            {
                CameraView.Top => Quaternion.LookRotation(Vector3.down, Vector3.forward),
                CameraView.Bottom => Quaternion.LookRotation(Vector3.up, Vector3.forward),
                CameraView.Right => Quaternion.LookRotation(Vector3.left),
                CameraView.Left => Quaternion.LookRotation(Vector3.right),
                CameraView.Back => Quaternion.LookRotation(Vector3.back),
                _ => Quaternion.identity
            };
        }
        cameraView = next;
        if (next != CameraView.Perspective) FrameSelection();
        UpdateViewport();
    }

    private void DrawCameraViews()
    {
        Rect area = panelLayout.CameraControls;
        Vector2 center = new(area.center.x, area.y + 33f);
        Quaternion inverse = Quaternion.Inverse(Camera.transform.rotation);
        for (int index = 0; index < CameraAxes.Length; index++)
        {
            CameraAxis axis = CameraAxes[index];
            Vector3 direction = inverse * axis.Direction;
            cameraTips[index] = new AxisTip(axis, center + new Vector2(direction.x, -direction.y) * 23f, direction.z);
        }
        Array.Sort(cameraTips, static (first, second) => second.Depth.CompareTo(first.Depth));

        Event input = Event.current;
        int hovered = -1;
        for (int index = cameraTips.Length - 1; index >= 0; index--)
        {
            if (!TipRect(cameraTips[index]).Contains(input.mousePosition)) continue;
            hovered = index;
            break;
        }

        int control = GUIUtility.GetControlID(FocusType.Passive);
        if (input.type == EventType.MouseDown && input.button == 1 && area.Contains(input.mousePosition) &&
            cameraView != CameraView.Perspective)
        {
            gui.QueueButton(() => SetCameraView(CameraView.Perspective));
            input.Use();
        }
        else if (input.type == EventType.MouseDown && input.button == 0 && hovered >= 0)
        {
            GUIUtility.hotControl = control;
            pressedAxis = cameraTips[hovered].Axis.View;
            input.Use();
        }
        else if (input.type == EventType.MouseUp && input.button == 0 && GUIUtility.hotControl == control)
        {
            GUIUtility.hotControl = 0;
            if (hovered >= 0 && pressedAxis == cameraTips[hovered].Axis.View)
            {
                CameraView target = TargetView(cameraTips[hovered].Axis);
                gui.QueueButton(() => SetCameraView(target));
            }
            pressedAxis = null;
            input.Use();
        }

        if (input.type == EventType.Repaint)
        {
            foreach (AxisTip tip in cameraTips)
                ViewportGuides.Line(center, tip.Point, AxisColor(tip), 2f);
            for (int index = 0; index < cameraTips.Length; index++)
            {
                AxisTip tip = cameraTips[index];
                Rect rect = TipRect(tip);
                Color color = index == hovered ? Color.Lerp(AxisColor(tip), Color.white, 0.45f) : AxisColor(tip);
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, rect.width * 0.5f);
                if (tip.Axis.Label.Length > 0)
                    GUI.Label(rect, tip.Axis.Label, styles.CameraAxisStyle);
            }
            if (hovered >= 0)
                GUI.Label(TipRect(cameraTips[hovered]),
                    new GUIContent("", $"{TargetView(cameraTips[hovered].Axis)} · Right-click for Perspective"));
        }

        CameraView TargetView(CameraAxis axis) => cameraView == axis.View ? axis.Opposite : axis.View;

        static Rect TipRect(AxisTip tip)
        {
            float size = tip.Axis.Label.Length > 0 ? 17f : 11f;
            return new Rect(tip.Point - Vector2.one * (size * 0.5f), Vector2.one * size);
        }

        static Color AxisColor(AxisTip tip) => tip.Depth > 0.05f
            ? Color.Lerp(tip.Axis.Color, BarColor, 0.4f) : tip.Axis.Color;
    }

    private Vector3 BeginOrbit()
    {
        Vector3 pivot = FocusBounds().center;
        Transform view = Camera.transform;
        Quaternion rotation = view.localRotation;
        Vector3 forward = rotation * Vector3.forward;
        if (Camera.orthographic)
        {
            float depth = Vector3.Dot(pivot - view.localPosition, forward);
            float distance = Camera.orthographicSize / Mathf.Tan(Camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
            view.localPosition += forward * (depth - distance);
            Camera.orthographic = false;
            cameraView = CameraView.Perspective;
        }
        else if ((view.localPosition - pivot).sqrMagnitude < 0.01f)
        {
            view.localPosition = pivot - forward;
        }
        UpdatePreview(null);
        UpdateViewport();
        return pivot;
    }

    private Bounds FocusBounds()
    {
        Bounds? bounds = null;
        if (inspectRoom && activeRoom is { } id && Draft.Rooms.TryGetValue(id, out StationRoom? room))
            Include(room.Bounds);
        else if (selectedModules.Count > 0)
        {
            foreach (StationModule module in Selection()) Include(ModuleBounds(module));
        }
        else
        {
            foreach (StationRoom candidate in Draft.Rooms.Values)
                if (!isolatedRoom.HasValue || candidate.Id == isolatedRoom) Include(candidate.Bounds);
            foreach (Instance instance in projection.Instances)
                if (instance.Object.activeSelf) Include(ModuleBounds(instance.Module));
        }

        return bounds ?? new Bounds(Vector3.up * Elevation, Vector3.one * 5f);

        void Include(Bounds next)
        {
            if (bounds is { } combined)
            {
                combined.Encapsulate(next);
                bounds = combined;
            }
            else bounds = next;
        }
    }

    private void FrameSelection()
    {
        Bounds target = FocusBounds();
        Transform view = Camera.transform;
        float aspect = Mathf.Max(1, Camera.pixelWidth) / (float)Mathf.Max(1, Camera.pixelHeight);
        float viewHalfHeight = Mathf.Max(Extent(view.up), Extent(view.right) / aspect);
        float depth = Extent(view.forward);
        float distance;
        if (Camera.orthographic)
        {
            Camera.orthographicSize = Mathf.Max(1f, viewHalfHeight * 1.2f);
            distance = depth + 5f;
        }
        else
        {
            float slope = Mathf.Tan(Camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
            distance = Mathf.Max(2f, depth + viewHalfHeight * 1.2f / slope);
        }
        view.localPosition = target.center - view.forward * distance;

        float Extent(Vector3 axis) =>
            Vector3.Dot(target.extents, new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)));
    }

    private Bounds ModuleBounds(StationModule module)
    {
        if (projection.KnownGeometry(module.AssetId) is not { } geometry)
            return new Bounds(module.Pose.position, Vector3.one);
        Vector3 scale = module.Scale;
        if (projection.TryGetInstance(module.Id, out Instance? instance))
        {
            Vector3 visualScale = instance.Object.transform.localScale;
            // StockGeometry.Bounds already accounts for mirrored assets.
            scale = new Vector3(Mathf.Abs(visualScale.x), Mathf.Abs(visualScale.y), Mathf.Abs(visualScale.z));
        }
        return StationGeometryBounds.TransformBounds(geometry.Bounds, module.Pose, scale);
    }
}
