using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal sealed class StationLodSolar(StationLodMeshBatches output, Material? solarMat,
    Material? airlockMat, IReadOnlyList<Bounds> roomBoxes)
{
    private readonly List<(Vector3 Center, float MastWidth)> cantileveredPanels = [];

    internal void AddArray(StationModule record, StockGeometry geometry, Vector3 size)
    {
        // Match stock SolarStation LODParent: thin 0.20 m SolarPanelLOD slab plus an AirlockLOD support
        // mast connecting the panel underside straight down into the supporting roof/hull so it never floats.
        float slabThickness = Mathf.Min(size.y, 0.20f * Mathf.Abs(record.Scale.y));
        float slabLocalY = geometry.Bounds.max.y * record.Scale.y - slabThickness * 0.5f;
        Vector3 slabCenter = record.Pose.position + record.Pose.rotation *
            new Vector3(geometry.Bounds.center.x * record.Scale.x, slabLocalY, geometry.Bounds.center.z * record.Scale.z);
        output.AddBox(solarMat, slabCenter, new Vector3(size.x, slabThickness, size.z), record.Pose.rotation);

        float mastWidth = Mathf.Clamp(Mathf.Min(size.x, size.z) * 0.25f, 0.6f, 1.0f);
        float panelBottomY = slabCenter.y - slabThickness * 0.5f;
        float supportTopY = float.NegativeInfinity;
        foreach (Bounds rb in roomBoxes)
        {
            if (slabCenter.x >= rb.min.x - 0.5f && slabCenter.x <= rb.max.x + 0.5f &&
                slabCenter.z >= rb.min.z - 0.5f && slabCenter.z <= rb.max.z + 0.5f &&
                rb.max.y <= panelBottomY + 0.5f && rb.max.y > supportTopY)
            {
                supportTopY = rb.max.y;
            }
        }
        if (!float.IsNegativeInfinity(supportTopY) && panelBottomY - supportTopY <= 12f)
        {
            float mastBottomY = supportTopY - 0.25f;
            float mastHeight = panelBottomY - mastBottomY;
            if (mastHeight > 0.1f)
            {
                output.AddBox(airlockMat, new Vector3(slabCenter.x, (panelBottomY + mastBottomY) * 0.5f, slabCenter.z),
                    new Vector3(mastWidth, mastHeight, mastWidth), null);
            }
        }
        else
        {
            Bounds wb = StationGeometryBounds.ModuleWorldBounds(record, geometry);
            float mastBottomY = Mathf.Min(panelBottomY - 0.8f, wb.min.y);
            float mastHeight = panelBottomY - mastBottomY;
            if (mastHeight > 0.1f)
            {
                output.AddBox(airlockMat, new Vector3(slabCenter.x, (panelBottomY + mastBottomY) * 0.5f, slabCenter.z),
                    new Vector3(mastWidth, mastHeight, mastWidth), null);
            }
            cantileveredPanels.Add((new Vector3(slabCenter.x, mastBottomY + mastWidth * 0.5f, slabCenter.z), mastWidth));
        }
    }

    internal void EmitBeams()
    {
        // Connect cantilevered solar arrays (placed outside room footprints) to the nearest room hull with an AirlockLOD beam.
        foreach (var (anchor, beamWidth) in cantileveredPanels)
        {
            Vector3 nearest = anchor;
            float bestDistSq = 18f * 18f;
            foreach (Bounds rb in roomBoxes)
            {
                Vector3 clamped = rb.ClosestPoint(anchor);
                float dSq = (clamped - anchor).sqrMagnitude;
                if (dSq > 0.04f && dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    nearest = clamped;
                }
            }
            if (bestDistSq < 18f * 18f)
            {
                Vector3 delta = nearest - anchor;
                float length = delta.magnitude;
                if (length > 0.2f)
                {
                    output.AddBox(airlockMat, (anchor + nearest) * 0.5f,
                        new Vector3(beamWidth, beamWidth, length + 0.5f),
                        Quaternion.LookRotation(delta / length, Vector3.up));
                }
            }
        }
    }
}
