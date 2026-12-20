using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class ViewportSelectionOutline(ManualLogSource log) : IDisposable
{
    private readonly record struct MeshPart(Mesh Mesh, Matrix4x4 Matrix, int Submesh);

    private readonly List<MeshRenderer> renderers = [];
    private readonly List<Material> materials = [];
    private readonly List<MeshPart> selectedParts = [];
    private readonly HashSet<MeshRenderer> selectedRenderers = [];
    private readonly HashSet<Guid> outlined = [];
    private readonly Plane[] frustum = new Plane[6];
    private Material? depthMaterial;
    private Material? maskMaterial;
    private Material? stencilMaterial;
    private Material? outlineMaterial;
    private RenderTexture? mask;
    private RenderTexture? outline;
    private bool failed;

    internal (HashSet<Guid> Modules, bool Preview) Draw(Camera camera, DraftSceneProjection projection, Rect view,
        HashSet<Guid>? selection, (GameObject Root, Color Tint)? preview)
    {
        outlined.Clear();
        if (failed || (selection is not { Count: > 0 } && preview == null) || view.width < 2 || view.height < 2)
            return (outlined, false);

        try
        {
            GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            int cullingMask = camera.cullingMask;
            bool previewOutlined = false;
            Color tint = Workspace.AccentColor;
            if (preview is { } placement)
            {
                previewOutlined = CollectMeshes(placement.Root, cullingMask);
                tint = placement.Tint;
            }
            else if (selection != null)
            {
                foreach (Guid id in selection)
                {
                    if (projection.TryGetInstance(id, out Instance? instance) &&
                        CollectMeshes(instance.Object, cullingMask)) outlined.Add(id);
                }
            }
            if (selectedParts.Count > 0)
            {
                EnsureResources(Mathf.RoundToInt(view.width), Mathf.RoundToInt(view.height));
                Render(camera, cullingMask);
                GUI.DrawTexture(view, outline, ScaleMode.StretchToFill, true, 0f, tint, 0f, 0f);
            }
            return (outlined, previewOutlined);
        }
        catch (Exception error)
        {
            failed = true;
            outlined.Clear();
            Dispose();
            log.LogWarning($"[editor] Selection outline unavailable, using bounds: {error.Message}");
        }
        finally
        {
            renderers.Clear();
            materials.Clear();
            selectedRenderers.Clear();
            selectedParts.Clear();
        }
        return (outlined, false);
    }

    private bool CollectMeshes(GameObject root, int cullingMask)
    {
        if (root == null || !root.activeInHierarchy) return false;
        bool foundMesh = false;
        root.GetComponentsInChildren(false, renderers);
        foreach (MeshRenderer renderer in renderers)
        {
            if (!TryGetVisibleMesh(renderer, cullingMask, out Mesh? mesh)) continue;
            renderer.GetSharedMaterials(materials);
            bool inView = GeometryUtility.TestPlanesAABB(frustum, renderer.bounds);
            Matrix4x4 matrix = renderer.localToWorldMatrix;
            for (int index = 0; index < materials.Count; index++)
            {
                if (materials[index] == null) continue;
                foundMesh = true;
                if (!inView) break;
                selectedRenderers.Add(renderer);
                selectedParts.Add(new MeshPart(mesh, matrix, Mathf.Min(index, mesh.subMeshCount - 1)));
            }
        }
        return foundMesh;
    }

    private static bool TryGetVisibleMesh(MeshRenderer renderer, int cullingMask, [NotNullWhen(true)] out Mesh? mesh)
    {
        mesh = null;
        if (renderer == null || !renderer.enabled || renderer.forceRenderingOff ||
            renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
            (cullingMask & (1 << renderer.gameObject.layer)) == 0 ||
            !renderer.TryGetComponent(out MeshFilter filter)) return false;
        mesh = filter.sharedMesh;
        return mesh != null && mesh.subMeshCount > 0;
    }

    // Only geometry in front of the farthest selected bounds can occlude the mask.
    // Tighten the CPU culling plane only. Depth and mask passes still use the same projection.
    private void LimitOccluderDepth()
    {
        ref Plane far = ref frustum[5];
        Vector3 forward = -far.normal;
        float limit = float.NegativeInfinity;
        foreach (MeshRenderer renderer in selectedRenderers)
        {
            Bounds bounds = renderer.bounds;
            limit = Mathf.Max(limit, Vector3.Dot(forward, bounds.center) + bounds.extents.magnitude);
        }
        far.distance = Mathf.Min(far.distance, limit + 0.01f);
    }

    private void Render(Camera camera, int cullingMask)
    {
        RenderTexture previous = RenderTexture.active;
        bool srgb = GL.sRGBWrite;
        GL.PushMatrix();
        try
        {
            GL.sRGBWrite = false;
            RenderTexture.active = mask;
            GL.Clear(true, true, Color.clear);
            GL.modelview = camera.worldToCameraMatrix;
            GL.LoadProjectionMatrix(camera.projectionMatrix);
            SetPass(depthMaterial);
            LimitOccluderDepth();
            camera.transform.parent.GetComponentsInChildren(false, renderers);
            foreach (MeshRenderer renderer in renderers)
            {
                if (renderer == null || !GeometryUtility.TestPlanesAABB(frustum, renderer.bounds) ||
                    selectedRenderers.Contains(renderer) || !TryGetVisibleMesh(renderer, cullingMask, out Mesh? mesh)) continue;
                renderer.GetSharedMaterials(materials);
                Matrix4x4 matrix = renderer.localToWorldMatrix;
                for (int index = 0; index < materials.Count; index++)
                {
                    Material source = materials[index];
                    if (source != null && source.renderQueue <= (int)RenderQueue.GeometryLast)
                        Graphics.DrawMeshNow(mesh, matrix, Mathf.Min(index, mesh.subMeshCount - 1));
                }
            }
            SetPass(maskMaterial);
            foreach (MeshPart part in selectedParts) Graphics.DrawMeshNow(part.Mesh, part.Matrix, part.Submesh);

            RenderTexture.active = outline;
            GL.Clear(true, true, Color.clear);
            int width = outline!.width; // EnsureResources created both targets before drawing.
            int height = outline.height;
            GL.LoadPixelMatrix(0, width, 0, height);
            GL.modelview = Matrix4x4.identity;

            // Stencil excludes the original mask. Shift copies by a pixel to draw just its border.
            SetPass(stencilMaterial);
            DrawQuad(width, height, 0, 0);
            SetPass(outlineMaterial);
            for (int y = -1; y <= 1; y++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    if (x != 0 || y != 0) DrawQuad(width, height, x, y);
                }
            }
        }
        finally
        {
            RenderTexture.active = previous;
            GL.sRGBWrite = srgb;
            GL.PopMatrix();
        }
    }

    private static void DrawQuad(int width, int height, int x, int y)
    {
        GL.Begin(GL.QUADS);
        GL.Color(Color.white);
        GL.TexCoord2(0, 0);
        GL.Vertex3(x, y, 0);
        GL.TexCoord2(1, 0);
        GL.Vertex3(x + width, y, 0);
        GL.TexCoord2(1, 1);
        GL.Vertex3(x + width, y + height, 0);
        GL.TexCoord2(0, 1);
        GL.Vertex3(x, y + height, 0);
        GL.End();
    }

    private static void SetPass(Material? material)
    {
        if (material == null) throw new InvalidOperationException("Missing selection outline material.");
        if (!material.SetPass(0)) throw new InvalidOperationException($"Could not set pass for {material.name}.");
    }

    private void EnsureResources(int width, int height)
    {
        if (depthMaterial == null)
        {
            depthMaterial = CreateMaterial("Hidden/Internal-Colored", "Selection depth");
            depthMaterial.SetColor("_Color", Color.clear);
            depthMaterial.SetInt("_SrcBlend", (int)BlendMode.One);
            depthMaterial.SetInt("_DstBlend", (int)BlendMode.Zero);
            maskMaterial = new Material(depthMaterial) { name = "Selection mask", color = Color.white };

            stencilMaterial = CreateMaterial("UI/Default", "Selection stencil");
            stencilMaterial.EnableKeyword("UNITY_UI_ALPHACLIP");
            outlineMaterial = new Material(stencilMaterial) { name = "Selection outline" };
            stencilMaterial.SetInt("_Stencil", 1);
            stencilMaterial.SetInt("_StencilOp", (int)StencilOp.Replace);
            stencilMaterial.SetInt("_ColorMask", 0);
            outlineMaterial.SetInt("_StencilComp", (int)CompareFunction.Equal);
        }

        if (mask != null && outline != null && mask.width == width && mask.height == height &&
            mask.IsCreated() && outline.IsCreated()) return;

        ReleaseTargets();
        mask = CreateTarget("Map Builder selection mask", width, height, stencil: false);
        outline = CreateTarget("Map Builder selection outline", width, height, stencil: true);
        // The materials are created together and retained until the outline is disposed.
        stencilMaterial!.mainTexture = mask;
        outlineMaterial!.mainTexture = mask; // Created alongside stencilMaterial above.
    }

    private static Material CreateMaterial(string shaderName, string name)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null || !shader.isSupported) throw new InvalidOperationException($"Shader {shaderName} is unavailable.");
        return new Material(shader) { name = name };
    }

    private static RenderTexture CreateTarget(string name, int width, int height, bool stencil)
    {
        GraphicsFormat depth = GraphicsFormatUtility.GetDepthStencilFormat(24, stencil ? 8 : 0);
        if (depth == GraphicsFormat.None) throw new InvalidOperationException($"No depth format for {name}.");
        RenderTextureDescriptor descriptor = new(width, height, GraphicsFormat.R8G8B8A8_UNorm, 0)
        {
            depthStencilFormat = depth
        };
        RenderTexture target = new(descriptor) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        if (target.Create()) return target;
        Object.Destroy(target);
        throw new InvalidOperationException($"Could not create {name} ({width} × {height}).");
    }

    private void ReleaseTargets()
    {
        if (mask != null)
        {
            mask.Release();
            Object.Destroy(mask);
        }
        if (outline != null)
        {
            outline.Release();
            Object.Destroy(outline);
        }
        mask = null;
        outline = null;
    }

    public void Dispose()
    {
        ReleaseTargets();
        if (depthMaterial != null) Object.Destroy(depthMaterial);
        if (maskMaterial != null) Object.Destroy(maskMaterial);
        if (stencilMaterial != null) Object.Destroy(stencilMaterial);
        if (outlineMaterial != null) Object.Destroy(outlineMaterial);
    }
}
