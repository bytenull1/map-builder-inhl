using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using Newtonsoft.Json;
using Space;
using Space.Data;
using UnityEngine;
using UnityEngine.SceneManagement;

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

/// <summary>
/// Stages the native player for playtest and restores their campaign controller state.
/// </summary>
internal sealed class NativePlayerState
{
    private readonly Player player;
    private readonly Scene originalScene;
    private readonly Pose body;
    private readonly Pose eye;
    private readonly Room room;
    private readonly Environment environment;
    private readonly PlayerData data;
    private readonly PlaytestEquipment equipment;
    private readonly PlaytestCampaignState campaign;
    private readonly bool invincibility;
    private readonly float speedModifier;
    private readonly float ragdollPushForce;
    private readonly bool hidden;
    private readonly List<StressSource> stress;
    private readonly List<SafeZone> safeZones;
    private readonly bool lockedCursor;
    private readonly byte footstep;
    private readonly CharacterController capsule;
    private readonly float capsuleHeight;
    private readonly Vector3 capsuleCenter;
    private readonly Dictionary<FieldInfo, object> movement = [];
    private readonly FieldInfo lean = RequiredField(typeof(PlayerController), "currentCameraLean");
    private readonly FieldInfo tilt = RequiredField(typeof(PlayerController), "currentCameraTilt");
    private readonly FieldInfo focused = RequiredField(typeof(PlayerController), "focusedInteractable");
    private readonly FieldInfo focusedFurniture = RequiredField(typeof(PlayerController), "focusedFurniture");
    private readonly FieldInfo controlled = RequiredField(typeof(PlayerController), "controlledInteractable");
    private readonly FieldInfo primaryControlled = RequiredField(typeof(PlayerController), "primaryControlledInteractable");
    private readonly FieldInfo previewTargetRoom = RequiredField(typeof(PlacePreview), "targetRoom");
    private readonly FieldInfo shipCashField = RequiredField(typeof(SaveData), "shipCash");

    internal float FeetOffset => capsuleHeight * 0.5f - capsuleCenter.y;

    internal NativePlayerState(Player player)
    {
        this.player = player;
        originalScene = player.gameObject.scene;
        PlayerController controller = player.Controller;
        EquipmentSystem eq = player.EquipmentSystem;
        Transform camera = controller.CameraAnimator.transform;
        body = new Pose(player.transform.position, player.transform.rotation);
        eye = new Pose(camera.localPosition, camera.localRotation);
        room = player.CurrentRoom;
        environment = player.CurrentEnvironment;
        data = player.Data;
        equipment = new PlaytestEquipment(player, eq);
        campaign = new PlaytestCampaignState(originalScene, shipCashField);
        invincibility = player.HealthSystem.invincibility;
        speedModifier = (float)RequiredField(typeof(HealthSystem), "currentSpeedModifier").GetValue(player.HealthSystem);
        ragdollPushForce = (float)RequiredField(typeof(PlayerController), "ragdollPushForce").GetValue(controller);
        hidden = player.hidden;
        stress = player.HealthSystem.stressSources;
        safeZones = player.HealthSystem.currentSafeZones;
        lockedCursor = controller.LockedCursor;
        footstep = controller.currentFootstepSound;
        capsule = (CharacterController)RequiredField(typeof(PlayerController), "controller").GetValue(controller);
        capsuleHeight = capsule.height;
        capsuleCenter = capsule.center;
        foreach (string name in new[] { "currentCameraLean", "currentCameraTilt", "gravityDirection", "inertiaVector",
                     "isCrouched", "isSprinting", "wantsToCrouch", "airTime", "wasJumpButtonDown", "wasCrouchButtonDown",
                     "lastSprintInputState" })
        {
            FieldInfo field = RequiredField(typeof(PlayerController), name);
            movement.Add(field, field.GetValue(controller));
        }
    }

