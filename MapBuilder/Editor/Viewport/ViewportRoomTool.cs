using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MapBuilder;

internal sealed class ViewportRoomTool(ViewportPlacement placement, Camera camera, Action finish, Action<Bounds> addRoom)
{
    private Vector3? roomStart;

    internal bool Active => roomStart.HasValue;
    internal Bounds? Preview { get; private set; }

    internal void Cancel()
    {
        roomStart = null;
        Preview = null;
    }

    internal void Update(StationDraft draft, float elevation, Mouse mouse, Ray ray, bool inViewport)
    {
        if (roomStart == null && inViewport && mouse.leftButton.wasPressedThisFrame)
        {
            float floor = placement.TryWalkableFloor(draft, ray, camera.farClipPlane, out Vector3 contact) ? contact.y : elevation;
            if (ViewportPlacement.PointOnPlane(ray, floor, camera.farClipPlane, out Vector3 first)) roomStart = Placement.OnGrid(first);
        }
        if (roomStart is not { } start) return;
        if (inViewport && ViewportPlacement.PointOnPlane(ray, start.y, camera.farClipPlane, out Vector3 end))
        {
            const float margin = StockCatalog.HorizontalStep * 0.5f;
            end = Placement.OnGrid(end);
            Bounds bounds = new();
            bounds.SetMinMax(Vector3.Min(start, end) - new Vector3(margin, 0f, margin),
                Vector3.Max(start, end) + new Vector3(margin, StockCatalog.WallHeight, margin));
            Preview = bounds;
        }
        if (mouse.leftButton.isPressed) return;
        Bounds? final = inViewport ? Preview : null;
        finish();
        if (final is { } room) addRoom(room);
    }
}
