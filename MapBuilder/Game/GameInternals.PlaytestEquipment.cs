using System;
using System.Collections.Generic;
using Space;
using Space.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal sealed class PlaytestEquipment
{
    private readonly Player player;
    private readonly EquipmentSystemData equipment;
    private readonly Suit? suit;
    private readonly Belt? belt;
    private readonly Backpack? backpack;
    private readonly Grabbable? leftHand;
    private readonly Grabbable? rightHand;
    private readonly bool leftHandActive;
    private readonly bool rightHandActive;
    private readonly MeshRenderer helmetMesh;
    private readonly MeshRenderer chestplateMesh;
    private readonly MeshRenderer beltMesh;
    private readonly MeshRenderer backpackMesh;
    private readonly bool helmetEnabled;
    private readonly bool chestplateEnabled;
    private readonly bool beltEnabled;
    private readonly bool backpackEnabled;
    private readonly Material? helmetMaterial;
    private readonly Material? chestplateMaterial;
    private readonly Material? beltMaterial;
    private readonly Material? backpackMaterial;
    private readonly bool helmetOverlayEnabled;
    private readonly bool flashlight;
    private readonly List<GameObject> disposableItems = [];

    internal PlaytestEquipment(Player player, EquipmentSystem eq)
    {
        this.player = player;
        equipment = eq.data;
        suit = eq.CachedSuitItem;
        belt = eq.CachedBeltItem;
        backpack = eq.CachedBackpackItem;
        leftHand = eq.CachedLeftHandItem;
        rightHand = eq.CachedRightHandItem;
        leftHandActive = leftHand != null && leftHand.gameObject.activeSelf;
        rightHandActive = rightHand != null && rightHand.gameObject.activeSelf;
        helmetMesh = (MeshRenderer)RequiredField(typeof(EquipmentSystem), "helmetMesh").GetValue(eq);
        chestplateMesh = (MeshRenderer)RequiredField(typeof(EquipmentSystem), "chestplateMesh").GetValue(eq);
        beltMesh = (MeshRenderer)RequiredField(typeof(EquipmentSystem), "beltMesh").GetValue(eq);
        backpackMesh = (MeshRenderer)RequiredField(typeof(EquipmentSystem), "backpackMesh").GetValue(eq);
        helmetEnabled = helmetMesh.enabled;
        chestplateEnabled = chestplateMesh.enabled;
        beltEnabled = beltMesh.enabled;
        backpackEnabled = backpackMesh.enabled;
        helmetMaterial = helmetMesh.sharedMaterial;
        chestplateMaterial = chestplateMesh.sharedMaterial;
        beltMaterial = beltMesh.sharedMaterial;
        backpackMaterial = backpackMesh.sharedMaterial;
        helmetOverlayEnabled = GameManager.Instance.GameCanvas.HelmetOverlay.Enabled || eq.SuitEquipped;
        flashlight = eq.Flashlight.Enabled;
    }

    internal void InstallDisposableRecord()
    {
        EquipmentSystemData disposableEq = player.Data.EquipmentSystemData;
        disposableEq.suitID = 0u;
        disposableEq.beltID = 0u;
        disposableEq.backpackID = 0u;
        disposableEq.rightHandItemID = 0u;
        disposableEq.leftHandItemID = 0u;
        player.EquipmentSystem.data = disposableEq;
    }

    internal void ParkCampaignItems()
    {
        // Park live campaign equipment without mutating campaign Grabbable data or scene parents.
        if (leftHand != null) leftHand.gameObject.SetActive(false);
        if (rightHand != null) rightHand.gameObject.SetActive(false);
        EquipmentSystem eq = player.EquipmentSystem;
        eq.CachedSuitItem = null;
        eq.CachedBeltItem = null;
        eq.CachedBackpackItem = null;
        eq.CachedLeftHandItem = null;
        eq.CachedRightHandItem = null;
        helmetMesh.enabled = false;
        chestplateMesh.enabled = false;
        beltMesh.enabled = false;
        backpackMesh.enabled = false;
        eq.Flashlight.Enabled = false;
    }

    internal void SpawnPlaytestKit(Scene playtestScene, Room room, Func<uint> nextId)
    {
        EquipmentSystem eq = player.EquipmentSystem;
        if (SpawnItem<Suit>("Prefabs/Items/Pilot_Suit", playtestScene, room, nextId) is { } testSuit)
        {
            eq.CachedSuitItem = testSuit;
            eq.data.suitID = testSuit.ID;
            helmetMesh.material = testSuit.Material;
            helmetMesh.enabled = true;
            chestplateMesh.material = testSuit.Material;
            chestplateMesh.enabled = true;
            testSuit.Enabled = false;
            HelmetOverlay overlay = GameManager.Instance.GameCanvas.HelmetOverlay;
            overlay.Animator.SetHelmetOverlaySprite(testSuit.HelmetOverlay);
            SettleHelmetOverlay(overlay, equipped: true);
            // Sync HeartbeatAnimator after enabling HelmetOverlay (so Awake initializes alertSound3D):
            // if Playtest started before the first Player.Tick, the prefab defaults leave '?' and
            // the LIFE THREAT alert active.
            overlay.HeartbeatAnimator.SetHeartbeat(player.HealthSystem.HeartbeatRate);
            overlay.HeartbeatAnimator.LifeThreatAlertEnabled = false;
        }
        if (SpawnItem<Belt>("Prefabs/Items/Belt", playtestScene, room, nextId) is { } testBelt)
        {
            eq.CachedBeltItem = testBelt;
            eq.data.beltID = testBelt.ID;
            beltMesh.material = testBelt.Material;
            beltMesh.enabled = true;
            testBelt.Enabled = false;
        }
        eq.NotifyInventoryChanged();
    }

    private T? SpawnItem<T>(string resourcePath, Scene playtestScene, Room room, Func<uint> nextId) where T : Grabbable
    {
        GameObject prefab = Resources.Load<GameObject>(resourcePath);
        if (prefab == null) return null;
        GameObject holder = new("PlaytestItemHolder");
        holder.SetActive(false);
        SceneManager.MoveGameObjectToScene(holder, playtestScene);
        GameObject clone = Object.Instantiate(prefab, holder.transform, false);
        clone.name = prefab.name;
        if (!clone.TryGetComponent(out T item))
        {
            Object.Destroy(holder);
            return null;
        }
        uint id = nextId();
        RequiredField(typeof(SaveObject<GrabbableData>), "id").SetValue(item, 0u);
        item.Data = new GrabbableData(id, room.EditorID, clone.name)
        {
            isActive = true,
            useGravity = true,
            appliedGravity = true
        };
        if (clone.TryGetComponent(out ArrayInventory arrayInv))
        {
            uint invId = nextId();
            RequiredField(typeof(SaveObject<ArrayInventoryData>), "id").SetValue(arrayInv, 0u);
            arrayInv.Data = new ArrayInventoryData(invId, (byte)arrayInv.SlotsCount);
        }
        else if (clone.TryGetComponent(out ListInventory listInv))
        {
            uint invId = nextId();
            RequiredField(typeof(SaveObject<ListInventoryData>), "id").SetValue(listInv, 0u);
            listInv.Data = new ListInventoryData(invId);
        }
        clone.transform.SetParent(room.ContentParent, false);
        clone.transform.localPosition = Vector3.up * 0.5f;
        Object.Destroy(holder);
        clone.SetActive(true);
        StationComponentBindings.RegisterTransient(item);
        if (clone.TryGetComponent(out ArrayInventory activeArrayInv)) StationComponentBindings.RegisterTransient(activeArrayInv);
        else if (clone.TryGetComponent(out ListInventory activeListInv)) StationComponentBindings.RegisterTransient(activeListInv);
        disposableItems.Add(clone);
        return item;
    }

    internal void TrackHeldTestItems()
    {
        EquipmentSystem eq = player.EquipmentSystem;
        TrackHeldTestItem(eq.CachedLeftHandItem);
        TrackHeldTestItem(eq.CachedRightHandItem);
    }

    internal void RestoreRecord()
    {
        EquipmentSystem eq = player.EquipmentSystem;
        eq.data = equipment;
        eq.CachedSuitItem = suit;
        eq.CachedBeltItem = belt;
        eq.CachedBackpackItem = backpack;
        eq.CachedLeftHandItem = leftHand;
        eq.CachedRightHandItem = rightHand;
    }

    internal void RestoreVisuals()
    {
        if (leftHand != null) leftHand.gameObject.SetActive(leftHandActive);
        if (rightHand != null) rightHand.gameObject.SetActive(rightHandActive);
        helmetMesh.sharedMaterial = helmetMaterial;
        helmetMesh.enabled = helmetEnabled;
        chestplateMesh.sharedMaterial = chestplateMaterial;
        chestplateMesh.enabled = chestplateEnabled;
        beltMesh.sharedMaterial = beltMaterial;
        beltMesh.enabled = beltEnabled;
        backpackMesh.sharedMaterial = backpackMaterial;
        backpackMesh.enabled = backpackEnabled;
        player.EquipmentSystem.Flashlight.Enabled = flashlight;
    }

    internal void RestoreHelmetOverlay(GameManager game)
    {
        HelmetOverlay overlay = game.GameCanvas.HelmetOverlay;
        if (suit != null) overlay.Animator.SetHelmetOverlaySprite(suit.HelmetOverlay);
        SettleHelmetOverlay(overlay, equipped: helmetOverlayEnabled);
        if (helmetOverlayEnabled)
        {
            overlay.HeartbeatAnimator.SetHeartbeat(player.HealthSystem.HeartbeatRate);
            overlay.HeartbeatAnimator.LifeThreatAlertEnabled = player.HealthSystem.LifeThreat;
        }
    }

    internal static void SettleHelmetOverlay(HelmetOverlay overlay, bool equipped)
    {
        overlay.ResetSway();
        overlay.transform.localPosition = Vector3.zero;
        HelmetAnimator animator = overlay.Animator;
        animator.StopAllCoroutines();
        if (RequiredField(typeof(HelmetAnimator), "breathImage").GetValue(animator) is Image breath)
            breath.color = Color.clear;
        if (RequiredField(typeof(HelmetAnimator), "helmet").GetValue(animator) is Transform helmet)
        {
            Vector3 initial = (Vector3)RequiredField(typeof(HelmetAnimator), "initialHelmetPosition").GetValue(animator);
            helmet.localPosition = equipped ? Vector3.zero : initial;
        }
        if (RequiredField(typeof(HelmetAnimator), "helmetImage").GetValue(animator) is Image visor)
            visor.color = equipped ? Color.clear : Color.white;
        if (RequiredField(typeof(HelmetAnimator), "helmetBoundsImage").GetValue(animator) is Image bounds)
            bounds.color = equipped ? Color.white : Color.clear;
        overlay.Enabled = equipped;
    }

    internal void RemoveTestItems()
    {
        // Held test items may have moved out of the disposable scene.
        foreach (GameObject item in disposableItems)
        {
            if (item == null) continue;
            item.SetActive(false);
            Object.Destroy(item);
        }
        disposableItems.Clear();
    }

    private void TrackHeldTestItem(Grabbable? held)
    {
        if (held != null && held != leftHand && held != rightHand && !disposableItems.Contains(held.gameObject))
            disposableItems.Add(held.gameObject);
    }

}
