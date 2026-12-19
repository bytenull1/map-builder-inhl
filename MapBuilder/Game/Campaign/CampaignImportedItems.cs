using System;
using System.Collections.Generic;
using System.IO;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

/// <summary>Maps authored placements to the native loose item records for one campaign station.</summary>
internal sealed class CampaignImportedItems(GameManager game, SaveData save, CampaignPlacementRecord placement, Transform layout,
    HashSet<uint> ids)
{
    private readonly Dictionary<Guid, uint> slots = new(placement.LooseItems);
    private readonly List<SaveObjectData> created = [];
    private readonly List<Grabbable> instances = [];
    private readonly List<ResourceContainer> canisters = [];
    private Room? exterior;

    internal void RestoreExterior()
    {
        // Another item can still use this room even if the model that originally created it is unavailable.
        if (placement.LooseItemExteriorId.HasValue) ExteriorRoom();
    }

    internal bool Prepare(StationModule module, StockAsset asset, ref Room? room, out GrabbableData? data)
    {
        if (slots.TryGetValue(module.Id, out uint id))
        {
            if (id < 1000000 || !ids.Add(id) || game.FindObjectByID(id) != null)
                throw new InvalidDataException($"Imported item {module.Id} conflicts with campaign object ID {id}.");
            SaveObjectData existing = save.GetObjectData(id);
            if (existing == null || existing is GrabbableData { isDestroyed: true })
            {
                data = null;
                return false;
            }
            data = existing as GrabbableData;
            if (data == null || !string.Equals(data.PrefabName, module.AssetId, StringComparison.Ordinal))
                throw new InvalidDataException($"Campaign item {id} does not match asset '{module.AssetId}'.");
        }
        else
        {
            id = save.NextFreeID;
            ids.Add(id);
            bool indoor = room != null;
            data = StationAssembly.InitialItemData(id, room != null ? room : ExteriorRoom(), module, indoor, asset);
            created.Add(data);
            slots[module.Id] = id;
        }
        if (room == null) room = ExteriorRoom();
        return true;
    }

    private Room ExteriorRoom()
    {
        if (exterior != null) return exterior;
        uint id = placement.LooseItemExteriorId ?? save.NextFreeID;
        if (id < 1000000 || !ids.Add(id) || game.FindObjectByID(id) != null || save.GetObjectData(id) != null)
            throw new InvalidDataException($"Exterior item room conflicts with campaign object ID {id}.");
        exterior = StationAssembly.CreateRoom(layout, "Exterior items", default, id, []);
        return exterior;
    }

    internal void Add(Grabbable item, bool stockCanister)
    {
        instances.Add(item);
        if (!stockCanister) return;

        ResourceContainer canister = item.GetComponent<ResourceContainer>();
        uint attached = item.Data.attachedObjectID;
        if (attached == 0)
        {
            attached = save.NextFreeID;
            ids.Add(attached);
            item.Data.attachedObjectID = attached;
            canister.Data = new StorageData(attached) { value = canister.Capacity };
            created.Add(canister.Data);
        }
        else
        {
            if (attached < 1000000 || !ids.Add(attached) || save.GetObjectData(attached) is not StorageData resource)
                throw new InvalidDataException($"Canister {item.Data.ID} has invalid resource data {attached}.");
            canister.Data = resource;
        }
        canisters.Add(canister);
    }

    internal void Commit(List<Grabbable>? restoredItems)
    {
        if (exterior != null)
        {
            StationComponentBindings.RegisterTransient(exterior);
            placement.LooseItemExteriorId = exterior.EditorID;
        }
        foreach (Grabbable item in instances) StationComponentBindings.RegisterTransient(item);
        foreach (ResourceContainer canister in canisters) StationComponentBindings.RegisterTransient(canister);
        foreach (SaveObjectData data in created) save.SaveObjectData(data);
        if (slots.Count > 0)
        {
            placement.LooseItems.Clear();
            foreach (KeyValuePair<Guid, uint> slot in slots)
                placement.LooseItems[slot.Key] = slot.Value;
        }
        restoredItems?.AddRange(instances);
    }
}
