using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;

/// <summary>
/// Untextured category-colored clay shading for inspecting geometry, contact, and room silhouettes.
/// </summary>
internal sealed class ViewportClay : IDisposable
{
    private readonly Dictionary<StockCategory, Material> categoryMaterials = [];
    private readonly Dictionary<Renderer, Material[]> savedMaterials = [];

    private Material? MaterialFor(StockCategory category)
    {
        if (categoryMaterials.TryGetValue(category, out Material? existing) && existing != null)
            return existing;
        Color tint = category switch
        {
            StockCategory.Wall or StockCategory.Room => new Color(0.36f, 0.42f, 0.48f, 1f),
            StockCategory.Window => new Color(0.50f, 0.68f, 0.78f, 1f),
            StockCategory.Floor => new Color(0.28f, 0.34f, 0.40f, 1f),
            StockCategory.Ceiling => new Color(0.32f, 0.38f, 0.44f, 1f),
            StockCategory.Doorway or StockCategory.Dock => new Color(0.76f, 0.63f, 0.42f, 1f),
            StockCategory.Lighting => new Color(0.86f, 0.84f, 0.64f, 1f),
            StockCategory.Furniture => new Color(0.75f, 0.64f, 0.52f, 1f),
            StockCategory.Storage => new Color(0.55f, 0.67f, 0.72f, 1f),
            StockCategory.Trim or StockCategory.Ships => new Color(0.39f, 0.56f, 0.58f, 1f),
            _ => new Color(0.72f, 0.59f, 0.46f, 1f)
        };
        Shader? shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return null;
        Material mat = new(shader) { name = $"MapBuilder Clay {category}", color = tint };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.08f);
        if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
        categoryMaterials[category] = mat;
        return mat;
    }

    internal void Apply(GameObject target, StockCategory category)
    {
        if (target == null) return;
        Material? clay = MaterialFor(category);
        if (clay == null) return;

        using var lease = UnityEngine.Pool.ListPool<Renderer>.Get(out var renderers);
        target.GetComponentsInChildren(true, renderers);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer is not MeshRenderer) continue;
            if (renderer.gameObject.name == ViewportWireframe.OverlayName) continue;
            if (savedMaterials.ContainsKey(renderer)) continue;
            Material[] original = renderer.sharedMaterials;
            savedMaterials.Add(renderer, original);
            Material[] replacement = new Material[Math.Max(1, original.Length)];
            Array.Fill(replacement, clay);
            renderer.sharedMaterials = replacement;
        }
    }

    internal void PruneDestroyed()
    {
        var destroyed = new List<Renderer>();
        foreach (Renderer renderer in savedMaterials.Keys)
            if (!renderer) destroyed.Add(renderer!); // Dictionary keys are managed objects even after Unity destroys them.
        foreach (Renderer renderer in destroyed) savedMaterials.Remove(renderer);
    }

    internal void Forget(Transform root)
    {
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            savedMaterials.Remove(renderer);
    }

    internal void Clear()
    {
        foreach (var (renderer, original) in savedMaterials)
        {
            if (renderer != null) renderer.sharedMaterials = original;
        }
        savedMaterials.Clear();
    }

    public void Dispose()
    {
        Clear();
        foreach (Material mat in categoryMaterials.Values)
        {
            if (mat != null) Object.Destroy(mat);
        }
        categoryMaterials.Clear();
    }
}
