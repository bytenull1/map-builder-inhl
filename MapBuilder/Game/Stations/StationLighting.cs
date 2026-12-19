using System;
using System.Collections.Generic;
using UnityEngine;
using static MapBuilder.StationAssembly;

namespace MapBuilder;

internal static class StationLighting
{
    internal static void AddRoomLight(Room room, Bounds bounds)
    {
        Light light = Child(room.ContentParent, "Room light").AddComponent<Light>();
        light.transform.localPosition = bounds.center + Vector3.up * (bounds.extents.y * 0.65f);
        light.type = LightType.Point;
        light.range = Mathf.Max(4f, bounds.extents.magnitude);
        light.intensity = 1.5f;
    }

    /// <summary>
    /// Connect each room's lights to the switches inside it, plus switches in other rooms that target it.
    /// A switch that targets another room no longer controls its own room. See docs/stock-assets.md.
    /// </summary>
    internal static void ConnectRoomLights(StationDraft draft, Dictionary<Guid, Room> rooms,
        IReadOnlyDictionary<Guid, GameObject> modules)
    {
        var remote = new Dictionary<Guid, List<Switch>>();
        var redirected = new HashSet<Switch>();
        foreach (StationModule module in draft.Modules.Values)
        {
            bool separate = StockCatalog.IsDevicePreview(module.AssetId) ||
                StationWiring.IsStandaloneControl(module.AssetId) || module.Wire is { Action: WiringAction.ToggleLight };
            Guid? target = module.ControlsRoomId;
            if ((!separate && (target is not { } roomId || roomId == module.RoomId || !rooms.ContainsKey(roomId))) ||
                !modules.TryGetValue(module.Id, out GameObject? instance) || instance == null) continue;
            foreach (Switch toggle in instance.GetComponentsInChildren<Switch>(true))
            {
                redirected.Add(toggle);
                if (!separate && target is { } room)
                {
                    if (!remote.TryGetValue(room, out List<Switch>? list)) remote.Add(room, list = []);
                    list.Add(toggle);
                }
            }
        }
        foreach (StationRoom room in draft.Rooms.Values)
        {
            ConnectRoomLights(rooms[room.Id], room.Bounds, redirected,
                remote.TryGetValue(room.Id, out List<Switch>? extra) ? extra : []);
        }
    }

    private static void ConnectRoomLights(Room room, Bounds bounds, HashSet<Switch> redirected, List<Switch> remote)
    {
        LightSource[] lights = room.ContentParent.GetComponentsInChildren<LightSource>(true);
        if (room.ContentParent.GetComponentInChildren<Light>(true) == null) AddRoomLight(room, bounds);
        ApplyRoomLightBudget(room, bounds);
        var switches = new List<Switch>(remote);
        foreach (Switch own in room.ContentParent.GetComponentsInChildren<Switch>(true))
        {
            if (!redirected.Contains(own)) switches.Add(own);
        }
        foreach (Switch toggle in switches)
        {
            if (toggle.GetComponentInParent<Furnace>(true) != null) continue;
            toggle.OnStateChanged.AddListener(enabled =>
            {
                bool lit = false;
                LightSource? first = null;
                foreach (LightSource light in lights)
                {
                    if (light == null) continue;
                    if (enabled && !light.Enabled) lit = true;
                    if (first == null) first = light;
                    light.Enabled = enabled;
                }
                if (lit && first != null) StationPropBindings.PlayLightSwitchSound(first);
            });
            foreach (LightSource light in lights) light.LinkSwitch(toggle);
        }
    }