    internal void Enter(Vector3 position, Quaternion facing)
    {
        player.Data = JsonConvert.DeserializeObject<PlayerData>(JsonConvert.SerializeObject(data))
            ?? throw new InvalidOperationException("Could not copy the player record for playtest.");
        campaign.ApplyTestEnvironment(player);
        equipment.InstallDisposableRecord();

        campaign.InstallTestCash(player);

        equipment.ParkCampaignItems();

        player.HealthSystem.stressSources = stress.Select(_ => new StressSource()).ToList();
        player.HealthSystem.currentSafeZones = [];
        // HealthSystem.currentSpeedModifier defaults to 0 until the first GameManager.OnTick fires;
        // opening Map Builder before that tick and suppressing FixedUpdate during Playtest would
        // otherwise leave MovementSpeed at 0.
        RequiredField(typeof(HealthSystem), "currentSpeedModifier").SetValue(player.HealthSystem, 1f);
        if (player.Data.HealthSystemData.currentHeartbeatRate < 50)
            player.Data.HealthSystemData.currentHeartbeatRate = 60;
        PlayerController controller = player.Controller;
        controller.Teleport(position);
        player.transform.rotation = Quaternion.Euler(0f, facing.eulerAngles.y, 0f);
        controller.CameraAnimator.transform.localRotation = Quaternion.Inverse(player.transform.rotation) * facing;
        lean.SetValue(controller, Mathf.DeltaAngle(0f, facing.eulerAngles.x));
        tilt.SetValue(controller, 0f);
        controller.ResetGravityDirection();
        RequiredField(typeof(PlayerController), "inertiaVector").SetValue(controller, Vector3.zero);
        ClearFocus();
    }

    internal void SpawnPlaytestKit(Scene playtestScene, Room room, Func<uint> nextId) =>
        equipment.SpawnPlaytestKit(playtestScene, room, nextId);

    internal void Restore(GameManager game, ManualLogSource log)
    {
        PlayerController controller = player.Controller;
        if (game != null && GameManager.Instance == game)
        {
            TryPlaytestCleanup(log, "leave furniture edit mode", () =>
            {
                ClearFurnitureFocus(controller);
                // Guard SwitchBuildMode's C# ?. calls if the focused playtest item was destroyed.
                if (focused.GetValue(controller) is Interactable stale && stale == null)
                    focused.SetValue(controller, null);
                if ((bool)RequiredField(typeof(PlayerController), "buildMode").GetValue(controller))
                    controller.SwitchBuildMode();
            });
            TryPlaytestCleanup(log, "leave noclip", () =>
            {
                if ((bool)RequiredField(typeof(PlayerController), "noclip").GetValue(controller))
                    PlaytestMenuBindings.WithSafeMenuClose(game.GameCanvas.PlayerOverlay.ConsoleMenu, log, controller.SwitchNoclip);
            });
            TryPlaytestCleanup(log, "exit ragdoll and recording camera", () =>
            {
                if (RequiredField(typeof(PlayerController), "ragdollObject").GetValue(controller) is GameObject ragdoll &&
                    ragdoll != null && ragdoll.activeSelf)
                    controller.Ragdoll();
                if (RequiredField(typeof(PlayerController), "cameraFollowingRoutine").GetValue(controller) != null)
                    controller.SetRecordingCamera();
            });
            TryPlaytestCleanup(log, "release the test interaction", () =>
            {
                if (focused.GetValue(controller) is Interactable grab && grab != null &&
                    grab.Grabbable != null && grab.Grabbable.IsGrabbed)
                    grab.Grabbable.Release(silent: true);
                for (int step = 0; step < 2 && controller.IsControlling; step++)
                {
                    Interactable current = controller.ControlledInteractable;
                    if (current is HidingSpot hiding && hiding != null) hiding.SetHidden(false);
                    controller.Leave();
                    if (controller.ControlledInteractable == current) break;
                }
                controlled.SetValue(controller, null);
                primaryControlled.SetValue(controller, null);
            });
            TryPlaytestCleanup(log, "clear interaction focus", ClearFocus);
        }

        try { RestoreCampaignState(controller); }
        finally { equipment.RemoveTestItems(); }

        if (campaign.IsCurrentCampaign(game))
        {
            campaign.RestoreWorldGravity();
            TryPlaytestCleanup(log, "restore the player HUD", () => RestoreOverlay(game));
            TryPlaytestCleanup(log, "restore the player cursor", () => controller.LockedCursor = lockedCursor);
            campaign.NotifyCashRestored(player, log);
            if (!PlaytestMenuBindings.InventoryMoving(player.EquipmentSystem)) // Verified before Playtest is enabled.
                PlaytestMenuBindings.NotifyRestored(player.EquipmentSystem.OnInventoryChanged, [], "inventory change", log);
        }
    }

