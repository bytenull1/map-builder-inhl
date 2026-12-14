using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

internal static class PlaytestThresholdShadows
{
    private const string FloorSource = "StaticObjects/ShipyardStationParts/Floor/BlockFloor[0]";
    private const float PositionTolerance = 0.0001f;

    internal static void RemoveCoveredFloorFaces(StationDraft draft, IReadOnlyDictionary<Guid, GameObject> modules,
        IReadOnlyDictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)> sources,
        List<Mesh> ownedMeshes)
    {
        MeshFilter[] floors = draft.Modules.Values
            .Where(record => sources[record.AssetId].Asset.Source == FloorSource)
            .Select(record => modules[record.Id].GetComponent<MeshFilter>())
            .Where(filter => filter != null && filter.sharedMesh != null)
            .ToArray();
        var variants = new Dictionary<(Mesh Source, bool AlongX), Mesh>();
        var replacements = new Dictionary<MeshFilter, Mesh>();
        foreach (Guid id in draft.Links.Keys)
        {
            Transform doorway = modules[id].transform;
            MeshFilter? threshold = floors.FirstOrDefault(floor => SameVector(floor.transform.position, doorway.position));
            if (threshold == null) continue;

            Transform tile = threshold.transform;
            if (!SameVector(tile.up, doorway.up) || Mathf.Abs(tile.lossyScale.x - tile.lossyScale.z) > PositionTolerance)
                continue;
            Vector3 forward = tile.InverseTransformDirection(doorway.forward);
            bool alongX = Mathf.Abs(forward.x) > Mathf.Abs(forward.z);
            Vector3 axis = alongX ? Vector3.right : Vector3.forward;
            if (!SameVector(forward, Vector3.Dot(forward, axis) < 0 ? -axis : axis))
                continue;
            Mesh stock = threshold.sharedMesh;
            if (!stock.isReadable || stock.subMeshCount != 1 || stock.GetTopology(0) != MeshTopology.Triangles ||
                Mathf.Abs(stock.bounds.size.x - stock.bounds.size.z) > PositionTolerance)
                continue;

            Vector3 tileStep = axis * (alongX ? stock.bounds.size.x : stock.bounds.size.z);
            if (!HasNeighbor(tile.TransformPoint(tileStep)) || !HasNeighbor(tile.TransformPoint(-tileStep)))
                continue;

            // Buried end faces cast a sharp self-shadow across the flush threshold.
            // Keep the exposed floor and the stock collider in place. See docs/playtest.md.
            if (!variants.TryGetValue((stock, alongX), out Mesh? mesh))
            {
                int coordinate = alongX ? 0 : 2;
                float min = stock.bounds.min[coordinate];
                float max = stock.bounds.max[coordinate];
                Vector3[] vertices = stock.vertices;
                int[] indices = stock.GetTriangles(0);
                var visible = new List<int>(indices.Length);
                for (int index = 0; index < indices.Length; index += 3)
                {
                    int a = indices[index], b = indices[index + 1], c = indices[index + 2];
                    if (OnEnd(a, b, c, min) || OnEnd(a, b, c, max)) continue;
                    visible.Add(a);
                    visible.Add(b);
                    visible.Add(c);
                }
                if (visible.Count == indices.Length) continue;

                mesh = UnityEngine.Object.Instantiate(stock);
                ownedMeshes.Add(mesh);
                mesh.SetTriangles(visible, 0, false);
                variants.Add((stock, alongX), mesh);

                bool OnEnd(int a, int b, int c, float plane) =>
                    Mathf.Abs(vertices[a][coordinate] - plane) <= PositionTolerance &&
                    Mathf.Abs(vertices[b][coordinate] - plane) <= PositionTolerance &&
                    Mathf.Abs(vertices[c][coordinate] - plane) <= PositionTolerance;
            }
            replacements[threshold] = mesh;

            bool HasNeighbor(Vector3 position) => floors.Any(floor =>
                floor.sharedMesh == stock && SameVector(floor.transform.position, position) &&
                SameVector(floor.transform.lossyScale, tile.lossyScale) && SameVector(floor.transform.up, tile.up) &&
                (SameVector(floor.transform.forward, tile.forward) || SameVector(floor.transform.forward, -tile.forward) ||
                 SameVector(floor.transform.forward, tile.right) || SameVector(floor.transform.forward, -tile.right)));
        }
        foreach (var (threshold, mesh) in replacements) threshold.sharedMesh = mesh;
    }

    private static bool SameVector(Vector3 a, Vector3 b) =>
        (a - b).sqrMagnitude <= PositionTolerance * PositionTolerance;
}
