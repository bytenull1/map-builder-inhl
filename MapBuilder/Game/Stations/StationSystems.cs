using System;
using System.Collections.Generic;
using System.Linq;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

internal static class StationSystems
{
    internal static void WireStationSystems(Transform root, bool isPlaytest)
    {
        SolarController[] controllers = root.GetComponentsInChildren<SolarController>(true);
        (int Current, int Target)[] presets = [(25, 45), (-45, -30), (40, 60), (-65, -45)];
        for (int i = 0; i < controllers.Length; i++)
        {
            SolarController controller = controllers[i];
            StationPropBindings.SetSolarControllerLabel(controller, i + 1);
            var (current, target) = presets[i % presets.Length];
            controller.Data = new StorageData(1u) { value = current, capacity = target };
        }

        ResourceManufacturer[] manufacturers = root.GetComponentsInChildren<ResourceManufacturer>(true);
        PlantSpot[] plants = root.GetComponentsInChildren<PlantSpot>(true);
        Drill[] drills = root.GetComponentsInChildren<Drill>(true);
        var energyManufacturers = new List<ResourceManufacturer>();
        var oxygenManufacturers = new List<ResourceManufacturer>();
        ResourceManufacturer? fuelManufacturer = null;
        foreach (ResourceManufacturer manufacturer in manufacturers)
        {
            string label = manufacturer.gameObject.name;
            if (label.Contains("Fuel", StringComparison.OrdinalIgnoreCase))
            {
                if (fuelManufacturer == null) fuelManufacturer = manufacturer;
            }
            else if (label.Contains("Oxygen", StringComparison.OrdinalIgnoreCase))
            {
                oxygenManufacturers.Add(manufacturer);
            }
            else
            {
                energyManufacturers.Add(manufacturer);
            }
        }

        if (fuelManufacturer != null)
        {
            foreach (Furnace furnace in root.GetComponentsInChildren<Furnace>(true))
                StationPropBindings.PrepareFurnace(furnace, fuelManufacturer);
        }

        // Pair opposite-facing double safety railing gates so both leaves swing symmetrically to the same side.
        Door[] fenceGates = root.GetComponentsInChildren<Door>(true)
            .Where(door => door.gameObject.name.Contains("Safety railing gate", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var paired = new HashSet<Door>();
        for (int i = 0; i < fenceGates.Length; i++)
        {
            Door a = fenceGates[i];
            if (paired.Contains(a)) continue;
            for (int j = i + 1; j < fenceGates.Length; j++)
            {
                Door b = fenceGates[j];
                if (paired.Contains(b)) continue;
                if (Vector3.Dot(a.transform.forward, b.transform.forward) > -0.9f) continue;
                Vector3 delta = b.transform.position - a.transform.position;
                if (Mathf.Abs(delta.y) > 0.25f) continue;
                float along = Mathf.Abs(Vector3.Dot(delta, a.transform.forward));
                float across = Vector3.Cross(delta, a.transform.forward).magnitude;
                if (along < 2.0f || along > 2.7f || across > 0.25f) continue;
                // Invert whichever leaf's default +90° swing (-right) points inward toward the station center,
                // so both leaves swing symmetrically outward into the exterior pad regardless of iteration order.
                Vector3 midLocal = root.InverseTransformPoint((a.transform.position + b.transform.position) * 0.5f);
                Vector3 aSwing = root.InverseTransformDirection(-a.transform.right);
                Vector3 bSwing = root.InverseTransformDirection(-b.transform.right);
                Door toInvert = Vector3.Dot(aSwing, midLocal) < Vector3.Dot(bSwing, midLocal) ? a : b;
                StationTraversalBindings.InvertDoorSwing(toInvert);
                paired.Add(a);
                paired.Add(b);
                break;
            }
        }

        if (controllers.Length > 0 || energyManufacturers.Count > 0 || oxygenManufacturers.Count > 0 ||
            drills.Length > 0 || isPlaytest && plants.Length > 0)
        {
            StationProductionController production = root.gameObject.AddComponent<StationProductionController>();
            production.Configure(controllers, energyManufacturers.ToArray(), oxygenManufacturers.ToArray(),
                plants, drills, isPlaytest);
        }
    }

    internal sealed class StationProductionController : MonoBehaviour
    {
        private SolarController[] controllers = [];
        private ResourceManufacturer[] energyManufacturers = [];
        private ResourceManufacturer[] oxygenManufacturers = [];
        private PlantSpot[] plants = [];
        private Drill[] drills = [];
        private bool isPlaytest;
        private float tickTimer;

        internal float CurrentGeneration { get; private set; }

        internal void Configure(SolarController[] solarControllers, ResourceManufacturer[] energy,
            ResourceManufacturer[] oxygen, PlantSpot[] plantSpots, Drill[] stationDrills, bool playtest)
        {
            controllers = solarControllers;
            energyManufacturers = energy;
            oxygenManufacturers = oxygen;
            plants = plantSpots;
            drills = stationDrills;
            isPlaytest = playtest;
            foreach (SolarController controller in controllers)
                controller.OnRotated.AddListener(RefreshGeneration);
        }

        private void Start()
        {
            RefreshGeneration();
            if (!isPlaytest && GameManager.Instance != null)
                GameManager.Instance.OnTick.AddListener(OnStationTick);
        }

        private void FixedUpdate()
        {
            // GameManager.FixedUpdate is suppressed in Playtest to isolate campaign worldTime;
            // Drive the station's production without advancing the campaign clock.
            if (!isPlaytest) return;
            float interval = SceneLoader.Instance != null && SceneLoader.Instance.GlobalData != null
                ? Mathf.Clamp(SceneLoader.Instance.GlobalData.Settings.tickTime, 0.1f, 0.25f)
                : 0.25f;
            tickTimer += Time.fixedDeltaTime;
            if (tickTimer >= interval)
            {
                tickTimer -= interval;
                OnStationTick();
            }
        }

        private void OnDestroy()
        {
            foreach (SolarController controller in controllers)
            {
                if (controller != null) controller.OnRotated.RemoveListener(RefreshGeneration);
            }
            if (!isPlaytest && GameManager.Instance != null)
                GameManager.Instance.OnTick.RemoveListener(OnStationTick);
        }

        private void RefreshGeneration()
        {
            if (controllers.Length == 0)
            {
                CurrentGeneration = 0.5f;
            }
            else
            {
                float total = 0f;
                int active = 0;
                foreach (SolarController controller in controllers)
                {
                    if (controller == null) continue;
                    total += controller.Output;
                    active++;
                }
                CurrentGeneration = active > 0 ? total / active : 0f;
            }
        }

        private void OnStationTick()
        {
            RefreshGeneration();
            int plantedOutput = 0;
            int plantSlots = 0;
            foreach (PlantSpot plant in plants)
            {
                if (plant == null || plant.Data == null) continue;
                if (isPlaytest && plant.isActiveAndEnabled) StationPropBindings.TickPlant(plant);
                plantedOutput += plant.Data.currentPlant;
                plantSlots++;
            }
            float oxygenOutput = plantSlots == 0 ? 0f : (float)plantedOutput / plantSlots;
            foreach (Drill drill in drills)
            {
                if (drill != null && drill.isActiveAndEnabled) drill.Tick();
            }
            foreach (ResourceManufacturer manufacturer in energyManufacturers)
            {
                if (manufacturer != null && manufacturer.Data != null) manufacturer.Tick(CurrentGeneration);
            }
            foreach (ResourceManufacturer manufacturer in oxygenManufacturers)
            {
                if (manufacturer != null && manufacturer.Data != null) manufacturer.Tick(oxygenOutput);
            }
        }
    }
}
