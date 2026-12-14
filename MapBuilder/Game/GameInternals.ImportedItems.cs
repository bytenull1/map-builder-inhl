using System.IO;
using System.Runtime.CompilerServices;
using FMODUnity;
using HarmonyLib;
using Space.Data;
using UnityEngine;
using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

internal static class ImportedItemBindings
{
    internal const string PrefabPrefix = PrefabPackages.AssetPrefix;
    private static readonly ConditionalWeakTable<Grabbable, GameObject> LocalPickups = new();

    internal static void Hook(Harmony harmony) =>
        harmony.Patch(RequiredMethod(typeof(Grabbable), "get_Title"),
            postfix: new HarmonyMethod(typeof(ImportedItemBindings), nameof(UseImportedTitle)));

    private static void UseImportedTitle(Grabbable __instance, ref string __result)
    {
        if (LocalPickups.TryGetValue(__instance, out _) ||
            __instance.Data?.PrefabName.StartsWith(PrefabPrefix, System.StringComparison.Ordinal) == true)
            __result = __instance.name;
    }

    internal static int CabinetFurnitureLayer() => RequireLayer("Furniture");

    internal static void PrepareCabinetControl(BoxCollider hitbox, string label, System.Action toggle)
    {
        // The interaction ray sees Grabbable and skips Furniture. Only the leaf itself should collide.
        GameObject target = hitbox.gameObject;
        target.name = label;
        target.layer = RequireLayer("Grabbable");
        hitbox.excludeLayers = ~0;
        hitbox.layerOverridePriority = 1;
        var control = target.AddComponent<Interactable>();
        var outline = StationAssembly.Child(target.transform, "Interaction outline");
        outline.SetActive(false);
        RequiredField(typeof(Interactable), "outlines").SetValue(control, outline);
        RequiredField(typeof(Interactable), "labelTarget").SetValue(control, target.transform);
        StationPropBindings.ClearControlEvents(control);
        control.OnInteracted.AddListener(_ => toggle());
    }

    private static int RequireLayer(string name)
    {
        int layer = LayerMask.NameToLayer(name);
        return layer >= 0 ? layer : throw new InvalidDataException($"Imported cabinets require the stock {name} layer.");
    }

    internal static void Prepare(GameObject instance, Room room, GrabbableData data, Bounds? pickupBounds = null)
    {
        Grabbable stock = ResourceLoader.GetItemPrefab("Canned_Fish");
        if (stock == null) throw new InvalidDataException("Local pickups require the stock Canned_Fish item settings.");

        instance.layer = stock.gameObject.layer;
        var item = instance.AddComponent<Grabbable>();
        if (pickupBounds is { } bounds)
        {
            LocalPickups.Add(item, instance);
            var shape = instance.AddComponent<BoxCollider>();
            shape.center = bounds.center;
            shape.size = Vector3.Max(bounds.size, Vector3.one * 0.015625f);
        }
        item.Data = data;
        item.CachedRigidbody.useGravity = data.useGravity;
        item.CachedRigidbody.isKinematic = data.appliedGravity;
        RequiredField(typeof(Grabbable), "cachedParentRoom").SetValue(item, room);
        RequiredField(typeof(Grabbable), "impactEvent").SetValue(item,
            (EventReference)RequiredField(typeof(Grabbable), "impactEvent").GetValue(stock));

        var interaction = instance.GetComponent<Interactable>();
        var outlineField = RequiredField(typeof(Interactable), "outlines");
        var stockOutline = (GameObject)outlineField.GetValue(stock.GetComponent<Interactable>());
        MeshRenderer stockRenderer = stockOutline.GetComponentInChildren<MeshRenderer>(true);
        MeshFilter[] meshes = instance.GetComponentsInChildren<MeshFilter>(true);
        GameObject outline = StationAssembly.Child(instance.transform, "Grab outline", stockRenderer.gameObject.layer);
        foreach (MeshFilter filter in meshes)
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null) continue;
            GameObject part = StationAssembly.Child(filter.transform, "Outline part", outline.layer);
            part.transform.SetParent(outline.transform, true);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var materials = new Material[mesh.subMeshCount];
            System.Array.Fill(materials, stockRenderer.sharedMaterial);
            part.AddComponent<MeshRenderer>().sharedMaterials = materials;
        }
        outline.SetActive(false);
        outlineField.SetValue(interaction, outline);
        RequiredField(typeof(Interactable), "labelTarget").SetValue(interaction, instance.transform);
        StationPropBindings.ClearControlEvents(interaction);
    }
}
