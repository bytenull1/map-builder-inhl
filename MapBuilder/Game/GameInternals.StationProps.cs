using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using FMOD.Studio;
using FMODUnity;
using HarmonyLib;
using Space;
using Space.Data;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class StationPropBindings
{
    private static readonly ConditionalWeakTable<Furniture, GameObject> AuthoredFurniture = new();
    private static readonly ConditionalWeakTable<Switch, GameObject> AuthoredSwitches = new();
    private static readonly ConditionalWeakTable<Grabbable, GameObject> AuthoredGrabbables = new();

    internal static void HookStationFurniture(Harmony harmony)
    {
        harmony.Patch(RequiredMethod(typeof(Furniture), nameof(Furniture.ApplyData)),
            prefix: new HarmonyMethod(typeof(StationPropBindings), nameof(ApplyStockFurnitureData)));
        harmony.Patch(RequiredMethod(typeof(Grabbable), nameof(Grabbable.ApplyData)),
            prefix: new HarmonyMethod(typeof(StationPropBindings), nameof(ApplyStockGrabbableData)));
        harmony.Patch(RequiredMethod(typeof(Switch), nameof(Switch.SwitchState), typeof(Player)),
            prefix: new HarmonyMethod(typeof(StationPropBindings), nameof(SwitchAuthoredState)));
        harmony.Patch(RequiredMethod(typeof(SellStation), nameof(SellStation.Scan), typeof(Player)),
            prefix: new HarmonyMethod(typeof(StationPropBindings), nameof(UpdateSellStationAudio)));
        System.ReadOnlySpan<string> refillerMethods =
        [
            nameof(Refiller.TryRefill), nameof(Refiller.DecreaseRefill), nameof(Refiller.IncreaseRefill),
            nameof(Refiller.RefreshRefillAmount), nameof(Refiller.RefreshRefillAmountInstantly)
        ];
        foreach (string method in refillerMethods)
        {
            MethodInfo target = method is nameof(Refiller.TryRefill) or nameof(Refiller.DecreaseRefill) or nameof(Refiller.IncreaseRefill)
                ? RequiredMethod(typeof(Refiller), method, typeof(Player))
                : RequiredMethod(typeof(Refiller), method);
            string guard = method switch
            {
                nameof(Refiller.TryRefill) => nameof(GuardRefillPurchase),
                nameof(Refiller.DecreaseRefill) or nameof(Refiller.IncreaseRefill) => nameof(GuardRefillSelection),
                _ => nameof(GuardRefillerOwner)
            };
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(StationPropBindings), guard));
        }
    }

    internal static void TickPlant(PlantSpot plant) => plant.Tick();

    internal static (Transform? Content, MeshFilter? Filter, Mesh? Mesh) ReadEmptyFood(Transform source)
    {
        if (!source.TryGetComponent(out Food food) || food.initialUsages != 0) return default;
        return (food.content, food.meshFilter, food.openedMesh);
    }

    private static bool GuardRefillerOwner(Refiller __instance) =>
        __instance.Owner != null && __instance.Owner.Docker != null;

    private static bool GuardRefillPurchase(Refiller __instance, Player __0, bool __runOriginal)
    {
        if (!__runOriginal) return true;
        if (__0 == null || !GuardRefillerOwner(__instance)) return false;
        if (!__instance.TryGetComponent(out CampaignRefillTerminal terminal)) return true;
        if (!terminal.CanPurchase()) return false;
        __instance.RefillAmount = __instance.RefillAmount;
        return true;
    }

    private static bool GuardRefillSelection(Refiller __instance, bool __runOriginal)
    {
        if (!__runOriginal) return true;
        if (!GuardRefillerOwner(__instance)) return false;
        if (__instance.TryGetComponent(out CampaignRefillTerminal terminal)) terminal.Sync();
        return true;
    }

    internal static TMP_InputField KeypadInput(PinCodeTemp keypad) => keypad.inputField;

    private static bool ApplyStockFurnitureData(Furniture __instance) => !AuthoredFurniture.TryGetValue(__instance, out _);

    internal static void BindCampaignFurniture(GameObject module, System.Guid moduleId, Room? room, SaveData save,
        CampaignPlacementRecord placement, List<Furniture>? restoredFurniture)
    {
        Furniture[] items = module.GetComponentsInChildren<Furniture>(true);
        if (items.Length != 1) return;
        Furniture furniture = items[0];
        if (furniture == null || furniture.moveObject == null) return;

        if (placement.Furniture.TryGetValue(moduleId, out uint savedId) && savedId >= 1000000 &&
            save.GetObjectData(savedId) is FurnitureData savedData)
        {
            AuthoredFurniture.Remove(furniture);
            furniture.id = savedId;
            furniture.homeRoom = room;
            furniture.cachedParentRoom = room;
            furniture.Data = savedData;
            restoredFurniture?.Add(furniture);
        }
        else if (placement.Furniture.ContainsKey(moduleId))
        {
            placement.Furniture.Remove(moduleId);
        }

        void Persist()
        {
            if (furniture == null || furniture.moveObject == null || furniture.Data == null) return;
            if (furniture.id == 0)
            {
                uint id = save.NextFreeID;
                furniture.id = id;
                furniture.Data.id = id;
                placement.Furniture[moduleId] = id;
                AuthoredFurniture.Remove(furniture);
            }
            furniture.Data.GameObjectData.Position = furniture.moveObject.transform.localPosition;
            furniture.Data.GameObjectData.Rotation = furniture.moveObject.transform.localRotation;
            save.SaveObjectData(furniture.Data);
        }

        furniture.OnMoved.AddListener(Persist);
        furniture.OnParentChanged.AddListener(Persist);
    }

    internal static void ApplyCampaignFurniture(List<Furniture> restoredFurniture, BepInEx.Logging.ManualLogSource log)
    {
        foreach (Furniture furniture in restoredFurniture)
        {
            if (furniture == null || furniture.Data == null) continue;
            try { furniture.ApplyData(); }
            catch (System.Exception error)
            {
                log.LogError($"[campaign] Could not apply saved furniture '{furniture.name}' ({furniture.EditorID}) " +
                    $"in room {furniture.Data.parentRoomID}: {error}");
            }
        }
    }

    private static bool ApplyStockGrabbableData(Grabbable __instance, bool __runOriginal)
    {
        if (!__runOriginal || !AuthoredGrabbables.TryGetValue(__instance, out _)) return true;
        if (__instance.Data != null)
        {
            __instance.UseGravity = __instance.Data.useGravity;
            __instance.gameObject.SetActive(__instance.Data.isActive);
        }
        __instance.initialized = true;
        return false;
    }

    private static bool SwitchAuthoredState(Switch __instance, bool __runOriginal)
    {
        if (!__runOriginal || !AuthoredSwitches.TryGetValue(__instance, out _)) return true;
        __instance.Enabled = !__instance.Enabled;
        // Stock Switch.SwitchState omits the world position, playing at (0,0,0), which is silent in playtest and distant rooms.
        EventReference sound = __instance.switchEvent;
        if (!sound.IsNull) RuntimeManager.PlayOneShot(sound, __instance.transform.position);
        return false;
    }

    private static void UpdateSellStationAudio(SellStation __instance, bool __runOriginal)
    {
        if (!__runOriginal) return;
        EventInstance sound = __instance.scanningSoundInstance;
        if (sound.isValid())
            sound.set3DAttributes(__instance.transform.To3DAttributes());
    }

    internal static void PlayLightSwitchSound(LightSource light)
    {
        if (light == null) return;
        EventReference sound = light.switchEvent;
        if (!sound.IsNull) RuntimeManager.PlayOneShot(sound, light.transform.position);
    }

    internal static void ClearControlEvents(Interactable control)
    {
        control.onInteracted = new UnityEvent<Player>();
        control.onConfirmed = new UnityEvent();
        control.onClicked = new UnityEvent();
        control.onLeft = new UnityEvent();
    }

    internal static Dictionary<Transform, Material[]> MaturePlantMaterials(Transform source)
    {
        var materials = new Dictionary<Transform, Material[]>();
        foreach (PlantSpot plant in source.GetComponentsInChildren<PlantSpot>(true))
        {
            MeshRenderer renderer = plant.plantMeshRenderer;
            Material[] mature = plant.stage2Materials;
            if (renderer != null && mature.Length > 0) materials[renderer.transform] = mature;
        }
        return materials;
    }

    internal static void PrepareStationProp(GameObject clone, Room? room, Transform? source = null,
        StationPlant species = StationPlant.Pink, bool original = false, Environment? stationEnvironment = null)
    {
        // Resource prefabs keep their local interactable events, colliders, mounts and door leaves.
        // Seed save components before Awake so none can read or write an installed instance's data.
        foreach (Furniture furniture in clone.GetComponentsInChildren<Furniture>(true))
        {
            furniture.id = 0u;
            furniture.cachedParentRoom = room;
            furniture.Data = new FurnitureData(1, room == null ? 0 : room.Data.ID);
            AuthoredFurniture.Add(furniture, clone);
        }
        PreparePowerAndSwitches(clone, source, original);
        foreach (TrashCan trash in clone.GetComponentsInChildren<TrashCan>(true))
        {
            trash.id = 0u;
            trash.Data = new IntegerData(1);
        }
        foreach (VendingMachine vending in clone.GetComponentsInChildren<VendingMachine>(true))
        {
            vending.id = 0u;
            vending.Data = new StorageData(1) { value = 100 };
        }
        foreach (PlantSpot plant in clone.GetComponentsInChildren<PlantSpot>(true))
        {
            plant.id = 0u;
            plant.Data = new PlantSpotData(1) { currentPlant = (byte)species, currentStage = species == StationPlant.None ? (byte)0 : (byte)2 };
            if (room != null && room.TryGetComponent(out Environment env)) plant.currentEnvironment = env;
            else if (original) plant.currentEnvironment = stationEnvironment;
        }
        foreach (Shop shop in clone.GetComponentsInChildren<Shop>(true))
        {
            // Clear any UI items already spawned by the live scene source so Start() populates cleanly once.
            Transform? content = shop.transform.Find("DisplayCanvas/Display/ScrollGrid/Viewport/Content");
            if (content != null)
            {
                for (int i = content.childCount - 1; i >= 0; i--) Object.DestroyImmediate(content.GetChild(i).gameObject);
            }
        }
        foreach (Elevator elevator in clone.GetComponentsInChildren<Elevator>(true))
        {
            elevator.id = 0u;
            var posData = new PositionData(1);
            posData.gameObjectData.Position = elevator.transform.localPosition;
            elevator.Data = posData;
        }
        PrepareGrabbables(clone, room, source);
        PrepareLootAndConsumables(clone, original);
        PrepareProductionAndChipSupplies(clone);
        if (original) StationPropPresentationBindings.DisconnectOriginalSceneEvents(clone);
        if (!original || StockStationSource.IsHolographicMonitor(clone.transform)) StationPropPresentationBindings.StabilizeWorldSpaceUI(clone);
    }

    internal static void PrepareCanister(ResourceContainer canister)
    {
        canister.id = 0u;
        canister.Data = new StorageData(1u) { value = canister.Capacity };
    }

    internal static void PrepareOriginalItem(Grabbable item, GrabbableData data, bool campaign)
    {
        item.Data = data;
        if (!campaign)
        {
            item.CachedRigidbody.useGravity = data.useGravity;
            item.CachedRigidbody.isKinematic = data.appliedGravity;
        }
        if (campaign) AuthoredGrabbables.Remove(item);
    }


    private static void PreparePowerAndSwitches(GameObject clone, Transform? source, bool original)
    {
        Gate[] stockGates = source == null ? [] : source.GetComponentsInChildren<Gate>(true);
        Gate[] cloneGates = clone.GetComponentsInChildren<Gate>(true);
        var preparedGates = new HashSet<Gate>();
        for (int index = 0; index < cloneGates.Length; index++)
        {
            Gate gate = cloneGates[index];
            Gate stockGate = index < stockGates.Length ? stockGates[index] : gate;
            StationComponentBindings.PrepareGate(stockGate, gate, 1u);
            if (clone.GetComponentInChildren<SellStation>(true) != null)
            {
                // SellStation opens its lift gate in OnEnable; mark data open so ApplyData matches.
                gate.Data.enabled = false;
            }
            preparedGates.Add(gate);
        }
        LightSource[] originalFixtures = original && source != null ? source.GetComponentsInChildren<LightSource>(true) : [];
        int fixture = 0;
        foreach (Powerable prop in clone.GetComponentsInChildren<Powerable>(true))
        {
            if (prop is Gate gate && preparedGates.Contains(gate)) continue;
            prop.id = 0u;
            prop.endlessPowered = true;
            bool enabled = true;
            if (prop is LightSource && fixture < originalFixtures.Length)
                enabled = originalFixtures[fixture++].EndlessPowered;
            prop.Data = new PowerableData(1) { powered = true, connected = enabled, enabled = enabled };
        }
        Furnace? furnace = clone.GetComponentInChildren<Furnace>(true);
        foreach (Switch toggle in clone.GetComponentsInChildren<Switch>(true))
        {
            toggle.id = 0u;
            Switch? stock = original && source != null ? source.GetComponentInChildren<Switch>(true) : null;
            toggle.Data = new StateData(1) { active = stock == null || stock.Data == null || stock.Data.active };
            toggle.onEnabled = new UnityEvent();
            toggle.onDisabled = new UnityEvent();
            toggle.onStateChanged = new UnityEvent<bool>();
            if (furnace != null)
            {
                toggle.OnStateChanged.AddListener(enabled => furnace.Enabled = enabled);
                furnace.Enabled = true;
            }
            AuthoredSwitches.Add(toggle, clone);
        }
    }

    private static void PrepareGrabbables(GameObject clone, Room? room, Transform? source)
    {
        foreach (Grabbable grabbable in clone.GetComponentsInChildren<Grabbable>(true))
        {
            grabbable.id = 0u;
            grabbable.cachedParentRoom = room;
            string prefabName = source != null ? source.name : grabbable.gameObject.name;
            var grabData = new GrabbableData(1u, room == null ? 0u : room.Data.ID, prefabName)
            {
                isActive = true,
                useGravity = true,
                appliedGravity = true
            };
            grabData.GameObjectData.Position = grabbable.transform.localPosition;
            grabData.GameObjectData.Rotation = grabbable.transform.localRotation;
            grabbable.Data = grabData;
            AuthoredGrabbables.Add(grabbable, clone);
        }
    }

    private static void PrepareLootAndConsumables(GameObject clone, bool original)
    {
        foreach (SeedPack pack in clone.GetComponentsInChildren<SeedPack>(true))
        {
            pack.id = 0u;
            pack.Data = new ByteData(1u) { value = (byte)pack.contents.Length };
        }
        foreach (LootBox lootBox in clone.GetComponentsInChildren<LootBox>(true))
        {
            lootBox.id = 0u;
            lootBox.Data = new StateData(1u) { active = true };
        }
        foreach (ChipStand stand in clone.GetComponentsInChildren<ChipStand>(true))
        {
            stand.id = 0u;
            stand.Data = new ArrayInventoryData(1u, 6);
            if (stand.chips != null)
                foreach (MeshRenderer renderer in stand.chips)
                    if (renderer != null) renderer.enabled = false;
        }
        foreach (Consumable consumable in clone.GetComponentsInChildren<Consumable>(true))
        {
            consumable.id = 0u;
            byte uses = consumable.stockCountMaterials is { Length: > 0 } mats ? (byte)(mats.Length - 1) : (byte)1;
            consumable.Data = new ByteData(1u) { value = uses };
        }
        foreach (Food food in clone.GetComponentsInChildren<Food>(true))
        {
            food.id = 0u;
            // Zero starts the stock item as empty packaging.
            byte usages = (byte)food.initialUsages;
            food.Data = new FoodData(1u) { usages = usages, spoilTime = food.initialSpoilTime };
        }
        foreach (Cleanable cleanable in clone.GetComponentsInChildren<Cleanable>(true))
        {
            cleanable.id = 0u;
            bool initiallyDirty = !original || cleanable.initiallyDirty;
            cleanable.Data = new ByteData(1u) { value = initiallyDirty ? (byte)100 : (byte)0 };
        }
    }

    private static void PrepareProductionAndChipSupplies(GameObject clone)
    {
        foreach (Drill drill in clone.GetComponentsInChildren<Drill>(true))
        {
            drill.id = 0u;
            drill.Data = new StorageData(1u);
        }
        foreach (SolarController solar in clone.GetComponentsInChildren<SolarController>(true))
        {
            solar.id = 0u;
            // Detach from the stock SolarStation panel pivot so rotating our controller never moves stock scenery.
            GameObject pivot = StationAssembly.Child(solar.transform, "SolarPivot");
            solar.anchor = pivot.transform;
            solar.Data = new StorageData(1u) { value = 25, capacity = 45 };
        }
        foreach (ResourceManufacturer manufacturer in clone.GetComponentsInChildren<ResourceManufacturer>(true))
        {
            manufacturer.id = 0u;
            // Oxygen and fuel manufacturers start empty, as a new stock station does. Oxygen output
            // depends on planted crops; the fuel furnace waits for ore.
            bool empty = manufacturer.name.Contains("Oxygen", System.StringComparison.OrdinalIgnoreCase) ||
                manufacturer.name.Contains("Fuel", System.StringComparison.OrdinalIgnoreCase);
            manufacturer.Data = new ManufacturerData(1u) { chargedCells = empty ? (byte)0 : (byte)2 };
        }
        foreach (ChipDispenser dispenser in clone.GetComponentsInChildren<ChipDispenser>(true))
        {
            dispenser.id = 0u;
            // Leave availableSequences empty so custom dispensers never touch campaign story sequences,
            // while keeping the WorldSpace display, buttons, and chip return slot active and safe.
            dispenser.Data = new ChipDispenserData(1u) { selectedSequenceID = byte.MaxValue, remainingChips = 5 };
        }
    }

    internal static void PrepareFurnace(Furnace furnace, ResourceManufacturer manufacturer) =>
        furnace.cellManufacturer = manufacturer;

    internal static void SetSolarControllerLabel(SolarController controller, int number)
    {
        Transform? label = controller.transform.Find("DisplayCanvas/Display/IDCell/IncreaseLabel");
        if (label == null) return;
        string text = $"#{number:D2}";
        if (label.TryGetComponent(out TMP_Text tmp))
        {
            tmp.text = text;
            return;
        }
        if (label.TryGetComponent(out Text uiText))
            uiText.text = text;
    }
}
