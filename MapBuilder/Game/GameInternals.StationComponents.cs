using System.Collections.Generic;
using System.Linq;
using Space.Data;
using UnityEngine;
using UnityEngine.Events;

namespace MapBuilder;

internal static class StationComponentBindings
{
    internal static void PrepareRoom(Room room, GameObject content, InstantItemDetector detector, Bounds bounds, uint id,
        IReadOnlyList<Bounds>? detectionBoxes)
    {
        room.content = content;
        room.detector = detector;
        List<DetectionBox> boxes = detectionBoxes == null ? [new(bounds.size, bounds.center)] :
            detectionBoxes.Select(box => new DetectionBox(box.size, box.center)).ToList();
        detector.detectionBoxes = boxes;
        room.Data = new RoomData(id) { enabled = true, contentEnabled = true };
        // Stock station rooms sit outside their SpaceStation, so Room.OwnerRoot resolves null and
        // SharesOwnerWith lets furniture move between a docked station and the ship. Placed stations
        // nest rooms under CampaignStation; keep the stock null owner instead of that station transform.
        room.ownerRoot = null;
        room.ownerResolved = true;
    }

    /// <summary>
    /// Reset the inactive clone to the stock closed pose and replace its events so they can
    /// be wired to the test gate and rooms before activation.
    /// </summary>
    internal static void PrepareGate(Gate stock, Gate gate, uint id)
    {
        foreach (var anchor in GateAnchorPositions(stock, clone: gate)) anchor.Key.localPosition = anchor.Value;

        gate.id = 0u;
        gate.endlessPowered = true;
        gate.Data = new PowerableData(id) { powered = true, connected = true, enabled = true };
        gate.OnOpened = new UnityEvent();
        gate.OnClosed = new UnityEvent();
        gate.OnLocked = new UnityEvent();
        gate.OnUnlocked = new UnityEvent();
        gate.OnCloseFail = new UnityEvent();
        gate.OnEnabled = new UnityEvent();
        gate.OnDisabled = new UnityEvent();
        gate.OnPowered = new UnityEvent();
        gate.OnUnpowered = new UnityEvent();
        foreach (var antiCrasher in gate.GetComponentsInChildren<AntiCrasher>(true))
        {
            var collision = new UnityEvent();
            collision.AddListener(gate.FailClose);
            antiCrasher.onCollision = collision;
            antiCrasher.gate = gate;
            antiCrasher.gameObject.SetActive(true);
        }
    }

    internal static Dictionary<Transform, Vector3> GateAnchorPositions(Gate stock, bool open = false, Gate? clone = null)
    {
        Transform[] anchors = (clone == null ? stock : clone).gateAnchors;
        Vector2 start = stock.startPos;
        if (open)
            start += Vector2.one * stock.openedWidth;
        var positions = new Dictionary<Transform, Vector3>(anchors.Length);
        for (int index = 0; index < anchors.Length; index++)
        {
            Transform anchor = anchors[index];
            if (anchor == null) continue;
            Vector3 position = anchor.localPosition;
            if (index < 2) position.x = index == 0 ? start.x : -start.x;
            else position.y = index == 2 ? start.y : -start.y;
            if (open) position.z = 0f;
            positions[anchor] = position;
        }
        return positions;
    }

    internal static void CopyOriginalAmbience(Transform source, Room room)
    {
        foreach (RoomAmbience stock in source.GetComponents<RoomAmbience>())
        {
            var copy = room.gameObject.AddComponent<RoomAmbience>();
            copy.ambienceSound = stock.ambienceSound;
            copy.reverbType = stock.reverbType;
            copy.active = stock.active;
            copy.enabled = stock.enabled;
        }
    }

    internal static (Room Back, Room Front) OriginalDoorRooms(EntryDetector detector) =>
        (detector.innerRoom, detector.outerRoom);

    internal static void PrepareEntryDetector(EntryDetector detector, Gate gate, Room back, Room front)
    {
        detector.door = gate;
        detector.innerRoom = back;
        detector.outerRoom = front;
        detector.optimize = true;
        detector.helmetRequired = false;
    }

    /// <summary>
    /// Assign the transient lookup ID after <c>Awake</c>. Stock initialization accepts pre-seeded data
    /// while the ID is zero, so it never loads or allocates data from the campaign save.
    /// </summary>
    internal static void RegisterTransient<T>(SaveObject<T> item) where T : SaveObjectData =>
        item.id = item.Data.ID;
}
