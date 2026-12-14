using System;
using UnityEngine;
using UnityEngine.InputSystem;
using InputKeyboard = UnityEngine.InputSystem.Keyboard;

namespace MapBuilder;

internal enum WorkspaceTool { Select, Move, Rotate, Place, Room, Entry }

internal sealed class WorkspaceViewportInput(Camera camera, WorkspaceLayout layout, ViewportNavigation navigation,
    ViewportTransformGesture transformGesture, PrefabLibraryPanel prefabPanel, WorkspaceGui gui,
    WorkspaceViewportInput.Actions actions)
{
    private Vector2? selectionStart;
    private bool additiveSelection;
    internal bool Selecting => selectionStart.HasValue;
    internal Rect? SelectionBox { get; private set; }

    internal readonly record struct Actions(
        Func<WorkspaceTool> CurrentTool, Action<WorkspaceTool> SelectTool,
        Func<bool> HasActiveGesture, Action CancelGesture, Action<InputKeyboard> HandleShortcuts,
        Func<Vector2, Ray> StationRay, Func<Ray, Vector2, bool> BeginTransform, Action FinishTransform,
        Action<Mouse, Vector2, Ray, bool> Place, Action<Mouse, Ray, bool> DrawRoom,
        Action<Mouse, Ray, bool> SetEntry, Action<Ray, bool> PickModule, Action<Rect, bool> SelectBox,
        Func<Vector3> BeginOrbit, Func<bool> CancelWiring, Func<Ray, bool> PickWiringTarget);

    internal void CancelSelection()
    {
        selectionStart = null;
        SelectionBox = null;
    }

    internal void Update(StationDraft draft)
    {
        if (Mouse.current is not { } mouse || InputKeyboard.current is not { } keys) return;
        if (prefabPanel.Current != PrefabLibraryPanel.Dialog.None)
        {
            if (keys.escapeKey.wasPressedThisFrame) prefabPanel.Close();
            return;
        }

        Vector2 pixel = mouse.position.ReadValue();
        Vector2 pointer = ToGui(pixel);
        if (keys.escapeKey.wasPressedThisFrame)
        {
            if (layout.IsResizing) layout.CancelResize();
            else if (navigation.IsOrbiting) navigation.Reset();
            else if (actions.CancelWiring()) return;
            else if (actions.HasActiveGesture()) actions.CancelGesture();
            else if (actions.CurrentTool() is WorkspaceTool.Place or WorkspaceTool.Entry or WorkspaceTool.Room)
                actions.SelectTool(WorkspaceTool.Select);
            return;
        }

        if (layout.IsResizing) return;
        navigation.Update(camera, mouse, keys, layout.IsViewportInput(pointer),
            actions.HasActiveGesture(), actions.BeginOrbit);

        if (navigation.IsNavigating || ((mouse.rightButton.isPressed || mouse.middleButton.isPressed) &&
            !actions.HasActiveGesture())) return;
        if (!gui.EditingText && !actions.HasActiveGesture()) actions.HandleShortcuts(keys);

        Ray ray = actions.StationRay(pixel);
        if (transformGesture.Active)
        {
            if (mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame) transformGesture.Update(ray, draft.Grid);
            if (!mouse.leftButton.isPressed) actions.FinishTransform();
            return;
        }

        if (selectionStart is { } start)
        {
            Rect view = layout.Viewport;
            Vector2 end = new(Mathf.Clamp(pointer.x, view.xMin, view.xMax), Mathf.Clamp(pointer.y, view.yMin, view.yMax));
            if (SelectionBox.HasValue || (end - start).sqrMagnitude >= 36f)
                SelectionBox = Rect.MinMaxRect(Mathf.Min(start.x, end.x), Mathf.Min(start.y, end.y),
                    Mathf.Max(start.x, end.x), Mathf.Max(start.y, end.y));
            if (!mouse.leftButton.isPressed)
            {
                if (SelectionBox is { } box) actions.SelectBox(box, additiveSelection);
                else if (layout.IsViewportInput(pointer)) actions.PickModule(ray, additiveSelection);
                CancelSelection();
            }
            return;
        }

        DispatchPointer(mouse, pixel, pointer, ray, keys.ctrlKey.isPressed);
    }

    private void DispatchPointer(Mouse mouse, Vector2 pixel, Vector2 pointer, Ray ray, bool control)
    {
        bool inViewport = layout.IsViewportInput(pointer);
        if (inViewport && mouse.leftButton.wasPressedThisFrame && actions.PickWiringTarget(ray)) return;
        switch (actions.CurrentTool())
        {
            case WorkspaceTool.Place:
                actions.Place(mouse, pixel, ray, inViewport);
                break;
            case WorkspaceTool.Room:
                actions.DrawRoom(mouse, ray, inViewport);
                break;
            case WorkspaceTool.Entry:
                actions.SetEntry(mouse, ray, inViewport);
                break;
            default:
                if (inViewport && mouse.leftButton.wasPressedThisFrame &&
                    (control || !actions.BeginTransform(ray, pointer)))
                {
                    selectionStart = pointer;
                    additiveSelection = control;
                }
                break;
        }
    }

    internal static Vector2 ToGui(Vector2 pixel) => new(pixel.x, Screen.height - pixel.y);
}
