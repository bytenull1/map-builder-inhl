using System.Collections.Generic;
using System.Linq;
using Space.Data;
using UnityEngine;
using UnityEngine.Events;

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class StationComponentBindings
{
    internal static void PrepareRoom(Room room, GameObject content, InstantItemDetector detector, Bounds bounds, uint id,
        IReadOnlyList<Bounds>? detectionBoxes)
    {
        RequiredField(typeof(Room), "content").SetValue(room, content);
        RequiredField(typeof(Room), "detector").SetValue(room, detector);
        List<DetectionBox> boxes = detectionBoxes == null ? [new(bounds.size, bounds.center)] :
            detectionBoxes.Select(box => new DetectionBox(box.size, box.center)).ToList();
        RequiredField(typeof(InstantItemDetector), "detectionBoxes").SetValue(detector, boxes);
        room.Data = new RoomData(id) { enabled = true, contentEnabled = true };
    }

    /// <summary>
    /// Reset the inactive clone to the stock closed pose and replace its events so they can
    /// be wired to the test gate and rooms before activation.
    /// </summary>
    internal static void PrepareGate(Gate stock, Gate gate, uint id)
    {
        foreach (var anchor in GateAnchorPositions(stock, clone: gate)) anchor.Key.localPosition = anchor.Value;

        RequiredField(typeof(Powerable), "id").SetValue(gate, 0u);
        RequiredField(typeof(Powerable), "endlessPowered").SetValue(gate, true);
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
            RequiredField(typeof(AntiCrasher), "onCollision").SetValue(antiCrasher, collision);
            RequiredField(typeof(AntiCrasher), "gate").SetValue(antiCrasher, gate);
            antiCrasher.gameObject.SetActive(true);
        }
    }

    internal static Dictionary<Transform, Vector3> GateAnchorPositions(Gate stock, bool open = false, Gate? clone = null)
    {
        var anchors = (Transform[])RequiredField(typeof(Gate), "gateAnchors").GetValue(clone == null ? stock : clone);
        var start = (Vector2)RequiredField(typeof(Gate), "startPos").GetValue(stock);
        if (open)
        {
            float travel = (float)RequiredField(typeof(Gate), "openedWidth").GetValue(stock);
            start += Vector2.one * travel;
        }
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
        var sound = RequiredField(typeof(RoomAmbience), "ambienceSound");
        var reverb = RequiredField(typeof(RoomAmbience), "reverbType");
        foreach (RoomAmbience stock in source.GetComponents<RoomAmbience>())
        {
            var copy = room.gameObject.AddComponent<RoomAmbience>();
            sound.SetValue(copy, sound.GetValue(stock));
            reverb.SetValue(copy, reverb.GetValue(stock));
            copy.active = stock.active;
            copy.enabled = stock.enabled;
        }
    }

    internal static (Room Back, Room Front) OriginalDoorRooms(EntryDetector detector) =>
        ((Room)RequiredField(typeof(EntryDetector), "innerRoom").GetValue(detector),
         (Room)RequiredField(typeof(EntryDetector), "outerRoom").GetValue(detector));

    internal static void PrepareEntryDetector(EntryDetector detector, Gate gate, Room back, Room front)
    {
        RequiredField(typeof(EntryDetector), "door").SetValue(detector, gate);
        RequiredField(typeof(EntryDetector), "innerRoom").SetValue(detector, back);
        RequiredField(typeof(EntryDetector), "outerRoom").SetValue(detector, front);
        RequiredField(typeof(EntryDetector), "optimize").SetValue(detector, true);
        RequiredField(typeof(PlayerDetector), "helmetRequired").SetValue(detector, false);
    }

    /// <summary>
    /// Assign the transient lookup ID after <c>Awake</c>. Stock initialization accepts pre-seeded data
    /// while the ID is zero, so it never loads or allocates data from the campaign save.
    /// </summary>
    internal static void RegisterTransient<T>(SaveObject<T> item) where T : SaveObjectData =>
        RequiredField(typeof(SaveObject<T>), "id").SetValue(item, item.Data.ID);
}
