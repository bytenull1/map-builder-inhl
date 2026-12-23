using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using static MapBuilder.StationAssembly;

namespace MapBuilder;

internal static class OptimizedStationShell
{
    // Ship hulls are static scenery like trim, so they stay in the approach shell.
    private static bool IsExteriorModule(StationModule record, StockAsset asset)
    {
        if (asset.Category is StockCategory.Wall or StockCategory.Window or StockCategory.Dock or
            StockCategory.Floor or StockCategory.Ceiling or StockCategory.Trim or
            StockCategory.Ships or StockCategory.Room) return true;
        if (record.RoomId != null || asset.Category != StockCategory.Prop) return false;
        // Stock SimplifiedParts holds the static exterior only. Original natives (fence gates)
        // and lights stay with the loaded Content; the shell renders them as unowned props.
        return !OriginalStationVisuals.IsOriginal(asset) || IsStaticExterior(asset);
    }

    private static bool IsStaticExterior(StockAsset asset)
    {
        if (asset.NativeOriginal || asset.Native) return false;
        if (OriginalStationVisuals.Category(asset) == StockCategory.Lighting) return false;
        return !asset.Name.StartsWith("Light", System.StringComparison.Ordinal) &&
            !asset.Name.StartsWith("Wire", System.StringComparison.Ordinal) &&
            !asset.Name.StartsWith("ThinWire", System.StringComparison.Ordinal);
    }

    /// <summary>
    /// Build the near-approach exterior shell for SpaceObject OptimizationLevel.Optimized:
    /// exterior visuals without shadows, lights, or interior scripts, plus coarse room hull colliders.
    /// </summary>
    internal static GameObject Build(Transform root, CampaignStation station, StationDraft draft,
        Dictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)> sources,
        Vector3 layoutPos, Quaternion layoutRot)
    {
        GameObject optimized = Child(root, "Optimized");
        GameObject layout = Child(optimized.transform, "Shell");
        layout.transform.SetLocalPositionAndRotation(layoutPos, layoutRot);
        var byMaterial = new Dictionary<Material, List<CombineInstance>>();

        foreach (StationModule record in draft.Modules.Values)
        {
            if (!sources.TryGetValue(record.AssetId, out var resolved)) continue;
            var (asset, source, geometry) = resolved;
            if (asset.PersistentItem || !IsExteriorModule(record, asset)) continue;
            GameObject temp = Child(layout.transform, asset.Name, source.gameObject.layer);
            temp.transform.SetLocalPositionAndRotation(record.Pose.position, record.Pose.rotation);
            geometry.ApplyVisual(temp, record.Scale, walls: record.ShipWalls);
            geometry.ApplyGateVisual(temp);

            bool allMerged = true;
            foreach (MeshRenderer renderer in temp.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.enabled) continue;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                MeshFilter? filter = renderer.GetComponent<MeshFilter>();
                Mesh? mesh = filter != null ? filter.sharedMesh : null;
                Material[] mats = renderer.sharedMaterials;
                if (mesh == null || !CanMergeRenderer(mesh, mats))
                {
                    allMerged = false;
                    continue;
                }
                Matrix4x4 toLayout = layout.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                for (int sub = 0; sub < mats.Length; sub++)
                {
                    Material mat = mats[sub];
                    if (!byMaterial.TryGetValue(mat, out var list))
                    {
                        list = [];
                        byMaterial.Add(mat, list);
                    }
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = sub, transform = toLayout });
                }
                renderer.enabled = false;
            }
            if (allMerged) Object.DestroyImmediate(temp);
        }

        int batch = 0;
        foreach (var (material, instances) in byMaterial)
        {
            if (instances.Count == 0) continue;
            Mesh combined = station.ShellMeshes.Allocate($"MapBuilder Optimized {batch++}");
            combined.CombineMeshes(instances.ToArray(), mergeSubMeshes: true, useMatrices: true);
            GameObject part = Child(layout.transform, combined.name);
            part.AddComponent<MeshFilter>().sharedMesh = combined;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // Coarse box colliders per room keep exterior EVA collision intact without hundreds of interior mesh colliders.
        foreach (StationRoom room in draft.Rooms.Values)
        {
            GameObject hull = Child(layout.transform, room.Name + " hull");
            BoxCollider box = hull.AddComponent<BoxCollider>();
            box.center = room.Bounds.center;
            box.size = room.Bounds.size + new Vector3(1.25f, 1.25f, 1.25f);
        }
        optimized.SetActive(false);
        return optimized;
    }

    private static bool CanMergeRenderer(Mesh mesh, Material[] materials)
    {
        // Keep extra material passes and transparent sorting on the original renderer.
        if (!mesh.isReadable || materials.Length == 0 || materials.Length != mesh.subMeshCount) return false;
        for (int sub = 0; sub < materials.Length; sub++)
        {
            Material material = materials[sub];
            if (material == null || material.renderQueue > (int)UnityEngine.Rendering.RenderQueue.GeometryLast ||
                mesh.GetTopology(sub) != MeshTopology.Triangles)
                return false;
        }
        return true;
    }
}
