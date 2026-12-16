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

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class StationPropBindings
{
    private static readonly ConditionalWeakTable<Furniture, GameObject> AuthoredFurniture = new();
    private static readonly ConditionalWeakTable<Switch, GameObject> AuthoredSwitches = new();
    private static readonly ConditionalWeakTable<Grabbable, GameObject> AuthoredGrabbables = new();
    private static System.Action<PlantSpot> tickPlant = null!;

    internal static void HookStationFurniture(Harmony harmony)
    {
        RequiredField(typeof(SellStation), "scanningSoundInstance");
        tickPlant = (System.Action<PlantSpot>)RequiredMethod(typeof(PlantSpot), "Tick")
            .CreateDelegate(typeof(System.Action<PlantSpot>));
        harmony.Patch(RequiredMethod(typeof(Furniture), "ApplyData"),
            prefix: new HarmonyMethod(typeof(StationPropBindings), nameof(ApplyStockFurnitureData)));
        harmony.Patch(RequiredMethod(typeof(Grabbable), "ApplyData"),
            prefix: new HarmonyMethod(typeof(StationPropBindings), nameof(ApplyStockGrabbableData)));
        harmony.Patch(RequiredMethod(typeof(Switch), "SwitchState", typeof(Player)),
            prefix: new HarmonyMethod(typeof(StationPropBindings), nameof(SwitchAuthoredState)));
        harmony.Patch(RequiredMethod(typeof(SellStation), nameof(SellStation.Scan), typeof(Player)),
            prefix: new HarmonyMethod(typeof(StationPropBindings), nameof(UpdateSellStationAudio)));
        foreach (string method in new[] { nameof(Refiller.TryRefill), nameof(Refiller.DecreaseRefill),
            nameof(Refiller.IncreaseRefill), nameof(Refiller.RefreshRefillAmount), nameof(Refiller.RefreshRefillAmountInstantly) })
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

    internal static void TickPlant(PlantSpot plant) => tickPlant(plant);

    private static int InitialFoodUsages(Food food) =>
        (int)RequiredField(typeof(Food), "initialUsages").GetValue(food);

    internal static (Transform? Content, MeshFilter? Filter, Mesh? Mesh) ReadEmptyFood(Transform source)
    {
        if (!source.TryGetComponent(out Food food) || InitialFoodUsages(food) != 0) return default;
        return ((Transform?)RequiredField(typeof(Food), "content").GetValue(food),
            (MeshFilter?)RequiredField(typeof(Food), "meshFilter").GetValue(food),
            (Mesh?)RequiredField(typeof(Food), "openedMesh").GetValue(food));
    }

    private static bool GuardRefillerOwner(Refiller __instance) =>
        __instance.Owner != null && __instance.Owner.Docker != null;

    private static bool GuardRefillPurchase(Refiller __instance, Player __0)
    {
        if (__0 == null || !GuardRefillerOwner(__instance)) return false;
        if (!__instance.TryGetComponent(out CampaignRefillTerminal terminal)) return true;
        if (!terminal.CanPurchase()) return false;
        __instance.RefillAmount = __instance.RefillAmount;
        return true;
    }

    private static bool GuardRefillSelection(Refiller __instance)
    {
        if (!GuardRefillerOwner(__instance)) return false;
        if (__instance.TryGetComponent(out CampaignRefillTerminal terminal)) terminal.Sync();
        return true;
    }

    internal static TMP_InputField KeypadInput(PinCodeTemp keypad) =>
        (TMP_InputField)RequiredField(typeof(PinCodeTemp), "inputField").GetValue(keypad);

    private static bool ApplyStockFurnitureData(Furniture __instance) => !AuthoredFurniture.TryGetValue(__instance, out _);

    private static bool ApplyStockGrabbableData(Grabbable __instance)
    {
        if (!AuthoredGrabbables.TryGetValue(__instance, out _)) return true;
        if (__instance.Data != null)
        {
            __instance.UseGravity = __instance.Data.useGravity;
            __instance.gameObject.SetActive(__instance.Data.isActive);
        }
        RequiredField(typeof(Grabbable), "initialized").SetValue(__instance, true);
        return false;
    }

    private static bool SwitchAuthoredState(Switch __instance)
    {
        if (!AuthoredSwitches.TryGetValue(__instance, out _)) return true;
        __instance.Enabled = !__instance.Enabled;
        // Stock Switch.SwitchState omits the world position, playing at (0,0,0), which is silent in playtest and distant rooms.
        var sound = (EventReference)RequiredField(typeof(Switch), "switchEvent").GetValue(__instance);
        if (!sound.IsNull) RuntimeManager.PlayOneShot(sound, __instance.transform.position);
        return false;
    }

    private static void UpdateSellStationAudio(SellStation __instance, EventInstance ___scanningSoundInstance)
    {
        if (___scanningSoundInstance.isValid())
            ___scanningSoundInstance.set3DAttributes(__instance.transform.To3DAttributes());
    }

    internal static void PlayLightSwitchSound(LightSource light)
    {
        if (light == null) return;
        var sound = (EventReference)RequiredField(typeof(LightSource), "switchEvent").GetValue(light);
        if (!sound.IsNull) RuntimeManager.PlayOneShot(sound, light.transform.position);
    }

    internal static void ClearControlEvents(Interactable control)
    {
        RequiredField(typeof(Interactable), "onInteracted").SetValue(control, new UnityEvent<Player>());
        foreach (string field in new[] { "onConfirmed", "onClicked", "onLeft" })
            RequiredField(typeof(Interactable), field).SetValue(control, new UnityEvent());
    }

    internal static Dictionary<Transform, Material[]> MaturePlantMaterials(Transform source)
    {
        var materials = new Dictionary<Transform, Material[]>();
        foreach (PlantSpot plant in source.GetComponentsInChildren<PlantSpot>(true))
        {
            var renderer = (MeshRenderer)RequiredField(typeof(PlantSpot), "plantMeshRenderer").GetValue(plant);
            var mature = (Material[])RequiredField(typeof(PlantSpot), "stage2Materials").GetValue(plant);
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
            RequiredField(typeof(SaveObject<FurnitureData>), "id").SetValue(furniture, 0u);
            RequiredField(typeof(Furniture), "cachedParentRoom").SetValue(furniture, room);
            furniture.Data = new FurnitureData(1, room == null ? 0 : room.Data.ID);
            AuthoredFurniture.Add(furniture, clone);
        }
        PreparePowerAndSwitches(clone, source, original);
        foreach (TrashCan trash in clone.GetComponentsInChildren<TrashCan>(true))
        {
            RequiredField(typeof(SaveObject<IntegerData>), "id").SetValue(trash, 0u);
            trash.Data = new IntegerData(1);
        }
        foreach (VendingMachine vending in clone.GetComponentsInChildren<VendingMachine>(true))
        {
            RequiredField(typeof(SaveObject<StorageData>), "id").SetValue(vending, 0u);
            vending.Data = new StorageData(1) { value = 100 };
        }
        foreach (PlantSpot plant in clone.GetComponentsInChildren<PlantSpot>(true))
        {
            RequiredField(typeof(SaveObject<PlantSpotData>), "id").SetValue(plant, 0u);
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
            RequiredField(typeof(SaveObject<PositionData>), "id").SetValue(elevator, 0u);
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
        RequiredField(typeof(SaveObject<StorageData>), "id").SetValue(canister, 0u);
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
            RequiredField(typeof(Powerable), "id").SetValue(prop, 0u);
            RequiredField(typeof(Powerable), "endlessPowered").SetValue(prop, true);
            bool enabled = true;
            if (prop is LightSource && fixture < originalFixtures.Length)
                enabled = originalFixtures[fixture++].EndlessPowered;
            prop.Data = new PowerableData(1) { powered = true, connected = enabled, enabled = enabled };
        }
        Furnace? furnace = clone.GetComponentInChildren<Furnace>(true);
        foreach (Switch toggle in clone.GetComponentsInChildren<Switch>(true))
        {
            RequiredField(typeof(SaveObject<StateData>), "id").SetValue(toggle, 0u);
            Switch? stock = original && source != null ? source.GetComponentInChildren<Switch>(true) : null;
            toggle.Data = new StateData(1) { active = stock == null || stock.Data == null || stock.Data.active };
            RequiredField(typeof(Switch), "onEnabled").SetValue(toggle, new UnityEvent());
            RequiredField(typeof(Switch), "onDisabled").SetValue(toggle, new UnityEvent());
            RequiredField(typeof(Switch), "onStateChanged").SetValue(toggle, new UnityEvent<bool>());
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
            RequiredField(typeof(SaveObject<GrabbableData>), "id").SetValue(grabbable, 0u);
            RequiredField(typeof(Grabbable), "cachedParentRoom").SetValue(grabbable, room);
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
            RequiredField(typeof(SaveObject<ByteData>), "id").SetValue(pack, 0u);
            var contents = (GameObject[])RequiredField(typeof(SeedPack), "contents").GetValue(pack);
            pack.Data = new ByteData(1u) { value = (byte)contents.Length };
        }
        foreach (LootBox lootBox in clone.GetComponentsInChildren<LootBox>(true))
        {
            RequiredField(typeof(SaveObject<StateData>), "id").SetValue(lootBox, 0u);
            lootBox.Data = new StateData(1u) { active = true };
        }
        foreach (ChipStand stand in clone.GetComponentsInChildren<ChipStand>(true))
        {
            RequiredField(typeof(SaveObject<ArrayInventoryData>), "id").SetValue(stand, 0u);
            stand.Data = new ArrayInventoryData(1u, 6);
            if (RequiredField(typeof(ChipStand), "chips").GetValue(stand) is MeshRenderer[] chips)
                foreach (MeshRenderer renderer in chips)
                    if (renderer != null) renderer.enabled = false;
        }
        foreach (Consumable consumable in clone.GetComponentsInChildren<Consumable>(true))
        {
            RequiredField(typeof(SaveObject<ByteData>), "id").SetValue(consumable, 0u);
            byte uses = RequiredField(typeof(Consumable), "stockCountMaterials").GetValue(consumable) is Material[] mats && mats.Length > 0
                ? (byte)(mats.Length - 1) : (byte)1;
            consumable.Data = new ByteData(1u) { value = uses };
        }
        foreach (Food food in clone.GetComponentsInChildren<Food>(true))
        {
            RequiredField(typeof(SaveObject<FoodData>), "id").SetValue(food, 0u);
            // Zero starts the stock item as empty packaging.
            byte usages = (byte)InitialFoodUsages(food);
            int spoil = RequiredField(typeof(Food), "initialSpoilTime").GetValue(food) is int time ? time : 0;
            food.Data = new FoodData(1u) { usages = usages, spoilTime = spoil };
        }
        foreach (Cleanable cleanable in clone.GetComponentsInChildren<Cleanable>(true))
        {
            RequiredField(typeof(SaveObject<ByteData>), "id").SetValue(cleanable, 0u);
            bool initiallyDirty = !original || (bool)RequiredField(typeof(Cleanable), "initiallyDirty").GetValue(cleanable);
            cleanable.Data = new ByteData(1u) { value = initiallyDirty ? (byte)100 : (byte)0 };
        }
    }

    private static void PrepareProductionAndChipSupplies(GameObject clone)
    {
        foreach (Drill drill in clone.GetComponentsInChildren<Drill>(true))
        {
            RequiredField(typeof(SaveObject<StorageData>), "id").SetValue(drill, 0u);
            drill.Data = new StorageData(1u);
        }
        foreach (SolarController solar in clone.GetComponentsInChildren<SolarController>(true))
        {
            RequiredField(typeof(SaveObject<StorageData>), "id").SetValue(solar, 0u);
            // Detach from the stock SolarStation panel pivot so rotating our controller never moves stock scenery.
            GameObject pivot = StationAssembly.Child(solar.transform, "SolarPivot");
            RequiredField(typeof(SolarController), "anchor").SetValue(solar, pivot.transform);
            solar.Data = new StorageData(1u) { value = 25, capacity = 45 };
        }
        foreach (ResourceManufacturer manufacturer in clone.GetComponentsInChildren<ResourceManufacturer>(true))
        {
            RequiredField(typeof(SaveObject<ManufacturerData>), "id").SetValue(manufacturer, 0u);
            // Oxygen manufacturers start empty so their output depends on planted crops.
            byte cells = manufacturer.name.Contains("Oxygen", System.StringComparison.OrdinalIgnoreCase) ? (byte)0 : (byte)2;
            manufacturer.Data = new ManufacturerData(1u) { chargedCells = cells };
        }
        foreach (ChipDispenser dispenser in clone.GetComponentsInChildren<ChipDispenser>(true))
        {
            RequiredField(typeof(SaveObject<ChipDispenserData>), "id").SetValue(dispenser, 0u);
            // Leave availableSequences empty so custom dispensers never touch campaign story sequences,
            // while keeping the WorldSpace display, buttons, and chip return slot active and safe.
            dispenser.Data = new ChipDispenserData(1u) { selectedSequenceID = byte.MaxValue, remainingChips = 5 };
        }
    }

    internal static void PrepareFurnace(Furnace furnace, ResourceManufacturer manufacturer) =>
        RequiredField(typeof(Furnace), "cellManufacturer").SetValue(furnace, manufacturer);

    internal static void SetSolarControllerLabel(SolarController controller, int number)
    {
        Transform? label = controller.transform.Find("DisplayCanvas/Display/IDCell/IncreaseLabel");
        if (label == null) return;
        foreach (Component comp in label.GetComponents<Component>())
        {
            if (comp == null) continue;
            PropertyInfo? textProp = comp.GetType().GetProperty("text", BindingFlags.Public | BindingFlags.Instance);
            if (textProp != null && textProp.PropertyType == typeof(string) && textProp.CanWrite)
            {
                textProp.SetValue(comp, $"#{number:D2}");
                return;
            }
        }
    }
}
