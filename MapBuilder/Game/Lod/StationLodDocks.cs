using System.Collections.Generic;
using UnityEngine;

using static MapBuilder.StationLodVolumes;

namespace MapBuilder;

internal sealed class StationLodDocks(StationLodMeshBatches output, Material? airlockMat)
{
    private readonly List<(StationModule Record, StockAsset Asset, StockGeometry Geometry, Bounds Bounds)> airlockPanes = [];
    private readonly List<Bounds> dockSleeveBoxes = [];
    private readonly List<(Vector3 Center, Vector3 Size, Quaternion Rotation)> angledSleeves = [];
    private readonly List<Bounds> dockCollarBoxes = [];

    internal void AddSleeve(StationModule record, Vector3 center, Vector3 size)
    {
        // Glazed Solar sleeves use the same name as the solid sleeve. Match their
        // transverse grid envelope too, so both join at the tile seam.
        float width = Mathf.Max(size.x, 3.75f * record.Scale.x);
        Vector3 sleeveSize = new(width, size.y, size.z);
        if (IsAxisAligned(record.Pose.rotation))
        {
            dockSleeveBoxes.Add(StationGeometryBounds.TransformBounds(new Bounds(Vector3.zero, sleeveSize),
                new Pose(center, record.Pose.rotation), Vector3.one));
        }
        else
        {
            angledSleeves.Add((center, sleeveSize, record.Pose.rotation));
            output.AddBox(airlockMat, center, sleeveSize, record.Pose.rotation);
        }
    }

    internal void AddPane(StationModule record, StockAsset asset, StockGeometry geometry) =>
        airlockPanes.Add((record, asset, geometry, StationGeometryBounds.ModuleWorldBounds(record, geometry)));

    internal void AddCollar(StationModule record, StockGeometry geometry, Vector3 center, Vector3 size)
    {
        if (IsAxisAligned(record.Pose.rotation))
            dockCollarBoxes.Add(StationGeometryBounds.ModuleWorldBounds(record, geometry));
        else
            output.AddBox(airlockMat, center, size, record.Pose.rotation);
    }

    internal void Emit(bool editorPreview)
    {
        if (dockSleeveBoxes.Count > 0) CoalesceAxisAlignedBoxes(dockSleeveBoxes);
        foreach (Bounds collar in dockCollarBoxes)
        {
            const float tol = 0.15f;
            bool absorbed = false;
            for (int i = 0; i < dockSleeveBoxes.Count; i++)
            {
                Bounds sleeve = dockSleeveBoxes[i];
                bool sameY = Mathf.Abs(sleeve.min.y - collar.min.y) <= tol && Mathf.Abs(sleeve.max.y - collar.max.y) <= tol;
                if (!sameY) continue;
                bool alignedZ = collar.min.x >= sleeve.min.x - tol && collar.max.x <= sleeve.max.x + tol &&
                    collar.min.z <= sleeve.max.z + tol && sleeve.min.z <= collar.max.z + tol;
                bool alignedX = collar.min.z >= sleeve.min.z - tol && collar.max.z <= sleeve.max.z + tol &&
                    collar.min.x <= sleeve.max.x + tol && sleeve.min.x <= collar.max.x + tol;
                if (alignedZ || alignedX)
                {
                    sleeve.Encapsulate(collar);
                    dockSleeveBoxes[i] = sleeve;
                    absorbed = true;
                    break;
                }
            }
            if (!absorbed) output.AddBox(airlockMat, collar.center, collar.size);
        }
        if (dockSleeveBoxes.Count > 1) CoalesceAxisAlignedBoxes(dockSleeveBoxes);
        foreach (Bounds sleeve in dockSleeveBoxes)
            output.AddBox(airlockMat, sleeve.center, sleeve.size);
        foreach (var (record, asset, geometry, bounds) in airlockPanes)
        {
            if (dockSleeveBoxes.Exists(sleeve => Contains(sleeve, bounds, 0.06f))) continue;
            if (!angledSleeves.Exists(sleeve =>
            {
                Quaternion inverse = Quaternion.Inverse(sleeve.Rotation);
                Pose relative = new(inverse * (record.Pose.position - sleeve.Center), inverse * record.Pose.rotation);
                return Contains(new Bounds(Vector3.zero, sleeve.Size),
                    StationGeometryBounds.TransformBounds(geometry.Bounds, relative, record.Scale), 0.06f);
            }))
            {
                if (editorPreview)
                {
                    output.AddBox(airlockMat, bounds.center, Vector3.Scale(geometry.Bounds.size, record.Scale), record.Pose.rotation);
                }
                else
                {
                    output.AddMesh(record, asset, geometry, overrideMaterial: null);
                }
            }
        }
    }
}
