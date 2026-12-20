using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal enum ViewportViewMode { Normal, Lod, Wireframe, Clay }

internal sealed class ViewportShading(GameManager game, Scene gameScene, DraftSceneProjection projection,
    Func<string, GameObject> createChild, Func<bool> hasRoot, Func<bool> needsDetailedDraft) : IDisposable
{
    private ViewportViewMode viewMode = ViewportViewMode.Normal;
    private GameObject? lodPreview;
    private Material? lodTankMaterial;
    private readonly GeneratedMeshes lodPreviewMeshes = new();
    private readonly HashSet<Renderer> lodHiddenRenderers = [];
    private Guid lodPreviewDraftId;
    private int lodPreviewVersion = -1;

    private readonly ViewportWireframe wireframe = new();
    private readonly ViewportClay clay = new();
    private int wireframePruneVersion = -1;
    private int clayPruneVersion = -1;

    internal ViewportViewMode Mode => viewMode;
    internal ViewportWireframe Wireframe => wireframe;
    internal ViewportClay Clay => clay;
    internal void InvalidateDraft() => lodPreviewVersion = -1;

    internal void SetMode(ViewportViewMode next, StationDraft draft, GameObject? preview,
        StockCategory? previewCategory, bool showRoofs, Action refreshComparison)
    {
        if (viewMode == next) return;
        ViewportViewMode previous = viewMode;
        viewMode = next;

        if (previous == ViewportViewMode.Wireframe) wireframe.Clear();
        if (previous == ViewportViewMode.Clay) clay.Clear();

        if (previous == ViewportViewMode.Lod)
        {
            RestoreLodRenderers();
            ClearLodPreview();
        }
        if (next == ViewportViewMode.Lod)
            RefreshLodPreview(draft, showRoofs, refreshComparison, force: true);

        if (next == ViewportViewMode.Wireframe) ApplyWireframeMode(preview, previewCategory);
        if (next == ViewportViewMode.Clay) ApplyClayMode(preview, previewCategory);
        refreshComparison();
    }

    internal void Update(StationDraft draft, bool showRoofs, Action refreshComparison)
    {
        if (viewMode == ViewportViewMode.Lod && (lodPreviewDraftId != draft.Id || lodPreviewVersion != draft.Version))
            RefreshLodPreview(draft, showRoofs, refreshComparison, force: false);
        if (viewMode == ViewportViewMode.Wireframe && wireframePruneVersion != draft.Version)
        {
            wireframe.PruneDestroyed();
            wireframePruneVersion = draft.Version;
        }
        if (viewMode == ViewportViewMode.Clay && clayPruneVersion != draft.Version)
        {
            clay.PruneDestroyed();
            clayPruneVersion = draft.Version;
        }
    }

    internal void RefreshLodPreview(StationDraft draft, bool showRoofs, Action refreshComparison, bool force)
    {
        if (!hasRoot()) return;
        if (!force && lodPreview != null && lodPreviewDraftId == draft.Id && lodPreviewVersion == draft.Version) return;
        lodHiddenRenderers.RemoveWhere(renderer => renderer == null);
        ClearLodPreview();
        if (needsDetailedDraft())
        {
            // A merged shell cannot preview individual pieces being hidden or resized.
            RestoreLodRenderers();
            lodPreviewDraftId = draft.Id;
            lodPreviewVersion = draft.Version;
            return;
        }
        foreach (Instance instance in projection.Instances) ApplyModuleLod(instance.Object, instance.Module.AssetId, showRoofs);
        lodPreview = createChild("Silhouette");
        try
        {
            BuildLodPreview(lodPreview.transform, draft, lodPreviewMeshes, showRoofs);
        }
        catch
        {
            ClearLodPreview();
            viewMode = ViewportViewMode.Normal;
            RestoreLodRenderers();
            refreshComparison();
            throw;
        }
        lodPreviewDraftId = draft.Id;
        lodPreviewVersion = draft.Version;
    }

    internal void BuildLodPreview(Transform parent, StationDraft layout, GeneratedMeshes meshes, bool showRoofs)
    {
        CampaignLodBindings.LodPalette palette = CampaignLodBindings.ReadLodMaterials(game, null);
        if (palette.Barrels != null)
        {
            if (lodTankMaterial == null)
                lodTankMaterial = new Material(palette.Barrels) { name = "Map Builder Tank LOD", color = new Color(0.44f, 0.43f, 0.42f) };
            palette = palette with { Barrels = lodTankMaterial };
        }
        var sources = new Dictionary<string, (StockAsset, Transform, StockGeometry)?>();
        DistantStationLod.BuildVisual(parent, layout.Name, Workspace.Layer, layout, id =>
        {
            if (sources.TryGetValue(id, out var cached)) return cached;
            (StockAsset, Transform, StockGeometry)? resolved = null;
            StockAsset? asset = projection.AssetFor(id);
            if (asset != null)
            {
                Transform? source = StockCatalog.Resolve(gameScene, asset, StockStationDefaults.Find);
                StockGeometry? stock = projection.ResolveGeometry(asset, source);
                if (source != null && stock != null) resolved = (asset, source, stock);
            }
            sources.Add(id, resolved);
            return resolved;
        }, palette, meshes, editorPreview: true, showRoofs: showRoofs);
    }

    private void ClearLodPreview()
    {
        if (lodPreview != null)
        {
            lodPreview.SetActive(false);
            Object.Destroy(lodPreview);
            lodPreview = null;
        }
        lodPreviewMeshes.Release();
        lodPreviewDraftId = Guid.Empty;
        lodPreviewVersion = -1;
    }

    internal void RestoreLodRenderers()
    {
        foreach (Renderer renderer in lodHiddenRenderers)
            if (renderer != null) renderer.enabled = true;
        lodHiddenRenderers.Clear();
    }

    private void HideForLod(GameObject target)
    {
        if (target == null) return;
        using var lease = UnityEngine.Pool.ListPool<Renderer>.Get(out var renderers);
        target.GetComponentsInChildren(true, renderers);
        foreach (Renderer renderer in renderers)
        {
            if (!renderer.enabled) continue;
            lodHiddenRenderers.Add(renderer);
            renderer.enabled = false;
        }
    }

    internal void ApplyModuleLod(GameObject target, string assetId, bool showRoofs)
    {
        if (!needsDetailedDraft() &&
            (showRoofs || projection.AssetFor(assetId) is { } asset && DistantStationLod.ReplacesInCutaway(asset)))
            HideForLod(target);
    }

    internal void ApplyModuleWireframe(GameObject target, StockAsset? asset)
    {
        StockCategory category = asset != null ? OriginalStationVisuals.Category(asset) : StockCategory.Prop;
        bool detail = asset != null && OriginalStationVisuals.IsOriginal(asset) &&
            category is StockCategory.Prop or StockCategory.Furniture or StockCategory.Storage or StockCategory.Lighting or StockCategory.Trim;
        wireframe.Apply(target, category, hideDetail: asset != null && OriginalStationVisuals.OmitWireframeDetail(asset),
            simplified: detail);
    }

    private void ApplyWireframeMode(GameObject? preview, StockCategory? previewCategory)
    {
        foreach (Instance instance in projection.Instances)
        {
            StockAsset? asset = projection.AssetFor(instance.Module.AssetId);
            ApplyModuleWireframe(instance.Object, asset);
        }
        if (preview != null && previewCategory is { } category)
            wireframe.Apply(preview, category);
    }

    internal void ApplyModuleClay(GameObject target, StockAsset? asset)
    {
        StockCategory category = asset != null ? OriginalStationVisuals.Category(asset) : StockCategory.Prop;
        clay.Apply(target, category);
    }

    private void ApplyClayMode(GameObject? preview, StockCategory? previewCategory)
    {
        foreach (Instance instance in projection.Instances)
        {
            StockAsset? asset = projection.AssetFor(instance.Module.AssetId);
            ApplyModuleClay(instance.Object, asset);
        }
        if (preview != null && previewCategory is { } category)
            clay.Apply(preview, category);
    }

    public void Dispose()
    {
        ClearLodPreview();
        if (lodTankMaterial != null) Object.Destroy(lodTankMaterial);
        RestoreLodRenderers();
        wireframe.Dispose();
        clay.Dispose();
        viewMode = ViewportViewMode.Normal;
    }
}
