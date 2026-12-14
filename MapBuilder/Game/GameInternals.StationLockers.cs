using Newtonsoft.Json.Linq;
using UnityEngine;

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class StationLockerBindings
{
    internal static Suit? OriginalLockerSuit(EquipmentHolder holder)
    {
        if (holder.Item is Suit held && held != null) return held;
        Room room = holder.GetComponentInParent<Room>(true);
        var detector = (ItemDetector)RequiredField(typeof(EquipmentHolder), "itemDetector").GetValue(holder);
        if (room == null || detector == null) return null;
        // An unloaded holder has never received its trigger and Collider.bounds is empty.
        Collider shape = detector.GetComponent<Collider>();
        Bounds? slot = shape switch
        {
            BoxCollider box => new Bounds(box.center, box.size),
            MeshCollider mesh when mesh.sharedMesh != null => mesh.sharedMesh.bounds,
            _ => null
        };
        if (!slot.HasValue) return null;
        Bounds reach = slot.Value;
        // Stock suits start slightly outside the holder volume. Their mesh enters its trigger
        // when the room loads. Match the nearest authored suit to the hanger centre.
        reach.Expand(0.35f);
        Vector3 center = detector.transform.TransformPoint(slot.Value.center);
        Suit? nearest = null;
        float bestDistance = float.PositiveInfinity;
        foreach (Suit suit in room.ContentParent.GetComponentsInChildren<Suit>(true))
        {
            if (suit.Carried || !reach.Contains(detector.transform.InverseTransformPoint(suit.transform.position))) continue;
            float distance = (center - suit.transform.position).sqrMagnitude;
            if (distance >= bestDistance) continue;
            nearest = suit;
            bestDistance = distance;
        }
        return nearest;
    }

    internal static void PrepareLockerSuit(GameObject locker, StationModule record, Room? room,
        JObject? campaignContents)
    {
        string resource = record.Suit == LockerSuit.Pilot ? "Pilot_Suit" : "Space_Suit";
        GameObject prefab = Resources.Load<GameObject>("Prefabs/Items/" + resource);
        EquipmentHolder holder = locker.GetComponentInChildren<EquipmentHolder>(true);
        if (prefab == null || !prefab.TryGetComponent<Suit>(out _) || holder == null)
            throw new System.IO.InvalidDataException($"Locker {record.Id} cannot load its equipment holder or '{resource}'.");
        var detector = (ItemDetector)RequiredField(typeof(EquipmentHolder), "itemDetector").GetValue(holder);

        if (campaignContents != null)
        {
            if (room == null)
                throw new System.IO.InvalidDataException($"Assign stocked locker {record.Id} to a room before campaign placement.");
            string slot = record.Id.ToString("D");
            locker.AddComponent<LockerStarterSuit>().Initialize(() =>
            {
                if (holder.Item != null) return;
                Bounds slotBounds = detector.GetComponent<Collider>().bounds;
                Suit? stored;
                if (campaignContents.Value<uint?>(slot) is { } itemId)
                {
                    GameObject existing = GameManager.Instance.FindObjectByID(itemId);
                    if (existing == null || !existing.activeInHierarchy || !existing.TryGetComponent(out Suit restored) ||
                        restored.Carried || restored.Data.parentRoomID != room.EditorID ||
                        !slotBounds.Contains(restored.transform.position)) return;
                    stored = restored;
                }
                else
                {
                    stored = Object.Instantiate(prefab, slotBounds.center, locker.transform.rotation, room.ContentParent)
                        .GetComponent<Suit>();
                    campaignContents[slot] = stored.ID;
                }
                detector.OnItemDetected.Invoke(stored);
            }, waitForCampaign: true);
            return;
        }

        GameObject item = Object.Instantiate(prefab, locker.transform, false);
        item.name = prefab.name;
        StationPropBindings.PrepareStationProp(item, room, prefab.transform);
        locker.AddComponent<LockerStarterSuit>().Initialize(() => detector.OnItemDetected.Invoke(item.GetComponent<Suit>()));
    }

    private sealed class LockerStarterSuit : MonoBehaviour
    {
        private System.Action? stock;
        private bool waitForCampaign;

        internal void Initialize(System.Action fill, bool waitForCampaign = false) =>
            (stock, this.waitForCampaign) = (fill, waitForCampaign);

        private void Update()
        {
            // Native detectors subscribe in Awake. Campaign suits use normal saved item IDs.
            if (waitForCampaign && (SceneLoader.Instance == null || SceneLoader.Instance.initializationStage)) return;
            enabled = false;
            try { stock?.Invoke(); }
            finally { Destroy(this); }
        }
    }
}
