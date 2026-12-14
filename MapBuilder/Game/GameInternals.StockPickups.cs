using System;
using System.IO;
using System.Reflection;
using FMODUnity;
using Space.Data;
using TMPro;
using UnityEngine;
using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class StockPickupBindings
{
    internal static void PrepareRadio(Radio stock)
    {
        GameObject clone = stock.gameObject;
        var preview = clone.AddComponent<PlaytestRadio>();
        preview.Bind(Read<EventReference>("radioInstanceEvent"), Read<float>("volumeDelta"),
            Read<Space.PointLight>("autoplayLight"), Read<Space.PointLight>("shuffleLight"),
            Read<Space.PointLight>("replayLight"));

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
        foreach (FieldInfo field in typeof(Grabbable).GetFields(BindingFlags.Instance | BindingFlags.NonPublic |
                     BindingFlags.DeclaredOnly))
        {
            if (field.IsDefined(typeof(SerializeField), inherit: false)) field.SetValue(pickup, field.GetValue(stock));
        }
        // The original Radio registers with the shared campaign station in Awake.
        UnityEngine.Object.DestroyImmediate(stock);

        T Read<T>(string field) => (T)RequiredField(typeof(Radio), field).GetValue(stock);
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
        {
            var input = (TMP_InputField)RequiredField(typeof(Notepad), "inputField").GetValue(notepad);
            Seed(notepad, new StringData(1u) { value = SceneLoader.Instance.GetTranslatedText(input.text) });
        }
        if (clone.TryGetComponent(out ListInventory list)) Seed(list, new ListInventoryData(1u));
        if (clone.TryGetComponent(out ArrayInventory slots)) Seed(slots, new ArrayInventoryData(1u, (byte)slots.SlotsCount));
        if (clone.TryGetComponent(out Container container)) Seed(container, new StateData(1u));
        if (clone.TryGetComponent(out OxygenCandle candle)) Seed(candle, new StateData(1u) { active = true });
    }

    private static void Seed<T>(SaveObject<T> item, T data) where T : SaveObjectData
    {
        RequiredField(typeof(SaveObject<T>), "id").SetValue(item, 0u);
        item.Data = data;
    }

    internal static uint RegisterAttachment(Grabbable item, Func<uint> nextId)
    {
        return item.GetComponent<IAttachedSaveObject>() switch
        {
            SaveObject<StorageData> storage => Register(storage),
            SaveObject<FoodData> food => Register(food),
            SaveObject<ByteData> uses => Register(uses),
            SaveObject<StateData> state => Register(state),
            SaveObject<ChipData> chip => Register(chip),
            SaveObject<StringData> text => Register(text),
            SaveObject<ListInventoryData> list => Register(list),
            SaveObject<ArrayInventoryData> slots => Register(slots),
            _ => 0u
        };

        uint Register<T>(SaveObject<T> attachment) where T : SaveObjectData
        {
            if (attachment.EditorID != 0 || attachment.Data == null) return attachment.EditorID;
            // These records are freshly seeded on the clone. Give the record and component the same test ID.
            uint id = nextId();
            RequiredField(typeof(SaveObjectData), "id").SetValue(attachment.Data, id);
            StationComponentBindings.RegisterTransient(attachment);
            return id;
        }
    }
}
