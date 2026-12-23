using System;
using System.Collections.Generic;
using System.IO;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

/// <summary>Maps authored placements to the native loose item records for one campaign station.</summary>
internal sealed class CampaignStationItems(GameManager game, SaveData save, CampaignPlacementRecord placement, Transform layout,
    HashSet<uint> ids, CampaignSceneIds? sceneIds = null)
{
    private readonly Dictionary<Guid, uint> slots = new(placement.LooseItems);
    private readonly List<SaveObjectData> created = [];
    private readonly List<Grabbable> instances = [];
    private readonly List<Action> registerAttachments = [];
    private Room? exterior;

    private bool HasSceneId(uint id) => sceneIds != null ? sceneIds.Contains(id) : game.FindObjectByID(id) != null;

    internal void RestoreExterior()
    {
        // Another item can still use this room even if the model that originally created it is unavailable.
        if (placement.LooseItemExteriorId.HasValue) ExteriorRoom();
    }

    internal bool Prepare(StationModule module, StockAsset asset, ref Room? room, out GrabbableData? data)
    {
        if (slots.TryGetValue(module.Id, out uint id))
        {
            if (id < 1000000 || !ids.Add(id) || HasSceneId(id))
                throw new InvalidDataException($"Station item {module.Id} conflicts with campaign object ID {id}.");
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
            data.appliedGravity = !asset.StockCanister && asset.PlaytestPickup != StockPickup.None;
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
        if (id < 1000000 || !ids.Add(id) || HasSceneId(id) || save.GetObjectData(id) != null)
            throw new InvalidDataException($"Exterior item room conflicts with campaign object ID {id}.");
        exterior = StationAssembly.CreateRoom(layout, "Exterior items", default, id, []);
        return exterior;
    }

    internal void Add(Grabbable item, StockAsset asset)
    {
        instances.Add(item);
        if (!asset.StockCanister && asset.PlaytestPickup != StockPickup.Native) return;

        uint savedId = item.Data.attachedObjectID;
        uint attached = StockPickupBindings.ConfigureAttachment(item, Resolve, registerAttachments);
        if (savedId != 0 && attached == 0)
            throw new InvalidDataException($"Station item {item.Data.ID} is missing its saved attachment {savedId}.");
        if (attached != savedId) registerAttachments.Add(() => item.Data.attachedObjectID = attached);

        SaveObjectData Resolve(SaveObjectData initial)
        {
            if (savedId != 0)
            {
                if (savedId < 1000000 || !ids.Add(savedId) || save.GetObjectData(savedId) is not { } saved)
                    throw new InvalidDataException($"Station item {item.Data.ID} has invalid attachment ID {savedId}.");
                return saved;
            }

            initial.id = save.NextFreeID;
            ids.Add(initial.ID);
            created.Add(initial);
            return initial;
        }
    }

    internal void Commit(List<Grabbable>? restoredItems)
    {
        if (exterior != null)
        {
            StationComponentBindings.RegisterTransient(exterior);
            CampaignGameBindings.CacheSceneObject(game, exterior);
            sceneIds?.Add(exterior.EditorID);
            placement.LooseItemExteriorId = exterior.EditorID;
        }
        foreach (Grabbable item in instances) CampaignSaveBindings.RegisterCampaignItem(game, save, item, sceneIds);
        foreach (Action register in registerAttachments) register();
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
