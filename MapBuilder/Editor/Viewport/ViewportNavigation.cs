using System;
using UnityEngine;
using UnityEngine.InputSystem;
using InputKeyboard = UnityEngine.InputSystem.Keyboard;

namespace MapBuilder;

internal sealed class ViewportNavigation
{
    private bool flying;
    private bool panning;
    private bool orbiting;
    private Vector3 orbitPivot;
    private bool needsRelease;
    internal const float BaseFlySpeed = 8f;
    internal const float FastFlySpeed = 24f;
    internal const float SlowFlySpeed = 2f;
    internal const float BasePanSpeed = 0.015f;
    internal const float BaseDollyStep = 1.5f;

    internal bool IsNavigating => flying || panning || orbiting;
    internal bool IsOrbiting => orbiting;

    internal void Reset()
    {
        flying = false;
        panning = false;
        orbiting = false;
        needsRelease = true;
        SetCursor(false);
    }

    private static void SetCursor(bool captured)
    {
        InputHandler.CursorVisible = !captured;
        Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !captured;
    }

    internal static float CameraSpeedScale(bool shift, bool ctrl) => shift ? 3f : ctrl ? 0.25f : 1f;

    internal void Update(Camera camera, Mouse mouse, InputKeyboard keys, bool inViewport, bool busy, Func<Vector3> beginOrbit)
    {
        bool shift = keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed;
        bool ctrl = keys.leftCtrlKey.isPressed || keys.rightCtrlKey.isPressed;
        float speedScale = CameraSpeedScale(shift, ctrl);
        Transform view = camera.transform;

        if (orbiting)
        {
            if (mouse.leftButton.isPressed) UpdateOrbit(view, mouse.delta.ReadValue());
            else
            {
                orbiting = false;
                SetCursor(false);
            }
            return;
        }
        if (!flying && !panning && !busy && inViewport && keys.altKey.isPressed && mouse.leftButton.wasPressedThisFrame &&
            !mouse.rightButton.isPressed && !mouse.middleButton.isPressed)
        {
            orbitPivot = beginOrbit();
            orbiting = true;
            SetCursor(true);
            return;
        }

        if (camera.orthographic || !mouse.rightButton.isPressed)
        {
            needsRelease = false;
            if (flying)
            {
                flying = false;
                SetCursor(false);
            }
        }
        else if (!flying)
        {
            if (!needsRelease && mouse.rightButton.wasPressedThisFrame && inViewport && !busy && !panning)
            {
                flying = true;
                SetCursor(true);
            }
        }
        else
        {
            Vector2 delta = mouse.delta.ReadValue() * 0.16f;
            Vector3 angles = view.eulerAngles;
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, angles.x) - delta.y, -89f, 89f);
            view.rotation = Quaternion.Euler(pitch, angles.y + delta.x, 0);

            Vector3 direction = view.forward * Axis(keys.wKey.isPressed, keys.sKey.isPressed)
                + view.right * Axis(keys.dKey.isPressed, keys.aKey.isPressed)
                + Vector3.up * Axis(keys.eKey.isPressed, keys.qKey.isPressed);
            float speed = BaseFlySpeed * speedScale;
            view.position += Vector3.ClampMagnitude(direction, 1f) * (speed * Time.unscaledDeltaTime);
            return;
        }

        if (!mouse.middleButton.isPressed) panning = false;
        else if (!panning)
        {
            if (mouse.middleButton.wasPressedThisFrame && inViewport && !busy) panning = true;
        }
        else
        {
            Vector2 panDelta = mouse.delta.ReadValue();
            if (panDelta.sqrMagnitude > 0f)
            {
                float unitsPerPixel = camera.orthographic
                    ? 2f * camera.orthographicSize / Mathf.Max(1, camera.pixelHeight) : BasePanSpeed * speedScale;
                view.localPosition += (-view.right * panDelta.x - view.up * panDelta.y) * unitsPerPixel;
            }
            return;
        }

        if (inViewport && !busy)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) <= 0.01f) return;
            if (camera.orthographic)
            {
                float previous = camera.orthographicSize;
                camera.orthographicSize = Mathf.Clamp(previous * Mathf.Pow(0.85f, Mathf.Sign(scroll) * speedScale), 0.25f, 400f);
                Vector2 offset = (mouse.position.ReadValue() - camera.pixelRect.center) *
                    (2f * (previous - camera.orthographicSize) / Mathf.Max(1, camera.pixelHeight));
                view.localPosition += view.right * offset.x + view.up * offset.y;
            }
            else view.position += view.forward * (Mathf.Sign(scroll) * BaseDollyStep * speedScale);
        }
    }

    private void UpdateOrbit(Transform view, Vector2 delta)
    {
        if (delta.sqrMagnitude == 0f) return;
        const float sensitivity = 0.2f;
        Quaternion current = view.localRotation;
        Vector3 forward = current * Vector3.forward;
        float pitch = -Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        float pitchDelta = Mathf.Clamp(pitch - delta.y * sensitivity, -89.9f, 89.9f) - pitch;
        Quaternion turn = Quaternion.AngleAxis(delta.x * sensitivity, Vector3.up) *
            Quaternion.AngleAxis(pitchDelta, current * Vector3.right);
        view.SetLocalPositionAndRotation(orbitPivot + turn * (view.localPosition - orbitPivot), turn * current);
    }

    private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);
}
