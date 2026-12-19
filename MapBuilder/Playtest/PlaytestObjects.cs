using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class PlaytestObjects
{
    private readonly Dictionary<uint, GameObject> registered = [];
    private readonly HashSet<Grabbable> testItems = [];
    private readonly HashSet<uint> campaignIds = [];
    private uint nextId = uint.MaxValue;

    internal PlaytestObjects(Scene gameScene)
    {
        // A miss in the stock lookup walks the entire campaign hierarchy. Index the same
        // scene once, including inactive objects, before any test objects can request IDs.
        var savables = new List<ISavable>();
        foreach (GameObject gameRoot in gameScene.GetRootGameObjects())
        {
            gameRoot.GetComponentsInChildren(true, savables);
            foreach (ISavable item in savables) campaignIds.Add(item.EditorID);
        }
        foreach (var item in SceneLoader.Instance.SaveData.objectsData)
            if (item != null) campaignIds.Add(item.ID);
    }

    internal void Register(GameObject root, PlaytestStationAssembly.Layout layout)
    {
        foreach (Room room in layout.Rooms.Values) RegisterRoom(room);
        if (layout.SpaceRoom != null) RegisterRoom(layout.SpaceRoom);
        if (layout.ApproachRoom != null) RegisterRoom(layout.ApproachRoom);
        var exterior = layout.ExteriorItems;
        if (exterior != null)
        {
            StationComponentBindings.RegisterTransient(exterior);
            registered.Add(exterior.EditorID, exterior.gameObject);
        }
        foreach (Gate gate in layout.Gates)
        {
            StationComponentBindings.RegisterTransient(gate);
            registered.Add(gate.EditorID, gate.gameObject);
        }
        foreach (Grabbable item in root.GetComponentsInChildren<Grabbable>(true))
        {
            testItems.Add(item);
            if (item.EditorID != 0 || item.Data == null) continue;
            uint gid = TestId();
            var copy = new Space.Data.GrabbableData(gid, item.Data.parentRoomID, item.Data.PrefabName)
            {
                isActive = item.Data.isActive,
                useGravity = item.Data.useGravity,
                appliedGravity = item.Data.appliedGravity,
                attachedObjectID = StockPickupBindings.RegisterAttachment(item, TestId)
            };
            copy.GameObjectData.Position = item.Data.GameObjectData.Position;
            copy.GameObjectData.Rotation = item.Data.GameObjectData.Rotation;
            item.Data = copy;
            StationComponentBindings.RegisterTransient(item);
            registered.Add(gid, item.gameObject);
        }
    }

    internal uint TestId()
    {
        while (campaignIds.Contains(nextId)) nextId--;
        return nextId--;
    }

    private void RegisterRoom(Room room)
    {
        Environment atmosphere = room.GetComponent<Environment>();
        StationComponentBindings.RegisterTransient(room);
        StationComponentBindings.RegisterTransient(atmosphere);
        registered.Add(room.EditorID, room.gameObject);
        registered.Add(atmosphere.EditorID, atmosphere.gameObject);
    }

    internal GameObject? FindObject(uint id)
    {
        if (!registered.TryGetValue(id, out var item)) return null;
        if (item != null) return item;
        registered.Remove(id);
        return null;
    }

    internal bool Tracks(Grabbable item) => testItems.Contains(item);
    internal void Track(Grabbable item) => testItems.Add(item);

    internal void RemoveEscapedItems(Scene scene)
    {
        foreach (Grabbable item in testItems)
        {
            if (item == null || item.gameObject.scene == scene) continue;
            item.gameObject.SetActive(false);
            Object.Destroy(item.gameObject);
        }
    }
}
