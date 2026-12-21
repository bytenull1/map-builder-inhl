using System;
using System.Collections.Generic;
using System.IO;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

internal static class StockPickupBindings
{
    internal static void PrepareRadio(Radio stock)
    {
        GameObject clone = stock.gameObject;
        var preview = clone.AddComponent<PlaytestRadio>();
        preview.Bind(stock.radioInstanceEvent, stock.volumeDelta,
            stock.autoplayLight, stock.shuffleLight, stock.replayLight);

        int controls = 0;
        foreach (Space.Button button in clone.GetComponentsInChildren<Space.Button>(true))
        {
            for (int index = 0; index < button.OnInteracted.GetPersistentEventCount(); index++)
            {
                if (button.OnInteracted.GetPersistentTarget(index) != stock) continue;
                string method = button.OnInteracted.GetPersistentMethodName(index);
                Action action = preview.Control(method) ??
                    throw new InvalidDataException($"Desk radio control '{method}' is unavailable in Playtest.");
                StationPropBindings.ClearControlEvents(button);
                button.OnInteracted.AddListener(_ => action());
                controls++;
                break;
            }
        }
        if (controls != 8) throw new InvalidDataException($"'{clone.name}' expected eight stock radio buttons, found {controls}.");

        // Copy native pickup tuning from the inactive clone, including references to its own colliders.
        var pickup = clone.AddComponent<Grabbable>();
        CopyGrabbableSettings(stock, pickup);
        // The original Radio registers with the shared campaign station in Awake.
        UnityEngine.Object.DestroyImmediate(stock);
    }

    private static void CopyGrabbableSettings(Grabbable source, Grabbable target)
    {
        target.previewSprite = source.previewSprite;
        target.price = source.price;
        target.volume = source.volume;
        target.signature = source.signature;
        target.canStore = source.canStore;
        target.canTrash = source.canTrash;
        target.canSell = source.canSell;
        target.rotatesWithHolder = source.rotatesWithHolder;
        target.freezeOnGrab = source.freezeOnGrab;
        target.initiallyDisabled = source.initiallyDisabled;
        target.holder = source.holder;
        target.followSpeed = source.followSpeed;
        target.maxDistanceBeforeSnap = source.maxDistanceBeforeSnap;
        target.minScrollDistance = source.minScrollDistance;
        target.impactEvent = source.impactEvent;
        target.staticCollider = source.staticCollider;
        target.playerDetector = source.playerDetector;
        target.itemsDetector = source.itemsDetector;
        target.cachedParentRoom = source.cachedParentRoom;
    }

    internal static void Prepare(GameObject clone)
    {
        if (!clone.TryGetComponent(out Grabbable _))
            throw new InvalidDataException($"Stock pickup '{clone.name}' is missing its root Grabbable.");

        StationPropPresentationBindings.DisconnectOriginalSceneEvents(clone);
        if (clone.TryGetComponent(out Chip chip))
        {
            // Catalog chips have no assigned quest. The stand can still accept and eject them.
            Seed(chip, new ChipData(1u));
        }
        if (clone.TryGetComponent(out Notepad notepad))
            Seed(notepad, new StringData(1u) { value = SceneLoader.Instance.GetTranslatedText(notepad.inputField.text) });
        if (clone.TryGetComponent(out ListInventory list)) Seed(list, new ListInventoryData(1u));
        if (clone.TryGetComponent(out ArrayInventory slots)) Seed(slots, new ArrayInventoryData(1u, (byte)slots.SlotsCount));
        if (clone.TryGetComponent(out Container container)) Seed(container, new StateData(1u));
        if (clone.TryGetComponent(out OxygenCandle candle)) Seed(candle, new StateData(1u) { active = true });
        if (clone.TryGetComponent(out MassMemoryUnit memory)) Seed(memory, new StringData(1u));
    }

    private static void Seed<T>(SaveObject<T> item, T data) where T : SaveObjectData
    {
        item.id = 0u;
        item.Data = data;
    }

    internal static uint RegisterAttachment(Grabbable item, Func<uint> nextId) =>
        ConfigureAttachment(item, data =>
        {
            data.id = nextId();
            return data;
        });

    internal static uint ConfigureAttachment(Grabbable item, Func<SaveObjectData, SaveObjectData> resolve,
        List<Action>? deferredRegistrations = null)
    {
        return item.GetComponent<IAttachedSaveObject>() switch
        {
            SaveObject<StorageData> storage => Configure(storage),
            SaveObject<FoodData> food => Configure(food),
            SaveObject<ByteData> uses => Configure(uses),
            SaveObject<StateData> state => Configure(state),
            SaveObject<ChipData> chip => Configure(chip),
            SaveObject<StringData> text => Configure(text),
            SaveObject<ListInventoryData> list => Configure(list),
            SaveObject<ArrayInventoryData> slots => Configure(slots),
            null => 0u,
            _ when deferredRegistrations == null => 0u,
            _ => throw new InvalidDataException($"'{item.name}' has an unsupported pickup attachment.")
        };

        uint Configure<T>(SaveObject<T> attachment) where T : SaveObjectData
        {
            if (deferredRegistrations == null && (attachment.EditorID != 0 || attachment.Data == null))
                return attachment.EditorID;
            if (attachment.Data == null || resolve(attachment.Data) is not T data)
                throw new InvalidDataException($"'{item.name}' has invalid {typeof(T).Name} attachment data.");
            attachment.Data = data;
            if (deferredRegistrations == null) StationComponentBindings.RegisterTransient(attachment);
            else deferredRegistrations.Add(() => StationComponentBindings.RegisterTransient(attachment));
            return data.ID;
        }
    }
}
