using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Space;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using InputKeyboard = UnityEngine.InputSystem.Keyboard;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class NativeWorkspace : IDisposable
{
    private const TimeScaleSource TimeSource = (TimeScaleSource)913110;
    private readonly GameObject root = new("Map Builder native workspace");
    private readonly GameManager game;
    private readonly Camera campaignCamera;
    private readonly bool cameraWasEnabled;
    private readonly NativeStationProjection projection;
    private readonly StationDraft draft;
    private readonly IReadOnlyList<StockAsset> catalog;
    private readonly string path;
    private readonly Camera camera;
    private readonly CharacterController walker;
    private readonly TextMeshProUGUI status;
    private readonly Guid[] furniture;
    private readonly RaycastHit[] interactionHits = new RaycastHit[32];
    private readonly HashSet<Guid> walkthroughEdits = [];
    private readonly Stack<FurnitureEdit> undo = new();
    private readonly Stack<FurnitureEdit> redo = new();
    private readonly record struct FurnitureEdit(int Index, Pose Before, Pose After);
    private readonly Pose? approachEntry;
    private readonly GameObject? approachFloor;
    private readonly string? approachUnavailable;
    private Pose walkEntry;
    private bool approaching;
    private int selected;
    private bool suspended;
    private bool paused;
    private bool walking;
    private float yaw;
    private float pitch;
    private float fallSpeed;
    private bool disposed;

    internal NativeWorkspace(GameManager game, StationDraft draft, IReadOnlyList<StockAsset> catalog, string path,
        Guid? airlock, Action<string> log)
    {
        this.game = game;
        this.draft = draft;
        this.catalog = catalog;
        this.path = path;
        try
        {
            campaignCamera = Players.Local.Controller.CameraAnimator.GetComponent<Camera>();
            if (campaignCamera == null) throw new InvalidOperationException("The campaign camera is unavailable.");
            cameraWasEnabled = campaignCamera.enabled;
            root.SetActive(false);
            root.transform.position = game.WorldAnchor.position + new Vector3(0f, 4096f, 0f);
            StationModule? dock = null;
            try
            {
                Guid collar = airlock ?? CampaignDocking.FindAutomaticAirlock(draft);
                (dock, _) = CampaignDocking.FindAirlock(draft, collar);
            }
            catch (InvalidDataException error)
            {
                approachUnavailable = error.Message;
            }

            projection = new NativeStationProjection(game.gameObject.scene, root.transform, draft, catalog, dock?.Id, log);
            if (dock != null && projection.HasCollarGate)
            {
                approachEntry = CampaignDocking.ApproachEntry(dock.Pose);
                approachFloor = CreateApproachFloor(dock.Pose);
            }
            else if (dock != null)
            {
                approachUnavailable = "The selected collar's stock hatch is unavailable.";
            }
            furniture = draft.Modules.Values.Where(module =>
                StockCatalog.Find(catalog, module.AssetId)?.Category is StockCategory.Furniture or StockCategory.Storage)
                .Select(module => module.Id).ToArray();
            camera = Child("Preview Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.07f, 0.10f, 0.13f);
            camera.farClipPlane = 180f;
            camera.gameObject.AddComponent<Light>().intensity = 3f;
            walker = Child("Preview Controller").AddComponent<CharacterController>();
            CharacterController campaignController = Players.Local.GetComponent<CharacterController>();
            walker.gameObject.layer = campaignController.gameObject.layer;
            // Stock exposes a radius getter but no setter. Match the campaign capsule through scale.
            Vector3 playerScale = campaignController.transform.lossyScale;
            float scale = campaignController.radius * Mathf.Max(playerScale.x, playerScale.z) / walker.radius;
            walker.transform.localScale = Vector3.one * scale;
            walker.height = campaignController.height * playerScale.y / scale;
            status = CreateStatus();
            ShowOverview();

            game.InputHandler.Suspend();
            suspended = true;
            GameTime.Set(TimeSource, 0f);
            paused = true;
            campaignCamera.enabled = false;
            root.SetActive(true);
            Physics.SyncTransforms();
            log($"Preview assembled {projection.Renderers} mesh renderers for '{draft.Name}'.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Update(InputKeyboard keys)
    {
        if (keys[Key.F2].wasPressedThisFrame)
        {
            if (walking) ShowOverview();
            else BeginWalk(draft.EntryPoint, latched: false);
        }
        if (!walking && keys[Key.F3].wasPressedThisFrame)
        {
            if (approachEntry is { } entry) BeginWalk(entry, latched: true);
            else UpdateStatus(approachUnavailable ?? "Dock approach unavailable");
        }
        if (walking)
        {
            Walk(keys);
            return;
        }
        if (keys[Key.Tab].wasPressedThisFrame && furniture.Length > 0)
        {
            selected = (selected + 1) % furniture.Length;
            ShowOverview();
        }
        if (keys[Key.S].wasPressedThisFrame && keys[Key.LeftCtrl].isPressed)
        {
            StationFile.Write(path, draft, draft.Name, File.Exists(path), catalog);
            UpdateStatus("Saved prefab");
        }
        if (keys[Key.LeftCtrl].isPressed)
        {
            if (keys[Key.Z].wasPressedThisFrame) Replay(undo, redo, reverse: true);
            if (keys[Key.Y].wasPressedThisFrame) Replay(redo, undo, reverse: false);
            return;
        }
        if (furniture.Length == 0) return;
        Vector3 shift = Vector3.right * (Press(keys, Key.RightArrow) - Press(keys, Key.LeftArrow)) +
            Vector3.forward * (Press(keys, Key.UpArrow) - Press(keys, Key.DownArrow));
        bool turn = keys[Key.R].wasPressedThisFrame;
        if (shift.Equals(Vector3.zero) && !turn) return;
        Pose pose = draft.Modules[furniture[selected]].Pose;
        Pose updated = new(pose.position + shift * 0.25f,
            turn ? Quaternion.Euler(0f, 15f, 0f) * pose.rotation : pose.rotation);
        ApplyFurniturePose(selected, updated);
        undo.Push(new FurnitureEdit(selected, pose, updated));
        redo.Clear();
    }

    private void Replay(Stack<FurnitureEdit> source, Stack<FurnitureEdit> destination, bool reverse)
    {
        if (source.Count == 0) return;
        FurnitureEdit edit = source.Peek();
        ApplyFurniturePose(edit.Index, reverse ? edit.Before : edit.After);
        destination.Push(source.Pop());
    }

    private void ApplyFurniturePose(int index, Pose pose)
    {
        Guid id = furniture[index];
        draft.SetPose(id, pose);
        projection.Apply(draft.Modules[id]);
        selected = index;
        ShowOverview();
    }

    private static int Press(InputKeyboard keys, Key key) => keys[key].wasPressedThisFrame ? 1 : 0;
    private static int Held(InputKeyboard keys, Key key) => keys[key].isPressed ? 1 : 0;

    private GameObject Child(string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(root.transform, false);
        return child;
    }

    private TextMeshProUGUI CreateStatus()
    {
        var hud = new GameObject("Map Builder Controls", typeof(RectTransform), typeof(Canvas));
        hud.transform.SetParent(root.transform, false);
        Canvas canvas = hud.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        var label = new GameObject("Workspace status", typeof(RectTransform), typeof(TextMeshProUGUI));
        label.transform.SetParent(hud.transform, false);
        RectTransform rect = label.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(-24f, 114f);
        rect.anchoredPosition = new Vector2(18f, -12f);
        var text = label.GetComponent<TextMeshProUGUI>();
        text.fontSize = 24f;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private GameObject CreateApproachFloor(Pose collar)
    {
        GameObject floor = Child("Dock approach floor");
        floor.SetActive(false);
        floor.transform.SetLocalPositionAndRotation(collar.position, collar.rotation);
        var collider = floor.AddComponent<BoxCollider>();
        const float inside = -StockCatalog.DockInsideOffset - 0.1f;
        const float outside = StockCatalog.DockOutsideOffset + StockCatalog.HorizontalStep * 1.5f;
        collider.center = new Vector3(0f, -0.05f, (outside + inside) * 0.5f);
        collider.size = new Vector3(StockCatalog.HorizontalStep, 0.1f, outside - inside);
        return floor;
    }

    private void ShowOverview()
    {
        walking = false;
        walker.enabled = false;
        if (approachFloor != null) approachFloor.SetActive(false);
        ResetWalkthroughEdits();
        projection.OpenGates();
        Vector3 center = furniture.Length == 0 ? draft.EntryPoint.position : draft.Modules[furniture[selected]].Pose.position;
        camera.transform.SetLocalPositionAndRotation(center + new Vector3(2.2f, 1.65f, -2.5f),
            Quaternion.LookRotation(new Vector3(-2.2f, -1.3f, 2.5f)));
        UpdateStatus("Prefab workspace");
    }

    private void BeginWalk(Pose entry, bool latched)
    {
        ResetWalkthroughEdits();
        walkEntry = entry;
        approaching = latched;
        if (approachFloor != null) approachFloor.SetActive(latched);
        walker.enabled = false;
        walker.transform.localPosition = entry.position + Vector3.up * (WalkerHalfHeight + 0.08f);
        walker.enabled = true;
        Physics.SyncTransforms();
        projection.UpdateGates(walker.transform.position, approaching);
        walking = true;
        fallSpeed = 0f;
        Vector3 forward = entry.rotation * Vector3.forward;
        yaw = Mathf.Atan2(forward.x, forward.z) * (180f / (float)Math.PI);
        pitch = 0f;
        UpdateStatus(latched ? "Dock approach" : "Walkthrough");
    }

    private void Walk(InputKeyboard keys)
    {
        if (Mouse.current is { } mouse)
        {
            Vector2 delta = mouse.delta.ReadValue();
            yaw += delta.x * 0.16f;
            pitch = Mathf.Clamp(pitch - delta.y * 0.16f, -80f, 80f);
        }
        Quaternion horizontal = Quaternion.Euler(0f, yaw, 0f);
        Vector3 motion = new(Held(keys, Key.D) - Held(keys, Key.A), 0f, Held(keys, Key.W) - Held(keys, Key.S));
        float dt = Time.unscaledDeltaTime;
        fallSpeed = walker.isGrounded ? 1f : Mathf.Min(12f, fallSpeed + 9.81f * dt);
        Vector3 step = horizontal * motion.normalized * (3f * dt);
        Vector3 feet = walker.transform.localPosition + step - Vector3.up * WalkerHalfHeight;
        float floor = FloorUnder(feet);
        step.y = Mathf.Max(-fallSpeed * dt, floor - feet.y);
        walker.Move(step);
        projection.UpdateGates(walker.transform.position, approaching);
        if (walker.transform.localPosition.y < walkEntry.position.y - 12f) BeginWalk(walkEntry, approaching);
        float eyeOffset = walker.height * walker.transform.localScale.y * 0.4f;
        camera.transform.SetLocalPositionAndRotation(walker.transform.localPosition + Vector3.up * eyeOffset,
            Quaternion.Euler(pitch, yaw, 0f));
        if (keys[Key.E].wasPressedThisFrame) Interact();
    }

    private float WalkerHalfHeight => (walker.height * 0.5f - walker.center.y) * walker.transform.localScale.y;

    private void Interact()
    {
        Transform view = camera.transform;
        const float reach = 2.5f;
        int count = Physics.RaycastNonAlloc(view.position, view.forward, interactionHits, reach, ~0,
            QueryTriggerInteraction.Ignore);
        Collider? target = null;
        float distance = reach;
        // A full buffer can omit the closest hit.
        if (count < interactionHits.Length)
        {
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = interactionHits[i];
                if (hit.distance >= distance || hit.collider == walker) continue;
                distance = hit.distance;
                target = hit.collider;
            }
        }

        string? title = target == null ? null : projection.RotateFurniture(target, walkthroughEdits);
        UpdateStatus(title == null ? "Aim at nearby furniture" : $"Rotated {title} in walkthrough");
    }

    private void ResetWalkthroughEdits()
    {
        foreach (Guid id in walkthroughEdits) projection.Apply(draft.Modules[id]);
        walkthroughEdits.Clear();
    }

    private float FloorUnder(Vector3 feet)
    {
        float floor = float.NegativeInfinity;
        foreach (StationRoom room in draft.Rooms.Values)
        {
            if (room.DetectionBoxes is { Count: > 0 } boxes)
            {
                foreach (Bounds box in boxes) Consider(box);
            }
            else Consider(room.Bounds);
        }
        return floor;

        void Consider(Bounds bounds)
        {
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            if (feet.x >= min.x && feet.x <= max.x && feet.z >= min.z && feet.z <= max.z && feet.y + 0.15f >= min.y)
                floor = Mathf.Max(floor, min.y);
        }
    }

    private void UpdateStatus(string title)
    {
        string controls = walking ? "WASD move · Mouse look · E rotate furniture · F2 workspace · F1 return to campaign"
            : "Tab select furniture · Arrows move · R rotate · Ctrl+Z undo · Ctrl+Y redo · Ctrl+S save · F2 walkthrough · F1 return";
        if (!walking && approachEntry.HasValue) controls += " · F3 dock approach";
        string module = !walking && furniture.Length > 0 ? System.Environment.NewLine + draft.Modules[furniture[selected]].AssetId : "";
        status.text = $"{draft.Name} · {title}{module}{System.Environment.NewLine}{controls}";
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (root != null)
        {
            root.SetActive(false);
            Object.Destroy(root);
        }
        if (campaignCamera != null) campaignCamera.enabled = cameraWasEnabled;
        if (paused) GameTime.Clear(TimeSource);
        if (suspended && game != null) game.InputHandler.Resume();
    }
}