    internal void RestoreAudio(GameManager game) => campaign.RestoreAudio(game);

    private void RestoreCampaignState(PlayerController controller)
    {
        equipment.TrackHeldTestItems();
        player.Data = data;
        equipment.RestoreRecord();
        campaign.RestoreSaveState();

        if (player.transform.parent != null) player.transform.SetParent(null);
        if (player.gameObject.scene != originalScene)
            SceneManager.MoveGameObjectToScene(player.gameObject, originalScene);
        if (room == null || environment == null)
            throw new InvalidOperationException("The original campaign room or atmosphere was lost during Playtest.");
        player.SetCurrentRoom(room);
        player.SetCurrentEnvironment(environment);
        controller.Teleport(body.position);
        player.transform.rotation = body.rotation;
        controller.CameraAnimator.transform.SetLocalPositionAndRotation(eye.position, eye.rotation);
        equipment.RestoreVisuals();
        player.hidden = hidden;
        player.HealthSystem.invincibility = invincibility;
        RequiredField(typeof(HealthSystem), "currentSpeedModifier")
            .SetValue(player.HealthSystem, speedModifier > 0f ? speedModifier : 1f);
        player.HealthSystem.stressSources = stress;
        player.HealthSystem.currentSafeZones = safeZones;
        controller.SetRagdollPushForce(ragdollPushForce);
        controller.currentFootstepSound = footstep;
        controller.lockedMovement = false;
        controller.lockedControls = false;
        foreach (var (field, value) in movement) field.SetValue(controller, value);
        capsule.height = capsuleHeight;
        capsule.center = capsuleCenter;
        Physics.SyncTransforms();
    }

    private void RestoreOverlay(GameManager game)
    {
        game.GameCanvas.PlayerOverlay.EffectsOverlay.ShowSleepVignette(false);
        campaign.RestoreCommandBanner(game);
        equipment.RestoreHelmetOverlay(game);
    }

    private void ClearFocus()
    {
        PlayerController controller = player.Controller;
        if (focused.GetValue(controller) is Interactable interactable && interactable != null)
            interactable.ClearHighlight();
        focused.SetValue(controller, null);
        ClearFurnitureFocus(controller);
        if (GameManager.Instance != null && GameManager.Instance.GameCanvas != null)
            GameManager.Instance.GameCanvas.Label.Clear();
    }

    private void ClearFurnitureFocus(PlayerController controller)
    {
        // PlayerController.SwitchBuildMode and ThrowInteractionRaycast use C# ?. on focusedFurniture,
        // which invokes ClearHighlight on a destroyed playtest Furniture unless the managed reference is nulled.
        if (focusedFurniture.GetValue(controller) is Furniture furniture && furniture != null)
            furniture.ClearHighlight();
        focusedFurniture.SetValue(controller, null);
        if (controller.PlacePreview is PlacePreview preview && preview != null)
        {
            if (preview.currentFurniture == null) preview.currentFurniture = null;
            preview.Cancel();
            previewTargetRoom.SetValue(preview, null);
        }
    }
}
