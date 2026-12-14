using System;
using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal sealed class ViewportTransformGesture(DraftSceneProjection projection)
{
    private sealed record Gesture(StationModule[] Selection, Vector3 Pivot, Quaternion Axes, int AxisIndex,
        Vector3 Axis, bool Local, bool Move, float Offset, Vector3 Direction);

    private Gesture? gesture;
    private readonly Dictionary<Guid, Pose> preview = [];
    internal bool Active => gesture != null;
    internal int? AxisIndex => gesture?.AxisIndex;
    internal Vector3 Pivot { get; private set; }
    internal Quaternion Axes => gesture?.Axes ?? Quaternion.identity;

    internal Pose DisplayPose(StationModule module) => preview.TryGetValue(module.Id, out Pose pose) ? pose : module.Pose;

    internal bool Begin(StationModule[] selection, Vector3 pivot, Quaternion axes, int axisIndex, bool local, bool move, Ray ray)
    {
        Vector3 axis = axes * ViewportGuides.AxisDirection(axisIndex);
        float offset = 0f;
        Vector3 direction = Vector3.zero;
        if (move ? !AxisPoint(ray, pivot, axis, out offset) : !RadialPoint(ray, pivot, axis, out direction))
            return false;
        gesture = new Gesture(selection, pivot, axes, axisIndex, axis, local, move, offset, direction);
        Pivot = pivot;
        return true;
    }

    // Preview in the scene and leave the draft poses in place until release.
    internal void Update(Ray ray, StationGrid grid)
    {
        if (gesture is not { } drag) return;
        Vector3 translation = Vector3.zero;
        Quaternion rotation = Quaternion.identity;
        if (drag.Move)
        {
            if (!AxisPoint(ray, drag.Pivot, drag.Axis, out float point)) return;
            float delta = point - drag.Offset;
            if (delta != 0f && grid.Mode is (PlacementMode.Grid or PlacementMode.Connector))
            {
                float step = drag.AxisIndex == 1 ? StockCatalog.SlabHeight : StockCatalog.HorizontalStep;
                float coordinate = drag.Local ? 0f : Vector3.Dot(drag.Pivot, drag.Axis);
                delta = Placement.Snap(coordinate + delta, step) - coordinate;
            }
            translation = drag.Axis * delta;
        }
        else
        {
            if (!RadialPoint(ray, drag.Pivot, drag.Axis, out Vector3 direction)) return;
            float angle = Placement.Snap(Vector3.SignedAngle(drag.Direction, direction, drag.Axis), grid.AngleStep);
            if (angle != 0f) rotation = Quaternion.AngleAxis(angle, drag.Axis);
        }
        Pivot = drag.Pivot + translation;
        foreach (StationModule module in drag.Selection)
        {
            Pose pose = module.TransformedPose(drag.Pivot, translation, rotation);
            preview[module.Id] = pose;
            if (projection.TryGetInstance(module.Id, out Instance? instance) && instance.Object != null)
                Workspace.ApplyPose(instance.Object.transform, pose);
        }
        projection.InvalidatePhysics();
    }

    internal void Commit(StationDraft draft)
    {
        if (gesture == null) return;
        draft.SetPoses(preview);
        preview.Clear();
        gesture = null;
    }

    internal void Cancel()
    {
        if (gesture is not { } drag) return;
        gesture = null;
        preview.Clear();
        foreach (StationModule module in drag.Selection)
        {
            if (projection.TryGetInstance(module.Id, out Instance? instance) && instance.Object != null)
                Workspace.ApplyPose(instance.Object.transform, module.Pose);
        }
        projection.InvalidatePhysics();
    }

    private static bool AxisPoint(Ray ray, Vector3 pivot, Vector3 axis, out float offset)
    {
        float alignment = Vector3.Dot(ray.direction, axis);
        float denominator = 1f - alignment * alignment;
        offset = 0f;
        if (denominator < 0.0001f) return false;
        Vector3 separation = ray.origin - pivot;
        offset = (Vector3.Dot(separation, axis) - alignment * Vector3.Dot(separation, ray.direction)) / denominator;
        return true;
    }

    private static bool RadialPoint(Ray ray, Vector3 pivot, Vector3 axis, out Vector3 direction)
    {
        Plane plane = new(axis, pivot);
        direction = Vector3.zero;
        if (!plane.Raycast(ray, out float distance)) return false;
        direction = (ray.GetPoint(distance) - pivot).normalized;
        return direction != Vector3.zero;
    }
}
