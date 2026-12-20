using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class ViewportWireframe : IDisposable
{
    internal const string OverlayName = "__MapBuilderWireframe";
    private readonly Dictionary<StockCategory, Material> wireframeCategoryMaterials = [];
    private readonly Dictionary<(Mesh Source, bool Simplified), Mesh?> wireframeEdgeMeshes = [];
    private readonly Dictionary<Renderer, bool> wireframeSavedEnabled = [];
    private readonly List<GameObject> wireframeOverlays = [];

    private Material? WireframeMaterialFor(StockCategory category)
    {
        if (wireframeCategoryMaterials.TryGetValue(category, out Material? existing) && existing != null)
            return existing;
        Color tint = category switch
        {
            StockCategory.Wall or StockCategory.Window or StockCategory.Room => new Color(0.54f, 0.84f, 0.94f, 1f),
            StockCategory.Floor or StockCategory.Ceiling => new Color(0.46f, 0.63f, 0.80f, 1f),
            StockCategory.Doorway or StockCategory.Dock => new Color(0.95f, 0.72f, 0.34f, 1f),
            StockCategory.Lighting => new Color(0.96f, 0.89f, 0.48f, 1f),
            StockCategory.Furniture or StockCategory.Storage => new Color(0.50f, 0.84f, 0.62f, 1f),
            StockCategory.Trim or StockCategory.Ships => new Color(0.46f, 0.72f, 0.70f, 1f),
            _ => new Color(0.88f, 0.56f, 0.46f, 1f)
        };
        Material? mat = CreateUnlitWireMaterial($"MapBuilder Wireframe {category}", tint);
        if (mat != null) wireframeCategoryMaterials[category] = mat;
        return mat;
    }

    internal static Material? CreateUnlitWireMaterial(string name, Color color)
    {
        Shader? unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit == null) unlit = Shader.Find("Sprites/Default");
        if (unlit == null) return null;
        Material mat = new(unlit) { name = name, color = color };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        return mat;
    }

    internal void Apply(GameObject target, StockCategory category, bool hideDetail = false, bool simplified = false)
    {
        if (target == null) return;
        Material? edgeMat = WireframeMaterialFor(category);
        if (edgeMat == null) return;

        using var lease = UnityEngine.Pool.ListPool<Renderer>.Get(out var renderers);
        target.GetComponentsInChildren(true, renderers);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer.gameObject.name == OverlayName) continue;
            if (wireframeSavedEnabled.ContainsKey(renderer)) continue;
            if (hideDetail)
            {
                wireframeSavedEnabled.Add(renderer, renderer.enabled);
                renderer.enabled = false;
                continue;
            }
            if (renderer is not MeshRenderer) continue;
            MeshFilter? filter = renderer.GetComponent<MeshFilter>();
            Mesh? sourceMesh = filter != null ? filter.sharedMesh : null;
            if (sourceMesh == null) continue;

            bool wasEnabled = renderer.enabled;
            wireframeSavedEnabled.Add(renderer, wasEnabled);
            // Hide solid mesh faces so Wireframe mode renders as a true transparent/see-through wireframe.
            renderer.enabled = false;
            if (!wasEnabled) continue;

            Mesh? edgeMesh = GetOrBuildWireframeMesh(sourceMesh, simplified);
            if (edgeMesh == null) continue;

            GameObject overlay = new(OverlayName) { layer = Workspace.Layer };
            overlay.transform.SetParent(renderer.transform, false);
            overlay.AddComponent<MeshFilter>().sharedMesh = edgeMesh;
            MeshRenderer edgeRenderer = overlay.AddComponent<MeshRenderer>();
            edgeRenderer.sharedMaterial = edgeMat;
            edgeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            edgeRenderer.receiveShadows = false;
            wireframeOverlays.Add(overlay);
        }
    }

    internal void PruneDestroyed()
    {
        var destroyed = new List<Renderer>();
        foreach (Renderer renderer in wireframeSavedEnabled.Keys)
            if (!renderer) destroyed.Add(renderer!); // Dictionary keys are managed objects even after Unity destroys them.
        foreach (Renderer renderer in destroyed) wireframeSavedEnabled.Remove(renderer);
        wireframeOverlays.RemoveAll(overlay => overlay == null);
    }

    internal void Forget(Transform root)
    {
        // The reference destroys its own hierarchy, including these overlays.
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            wireframeSavedEnabled.Remove(renderer);
        wireframeOverlays.RemoveAll(overlay => overlay == null || overlay.transform.IsChildOf(root));
    }

    internal void Clear()
    {
        foreach (GameObject overlay in wireframeOverlays)
        {
            if (overlay != null)
            {
                overlay.SetActive(false);
                Object.Destroy(overlay);
            }
        }
        wireframeOverlays.Clear();

        foreach (var (renderer, wasEnabled) in wireframeSavedEnabled)
        {
            if (renderer != null) renderer.enabled = wasEnabled;
        }
        wireframeSavedEnabled.Clear();
        GL.wireframe = false;
    }

    private Mesh? GetOrBuildWireframeMesh(Mesh source, bool simplified)
    {
        var key = (source, simplified);
        if (wireframeEdgeMeshes.TryGetValue(key, out Mesh? cached)) return cached;
        Mesh? built = simplified ? BuildWireframeEdgeMesh(source, 0.94f, 96) : BuildWireframeEdgeMesh(source);
        wireframeEdgeMeshes.Add(key, built);
        return built;
    }

    internal static Mesh? BuildWireframeEdgeMesh(Mesh source, float coplanarDot = 0.996f, int edgeLimit = int.MaxValue)
    {
        if (!source.isReadable) return BuildBoundsWireMesh(source.bounds);

        Vector3[] verts = source.vertices;
        if (verts.Length == 0) return null;

        // Weld vertices by quantized position (0.5 mm) so split-normal cube faces and UV seams
        // share exact edges for coplanar diagonal stripping.
        var weldMap = new Dictionary<(int, int, int), int>(verts.Length);
        var weldedPositions = new List<Vector3>(verts.Length);
        var vertToWeld = new int[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            var key = (Mathf.RoundToInt(v.x * 2000f), Mathf.RoundToInt(v.y * 2000f), Mathf.RoundToInt(v.z * 2000f));
            if (!weldMap.TryGetValue(key, out int id))
            {
                id = weldedPositions.Count;
                weldMap.Add(key, id);
                weldedPositions.Add(v);
            }
            vertToWeld[i] = id;
        }

        // Key = packed (minWeld, maxWeld); value = (firstTriangleNormal, triangleCount, keepEdge).
        var edges = new Dictionary<long, (Vector3 Normal, int Count, bool Keep)>(verts.Length * 2);

        void RegisterEdge(int a, int b, Vector3 faceNormal)
        {
            if (a == b) return;
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (!edges.TryGetValue(key, out var entry))
            {
                edges.Add(key, (faceNormal, 1, true));
            }
            else if (entry.Count == 1)
            {
                bool keep = Vector3.Dot(entry.Normal, faceNormal) <= coplanarDot;
                edges[key] = (entry.Normal, 2, keep);
            }
            else
            {
                edges[key] = (entry.Normal, entry.Count + 1, true);
            }
        }

        for (int sub = 0; sub < source.subMeshCount; sub++)
        {
            if (source.GetTopology(sub) != MeshTopology.Triangles) continue;
            int[] tris = source.GetTriangles(sub);
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = vertToWeld[tris[i]];
                int b = vertToWeld[tris[i + 1]];
                int c = vertToWeld[tris[i + 2]];
                if (a == b || b == c || c == a) continue;
                Vector3 cross = Vector3.Cross(weldedPositions[b] - weldedPositions[a],
                    weldedPositions[c] - weldedPositions[a]);
                float magSq = cross.sqrMagnitude;
                if (magSq < 1e-12f) continue;
                Vector3 normal = cross / Mathf.Sqrt(magSq);
                RegisterEdge(a, b, normal);
                RegisterEdge(b, c, normal);
                RegisterEdge(c, a, normal);
            }
        }

        var indices = new List<int>(Math.Min(edges.Count, edgeLimit) * 2);
        foreach (var (key, entry) in edges)
        {
            if (!entry.Keep) continue;
            indices.Add((int)(key >> 32));
            indices.Add((int)(uint)key);
        }
        if (indices.Count == 0) return BuildBoundsWireMesh(source.bounds);
        if (indices.Count / 2 > edgeLimit)
        {
            var topEdges = Enumerable.Range(0, indices.Count / 2)
                .OrderByDescending(i => (weldedPositions[indices[i * 2]] - weldedPositions[indices[i * 2 + 1]]).sqrMagnitude)
                .Take(edgeLimit);
            var trimmed = new List<int>(edgeLimit * 2);
            foreach (int i in topEdges)
            {
                trimmed.Add(indices[i * 2]);
                trimmed.Add(indices[i * 2 + 1]);
            }
            indices = trimmed;
        }

        var lineMesh = new Mesh
        {
            name = source.name + " Wireframe",
            indexFormat = IndexFormat.UInt32
        };
        lineMesh.SetVertices(weldedPositions);
        lineMesh.SetIndices(indices, MeshTopology.Lines, 0);
        lineMesh.RecalculateBounds();
        return lineMesh;
    }

    private static Mesh BuildBoundsWireMesh(Bounds bounds)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        Vector3[] corners =
        [
            new(min.x, min.y, min.z), new(max.x, min.y, min.z), new(max.x, max.y, min.z), new(min.x, max.y, min.z),
            new(min.x, min.y, max.z), new(max.x, min.y, max.z), new(max.x, max.y, max.z), new(min.x, max.y, max.z)
        ];
        int[] indices = [0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7];
        var mesh = new Mesh { name = "Bounds Wireframe" };
        mesh.SetVertices(corners);
        mesh.SetIndices(indices, MeshTopology.Lines, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    public void Dispose()
    {
        Clear();
        foreach (Mesh? mesh in wireframeEdgeMeshes.Values)
        {
            if (mesh != null) Object.Destroy(mesh);
        }
        wireframeEdgeMeshes.Clear();
        foreach (Material mat in wireframeCategoryMaterials.Values)
        {
            if (mat != null) Object.Destroy(mat);
        }
        wireframeCategoryMaterials.Clear();
    }
}