    /// <summary>
    /// Keep all room fixtures emitting full light (matching stock station panel range/intensity) while capping
    /// shadow-casting punctual lights to 1-2 primary fixtures per room so URP's 2048 shadow atlas never overflows
    /// when adjacent rooms are active together. Runs before LightShadowSettings caches authored shadow modes.
    /// </summary>
    private static void ApplyRoomLightBudget(Room room, Bounds bounds)
    {
        float area = bounds.size.x * bounds.size.z;
        float span = Mathf.Max(bounds.size.x, bounds.size.z);
        float targetPanelRange = span >= 10f ? 8.0f : 7.2f;
        float targetPanelIntensity = area >= 60f ? 5.5f : 4.8f;

        Light[] allLights = room.ContentParent.GetComponentsInChildren<Light>(true);
        var shadowed = new List<Light>();
        foreach (Light light in allLights)
        {
            if (light == null || light.type == LightType.Directional) continue;
            // Prefabs/Powerables/LightPanel defaults to intensity 3 / range 5, whereas stock station rooms
            // configure primary LightPanels to range 7-8 / intensity 4.5-6 for atmospheric, even coverage.
            LightSource? source = light.GetComponentInParent<LightSource>(true);
            if (source != null && source.gameObject.name == "Square light panel")
            {
                if (light.range < targetPanelRange) light.range = targetPanelRange;
                if (light.intensity < targetPanelIntensity) light.intensity = targetPanelIntensity;
            }
            else if (source != null && source.gameObject.name == "Strip light fixture")
            {
                if (light.range < 5.5f) light.range = 5.5f;
                if (light.intensity < 1.8f) light.intensity = 1.8f;
            }
            if (light.shadows != LightShadows.None) shadowed.Add(light);
        }

        int maxShadowed = area >= 60f ? 2 : 1;
        if (shadowed.Count <= maxShadowed) return;

        Transform root = room.transform.parent != null ? room.transform.parent : room.transform;
        Vector3 center = bounds.center;
        bool alongX = bounds.size.x >= bounds.size.z;
        float Score(Light l)
        {
            Vector3 p = root.InverseTransformPoint(l.transform.position);
            float distSq = (p.x - center.x) * (p.x - center.x) + (p.z - center.z) * (p.z - center.z);
            // Prefer primary ceiling panels over strip fill lights.
            LightSource? src = l.GetComponentInParent<LightSource>(true);
            float penalty = src != null && src.gameObject.name == "Square light panel" ? 0f : 1000f;
            return distSq + penalty;
        }

        var keep = new HashSet<Light>();
        if (maxShadowed == 1)
        {
            Light best = shadowed[0];
            float bestScore = Score(best);
            for (int i = 1; i < shadowed.Count; i++)
            {
                float s = Score(shadowed[i]);
                if (s < bestScore)
                {
                    bestScore = s;
                    best = shadowed[i];
                }
            }
            keep.Add(best);
        }
        else
        {
            Light? negBest = null, posBest = null;
            float negScore = float.PositiveInfinity, posScore = float.PositiveInfinity;
            foreach (Light l in shadowed)
            {
                Vector3 p = root.InverseTransformPoint(l.transform.position);
                float axis = alongX ? p.x - center.x : p.z - center.z;
                float s = Score(l);
                if (axis < 0f)
                {
                    if (s < negScore) { negScore = s; negBest = l; }
                }
                else
                {
                    if (s < posScore) { posScore = s; posBest = l; }
                }
            }
            if (negBest != null) keep.Add(negBest);
            if (posBest != null) keep.Add(posBest);
            if (keep.Count < maxShadowed)
            {
                shadowed.Sort((a, b) => Score(a).CompareTo(Score(b)));
                foreach (Light l in shadowed)
                {
                    if (keep.Count >= maxShadowed) break;
                    keep.Add(l);
                }
            }
        }

        foreach (Light l in shadowed)
        {
            if (!keep.Contains(l)) l.shadows = LightShadows.None;
        }
    }

    /// <summary>
    /// Boost exterior lamp posts and tank-mounted strip fixtures outside rooms to stock-matched illumination
    /// while keeping exterior real-time shadows within budget so URP's shadow atlas never overflows alongside
    /// active interior rooms.
    /// </summary>
    internal static void ApplyExteriorLightBudget(Transform root)
    {
        int shadowedPosts = 0;
        foreach (Light light in root.GetComponentsInChildren<Light>(true))
        {
            if (light == null || light.type == LightType.Directional) continue;
            if (light.GetComponentInParent<Room>(true) != null) continue;
            LightSource? source = light.GetComponentInParent<LightSource>(true);
            if (source != null && source.gameObject.name == "Strip light fixture")
            {
                if (light.range < 6.5f) light.range = 6.5f;
                if (light.intensity < 2.0f) light.intensity = 2.0f;
                light.shadows = LightShadows.None;
            }
            else if (light.GetComponentInParent<Airlock>(true) != null)
            {
                light.shadows = LightShadows.None;
            }
            else if (HasNamedAncestor(light.transform, "Exterior lamp post"))
            {
                if (light.range < 8.5f) light.range = 8.5f;
                if (light.intensity < 3.5f) light.intensity = 3.5f;
                if (light.shadows != LightShadows.None)
                {
                    shadowedPosts++;
                    if (shadowedPosts > 1) light.shadows = LightShadows.None;
                }
            }
        }

        static bool HasNamedAncestor(Transform node, string name)
        {
            Transform? cur = node;
            while (cur != null)
            {
                if (cur.name == name) return true;
                cur = cur.parent;
            }
            return false;
        }
    }
}
