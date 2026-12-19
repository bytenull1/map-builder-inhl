using System;
using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal static class StationLodBay
{
    private sealed class AngledBayCluster(Vector3 runAxis, Vector3 diagAxis, Vector3 thickAxis, float planeDist)
    {
        internal readonly Vector3 RunAxis = runAxis;
        internal readonly Vector3 DiagAxis = diagAxis;
        internal readonly Vector3 ThickAxis = thickAxis;
        internal readonly float PlaneDist = planeDist;
        internal readonly List<int> Indices = [];
    }

    /// <summary>
    /// Coalesce docking bay braces into solid oblong slabs matching stock ShipyardStation LODParent
    /// (vertical side walls, 45° upper/lower angled cradle wings, and rear cross-wall).
    /// </summary>
    internal static void Emit(
        List<(string Role, StationModule Record, StockGeometry Geometry, Vector3 Center, Vector3 Size, Bounds WorldBounds)> pieces,
        Material? pilesMat, Action<Material?, Vector3, Vector3, Quaternion?> addBox)
    {
        if (pilesMat == null || pieces.Count == 0) return;
        const float slabThickness = 0.50f;
        var consumed = new bool[pieces.Count];

        // 1. Coalesce angled bay cradle arms (stock.support.bay-angle) into 45° oblong wing slabs.
        var angledClusters = new List<AngledBayCluster>();
        for (int i = 0; i < pieces.Count; i++)
        {
            var piece = pieces[i];
            if (piece.Role != "stock.support.bay-angle") continue;
            Vector3 runAxis = (piece.Record.Pose.rotation * Vector3.forward).normalized;
            Vector3 diagAxis = (piece.Record.Pose.rotation * new Vector3(-1f, 1f, 0f)).normalized;
            if (runAxis.z < -0.5f || (Mathf.Abs(runAxis.z) < 0.5f && runAxis.x < 0f)) runAxis = -runAxis;
            if (diagAxis.y < 0f) diagAxis = -diagAxis;
            Vector3 thickAxis = Vector3.Cross(runAxis, diagAxis).normalized;
            if (thickAxis.sqrMagnitude < 0.5f) continue;
            float planeDist = Vector3.Dot(piece.Center, thickAxis);

            AngledBayCluster? match = null;
            foreach (AngledBayCluster cluster in angledClusters)
            {
                if (Vector3.Dot(cluster.RunAxis, runAxis) > 0.99f &&
                    Vector3.Dot(cluster.DiagAxis, diagAxis) > 0.99f &&
                    Mathf.Abs(cluster.PlaneDist - planeDist) <= 0.75f)
                {
                    match = cluster;
                    break;
                }
            }
            if (match == null)
            {
                match = new AngledBayCluster(runAxis, diagAxis, thickAxis, planeDist);
                angledClusters.Add(match);
            }
            match.Indices.Add(i);
        }

        foreach (AngledBayCluster cluster in angledClusters)
            foreach (List<int> run in ContinuousRuns(cluster.Indices, cluster.RunAxis))
            {
                if (run.Count < 2) continue;
                float minR = float.PositiveInfinity, maxR = float.NegativeInfinity;
                float minD = float.PositiveInfinity, maxD = float.NegativeInfinity;
                float minT = float.PositiveInfinity, maxT = float.NegativeInfinity;
                foreach (int idx in run)
                {
                    consumed[idx] = true;
                    var piece = pieces[idx];
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 local = new(
                            (corner & 1) == 0 ? piece.Geometry.Bounds.min.x : piece.Geometry.Bounds.max.x,
                            (corner & 2) == 0 ? piece.Geometry.Bounds.min.y : piece.Geometry.Bounds.max.y,
                            (corner & 4) == 0 ? piece.Geometry.Bounds.min.z : piece.Geometry.Bounds.max.z);
                        Vector3 pt = piece.Record.Pose.position + piece.Record.Pose.rotation * Vector3.Scale(local, piece.Record.Scale);
                        float r = Vector3.Dot(pt, cluster.RunAxis);
                        float d = Vector3.Dot(pt, cluster.DiagAxis);
                        float t = Vector3.Dot(pt, cluster.ThickAxis);
                        if (r < minR) minR = r;
                        if (r > maxR) maxR = r;
                        if (d < minD) minD = d;
                        if (d > maxD) maxD = d;
                        if (t < minT) minT = t;
                        if (t > maxT) maxT = t;
                    }
                }
                Vector3 center = cluster.RunAxis * ((minR + maxR) * 0.5f) +
                                 cluster.DiagAxis * ((minD + maxD) * 0.5f) +
                                 cluster.ThickAxis * ((minT + maxT) * 0.5f);
                Vector3 size = new(maxR - minR, maxD - minD, slabThickness);
                Quaternion rotation = Quaternion.LookRotation(cluster.ThickAxis, cluster.DiagAxis);
                addBox(pilesMat, center, size, rotation);
            }

        // 2. Coalesce vertical bay walls (side walls on X = const, rear wall on Z = const).
        var xPlaneRails = new Dictionary<int, List<int>>();
        var zPlaneRails = new Dictionary<int, List<int>>();
        for (int i = 0; i < pieces.Count; i++)
        {
            var piece = pieces[i];
            if (piece.Role != "stock.support.bay-thin") continue;
            Vector3 wbSize = piece.WorldBounds.size;
            if (wbSize.z > wbSize.x * 1.2f)
            {
                int bucket = Mathf.RoundToInt(piece.Center.x * 2f);
                if (!xPlaneRails.TryGetValue(bucket, out var list))
                {
                    list = [];
                    xPlaneRails.Add(bucket, list);
                }
                list.Add(i);
            }
            else if (wbSize.x > wbSize.z * 1.2f)
            {
                int bucket = Mathf.RoundToInt(piece.Center.z * 2f);
                if (!zPlaneRails.TryGetValue(bucket, out var list))
                {
                    list = [];
                    zPlaneRails.Add(bucket, list);
                }
                list.Add(i);
            }
        }

        foreach (List<int> bucket in xPlaneRails.Values)
            foreach (List<int> railIndices in ContinuousRuns(bucket, Vector3.forward))
            {
                if (railIndices.Count < 2) continue;
                Bounds wall = pieces[railIndices[0]].WorldBounds;
                float sumX = 0f;
                foreach (int idx in railIndices)
                {
                    wall.Encapsulate(pieces[idx].WorldBounds);
                    sumX += pieces[idx].Center.x;
                }
                if (wall.size.z < 2.5f) continue;
                float planeX = sumX / railIndices.Count;
                foreach (int idx in railIndices) consumed[idx] = true;
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (consumed[i] || pieces[i].Role != "stock.support.bay") continue;
                    Vector3 c = pieces[i].Center;
                    if (Mathf.Abs(c.x - planeX) <= 0.75f && c.z >= wall.min.z - 1.25f && c.z <= wall.max.z + 1.25f)
                    {
                        wall.Encapsulate(pieces[i].WorldBounds);
                        consumed[i] = true;
                    }
                }
                addBox(pilesMat, new Vector3(planeX, wall.center.y, wall.center.z),
                    new Vector3(slabThickness, wall.size.y, wall.size.z), null);
            }

        foreach (List<int> bucket in zPlaneRails.Values)
            foreach (List<int> railIndices in ContinuousRuns(bucket, Vector3.right))
            {
                if (railIndices.Count < 2) continue;
                Bounds wall = pieces[railIndices[0]].WorldBounds;
                float sumZ = 0f;
                foreach (int idx in railIndices)
                {
                    wall.Encapsulate(pieces[idx].WorldBounds);
                    sumZ += pieces[idx].Center.z;
                }
                if (wall.size.x < 2.5f) continue;
                float planeZ = sumZ / railIndices.Count;
                foreach (int idx in railIndices) consumed[idx] = true;
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (consumed[i] || pieces[i].Role != "stock.support.bay") continue;
                    Vector3 c = pieces[i].Center;
                    if (Mathf.Abs(c.z - planeZ) <= 0.75f && c.x >= wall.min.x - 1.25f && c.x <= wall.max.x + 1.25f)
                    {
                        wall.Encapsulate(pieces[i].WorldBounds);
                        consumed[i] = true;
                    }
                }
                addBox(pilesMat, new Vector3(wall.center.x, wall.center.y, planeZ),
                    new Vector3(wall.size.x, wall.size.y, slabThickness), null);
            }

        // 3. Emit any standalone bay pieces that did not belong to a slab.
        for (int i = 0; i < pieces.Count; i++)
        {
            if (consumed[i]) continue;
            var piece = pieces[i];
            addBox(pilesMat, piece.Center, piece.Size, piece.Record.Pose.rotation);
        }

        // Bay ribs repeat every two grid tiles. A gap beyond that pitch starts a separate run.
        IEnumerable<List<int>> ContinuousRuns(List<int> indices, Vector3 axis)
        {
            Vector3 absoluteAxis = new(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z));
            float Start(int index) => Vector3.Dot(pieces[index].WorldBounds.center, axis) -
                Vector3.Dot(pieces[index].WorldBounds.extents, absoluteAxis);
            float End(int index) => Vector3.Dot(pieces[index].WorldBounds.center, axis) +
                Vector3.Dot(pieces[index].WorldBounds.extents, absoluteAxis);

            indices.Sort((a, b) => Start(a).CompareTo(Start(b)));
            var run = new List<int>();
            float end = float.NegativeInfinity;
            foreach (int index in indices)
            {
                if (run.Count > 0 && Start(index) > end + 2f * StockCatalog.HorizontalStep)
                {
                    yield return run;
                    run = [];
                    end = float.NegativeInfinity;
                }
                run.Add(index);
                end = Mathf.Max(end, End(index));
            }
            if (run.Count > 0) yield return run;
        }
    }
}
