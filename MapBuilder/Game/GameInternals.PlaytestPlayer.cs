using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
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
    private readonly record struct MovementSnapshot(
        float CameraLean,
        float CameraTilt,
        Vector3 GravityDirection,
        Vector3 InertiaVector,
        bool IsCrouched,
        bool IsSprinting,
        bool WantsToCrouch,
        float AirTime,
        bool WasJumpButtonDown,
        bool WasCrouchButtonDown,
        bool LastSprintInputState);

    private readonly MovementSnapshot movement;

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
        campaign = new PlaytestCampaignState(originalScene);
        invincibility = player.HealthSystem.invincibility;
        speedModifier = player.HealthSystem.currentSpeedModifier;
        ragdollPushForce = controller.ragdollPushForce;
        hidden = player.hidden;
        stress = player.HealthSystem.stressSources;
        safeZones = player.HealthSystem.currentSafeZones;
        lockedCursor = controller.LockedCursor;
        footstep = controller.currentFootstepSound;
        capsule = controller.controller;
        capsuleHeight = capsule.height;
        capsuleCenter = capsule.center;
        movement = new MovementSnapshot(
            controller.currentCameraLean,
            controller.currentCameraTilt,
            controller.gravityDirection,
            controller.inertiaVector,
            controller.isCrouched,
            controller.isSprinting,
            controller.wantsToCrouch,
            controller.airTime,
            controller.wasJumpButtonDown,
            controller.wasCrouchButtonDown,
            controller.lastSprintInputState);
    }

    internal void Enter(Vector3 position, Quaternion facing)
    {
        player.Data = PlaytestPlayerDataCopy.Copy(data);
        campaign.ApplyTestEnvironment(player);
        equipment.InstallDisposableRecord();

        campaign.InstallTestCash(player);

        equipment.ParkCampaignItems();

        player.HealthSystem.stressSources = stress.Select(_ => new StressSource()).ToList();
        player.HealthSystem.currentSafeZones = [];
        // HealthSystem.currentSpeedModifier defaults to 0 until the first GameManager.OnTick fires;
        // opening Map Builder before that tick and suppressing FixedUpdate during Playtest would
        // otherwise leave MovementSpeed at 0.
        player.HealthSystem.currentSpeedModifier = 1f;
        if (player.Data.HealthSystemData.currentHeartbeatRate < 50)
            player.Data.HealthSystemData.currentHeartbeatRate = 60;
        PlayerController controller = player.Controller;
        controller.Teleport(position);
        player.transform.rotation = Quaternion.Euler(0f, facing.eulerAngles.y, 0f);
        controller.CameraAnimator.transform.localRotation = Quaternion.Inverse(player.transform.rotation) * facing;
        controller.currentCameraLean = Mathf.DeltaAngle(0f, facing.eulerAngles.x);
        controller.currentCameraTilt = 0f;
        controller.ResetGravityDirection();
        controller.inertiaVector = Vector3.zero;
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
                if (controller.focusedInteractable == null)
                    controller.focusedInteractable = null;
                if (controller.buildMode)
                    controller.SwitchBuildMode();
            });
            TryPlaytestCleanup(log, "leave noclip", () =>
            {
                if (controller.noclip)
                    PlaytestMenuBindings.WithSafeMenuClose(game.GameCanvas.PlayerOverlay.ConsoleMenu, log, controller.SwitchNoclip);
            });
            TryPlaytestCleanup(log, "exit ragdoll and recording camera", () =>
            {
                if (controller.ragdollObject != null && controller.ragdollObject.activeSelf)
                    controller.Ragdoll();
                if (controller.cameraFollowingRoutine != null)
                    controller.SetRecordingCamera();
            });
            TryPlaytestCleanup(log, "release the test interaction", () =>
            {
                if (controller.focusedInteractable is Interactable grab && grab != null &&
                    grab.Grabbable != null && grab.Grabbable.IsGrabbed)
                    grab.Grabbable.Release(silent: true);
                for (int step = 0; step < 2 && controller.IsControlling; step++)
                {
                    Interactable current = controller.ControlledInteractable;
                    if (current is HidingSpot hiding && hiding != null) hiding.SetHidden(false);
                    controller.Leave();
                    if (controller.ControlledInteractable == current) break;
                }
                controller.controlledInteractable = null;
                controller.primaryControlledInteractable = null;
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
        player.HealthSystem.currentSpeedModifier = speedModifier > 0f ? speedModifier : 1f;
        player.HealthSystem.stressSources = stress;
        player.HealthSystem.currentSafeZones = safeZones;
        controller.SetRagdollPushForce(ragdollPushForce);
        controller.currentFootstepSound = footstep;
        controller.lockedMovement = false;
        controller.lockedControls = false;
        controller.currentCameraLean = movement.CameraLean;
        controller.currentCameraTilt = movement.CameraTilt;
        controller.gravityDirection = movement.GravityDirection;
        controller.inertiaVector = movement.InertiaVector;
        controller.isCrouched = movement.IsCrouched;
        controller.isSprinting = movement.IsSprinting;
        controller.wantsToCrouch = movement.WantsToCrouch;
        controller.airTime = movement.AirTime;
        controller.wasJumpButtonDown = movement.WasJumpButtonDown;
        controller.wasCrouchButtonDown = movement.WasCrouchButtonDown;
        controller.lastSprintInputState = movement.LastSprintInputState;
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
        if (controller.focusedInteractable != null)
            controller.focusedInteractable.ClearHighlight();
        controller.focusedInteractable = null;
        ClearFurnitureFocus(controller);
        if (GameManager.Instance != null && GameManager.Instance.GameCanvas != null)
            GameManager.Instance.GameCanvas.Label.Clear();
    }

    private void ClearFurnitureFocus(PlayerController controller)
    {
        // PlayerController.SwitchBuildMode and ThrowInteractionRaycast use C# ?. on focusedFurniture,
        // which invokes ClearHighlight on a destroyed playtest Furniture unless the managed reference is nulled.
        if (controller.focusedFurniture != null)
            controller.focusedFurniture.ClearHighlight();
        controller.focusedFurniture = null;
        if (controller.PlacePreview is PlacePreview preview && preview != null)
        {
            if (preview.currentFurniture == null) preview.currentFurniture = null;
            preview.Cancel();
            preview.targetRoom = null;
        }
    }
}
