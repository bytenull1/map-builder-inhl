using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using static MapBuilder.StationAssembly;

namespace MapBuilder;

internal sealed class StationLodMeshBatches(Transform silhouette, int layer)
{
    private sealed class BoxMeshBuilder
    {
        internal readonly List<Vector3> Vertices = [];
        internal readonly List<Vector3> Normals = [];
        internal readonly List<Vector2> Uvs = [];
        internal readonly List<int> Triangles = [];
    }

    private readonly Dictionary<Material, BoxMeshBuilder> boxBuckets = [];
    private readonly Dictionary<Material, List<CombineInstance>> meshBuckets = [];

    internal bool IsEmpty => boxBuckets.Count == 0 && meshBuckets.Count == 0;

    internal void AddBox(Material? mat, Vector3 center, Vector3 size, Quaternion? rotation = null)
    {
        if (mat == null) return;
        if (!boxBuckets.TryGetValue(mat, out BoxMeshBuilder? builder))
        {
            builder = new BoxMeshBuilder();
            boxBuckets.Add(mat, builder);
        }
        AppendBox(builder.Vertices, builder.Normals, builder.Uvs, builder.Triangles, center, size, rotation);
    }

    internal void AddMesh(StationModule record, StockAsset asset, StockGeometry geometry, Material? overrideMaterial)
    {
        GameObject temp = Child(silhouette, asset.Name, layer);
        temp.transform.SetLocalPositionAndRotation(record.Pose.position, record.Pose.rotation);
        geometry.ApplyVisual(temp, record.Scale, solid: false);
        foreach (MeshRenderer renderer in temp.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter? filter = renderer.GetComponent<MeshFilter>();
            Mesh? mesh = filter != null ? filter.sharedMesh : null;
            Material[] mats = renderer.sharedMaterials;
            if (mesh == null || !mesh.isReadable || mats.Length == 0) continue;
            Matrix4x4 toSilhouette = silhouette.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            int subCount = Mathf.Min(mesh.subMeshCount, mats.Length);
            for (int sub = 0; sub < subCount; sub++)
            {
                Material? mat = overrideMaterial != null ? overrideMaterial : mats[sub];
                if (mat == null) continue;
                if (!meshBuckets.TryGetValue(mat, out var list))
                {
                    list = [];
                    meshBuckets.Add(mat, list);
                }
                list.Add(new CombineInstance { mesh = mesh, subMeshIndex = sub, transform = toSilhouette });
            }
        }
        Object.DestroyImmediate(temp);
    }

    internal void Attach(string label, GeneratedMeshes meshes)
    {
        int batch = 0;
        foreach (var (mat, builder) in boxBuckets)
        {
            if (builder.Vertices.Count == 0) continue;
            Mesh mesh = meshes.Allocate($"MapBuilder LOD {label} {batch++}");
            mesh.SetVertices(builder.Vertices);
            mesh.SetNormals(builder.Normals);
            mesh.SetUVs(0, builder.Uvs);
            mesh.SetTriangles(builder.Triangles, 0);
            mesh.RecalculateBounds();
            AttachLodPart(silhouette, mesh, mat, layer);
        }

        foreach (var (mat, instances) in meshBuckets)
        {
            if (instances.Count == 0) continue;
            Mesh combined = meshes.Allocate($"MapBuilder LOD Mesh {label} {batch++}");
            combined.CombineMeshes(instances.ToArray(), mergeSubMeshes: true, useMatrices: true);
            AttachLodPart(silhouette, combined, mat, layer);
        }
    }

    private static void AttachLodPart(Transform target, Mesh mesh, Material material, int partLayer)
    {
        GameObject part = Child(target, mesh.name, partLayer);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private static void AppendBox(List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs,
        List<int> triangles, Vector3 center, Vector3 size, Quaternion? rotation = null)
    {
        Quaternion rot = rotation ?? Quaternion.identity;
        Vector3 half = size * 0.5f;
        Vector2[] faceUvs = [new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f)];
        (Vector3 Normal, Vector3[] Corners)[] faces =
        [
            (Vector3.forward, [new(-half.x, -half.y, half.z), new(half.x, -half.y, half.z), new(half.x, half.y, half.z), new(-half.x, half.y, half.z)]),
            (Vector3.back,    [new(half.x, -half.y, -half.z), new(-half.x, -half.y, -half.z), new(-half.x, half.y, -half.z), new(half.x, half.y, -half.z)]),
            (Vector3.right,   [new(half.x, -half.y, half.z), new(half.x, -half.y, -half.z), new(half.x, half.y, -half.z), new(half.x, half.y, half.z)]),
            (Vector3.left,    [new(-half.x, -half.y, -half.z), new(-half.x, -half.y, half.z), new(-half.x, half.y, half.z), new(-half.x, half.y, -half.z)]),
            (Vector3.up,      [new(-half.x, half.y, half.z), new(half.x, half.y, half.z), new(half.x, half.y, -half.z), new(-half.x, half.y, -half.z)]),
            (Vector3.down,    [new(-half.x, -half.y, -half.z), new(half.x, -half.y, -half.z), new(half.x, -half.y, half.z), new(-half.x, -half.y, half.z)])
        ];
        foreach (var (normal, corners) in faces)
        {
            int start = vertices.Count;
            Vector3 n = rot * normal;
            for (int i = 0; i < 4; i++)
            {
                vertices.Add(center + rot * corners[i]);
                normals.Add(n);
                uvs.Add(faceUvs[i]);
            }
            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 3);
        }
    }
}
