using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MapBuilder;

internal sealed class ViewportEntryTool(ViewportPlacement placement, Camera camera, Action finish, Action<string> setStatus)
{
    internal Pose? Preview { get; private set; }

    internal void Cancel() => Preview = null;

    internal void Update(StationDraft draft, Mouse mouse, Ray ray, bool inViewport)
    {
        Preview = null;
        if (!inViewport) return;
        // The marker records a point near foot height, just inside the room's bottom boundary.
        if (placement.TryWalkableFloor(draft, ray, camera.farClipPlane, out Vector3 point))
        {
            point.y += 0.05f;
            if (draft.UniqueRoomAt(point) != null)
                Preview = new Pose(point, Quaternion.Euler(0f, camera.transform.eulerAngles.y, 0f));
        }
        if (!mouse.leftButton.wasPressedThisFrame) return;
        if (Preview is not { } entry)
        {
            setStatus(draft.Rooms.Count == 0 ? "Draw a room before placing the entry." :
                "Click a visible floor tile inside exactly one room.");
            return;
        }
        draft.SetEntryPoint(entry);
        finish();
        setStatus("Entry placed. Select Playtest to walk the station.");
    }
}
