using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;


internal sealed class StockStationComparison(Camera camera, Vector3 origin,
    Func<string, GameObject> createChild, DraftSceneProjection projection, ViewportWireframe wireframe, ViewportClay clay)
{
    private GameObject? referenceStation;
    private Bounds referenceBounds;
    private GameObject? lodPreview;
    private readonly GeneratedMeshes lodMeshes = new();
    internal bool HasReference => referenceStation != null;
    internal bool IsVisible => referenceStation != null && referenceStation.activeSelf;
    internal void SetVisible(bool visible)
    {
        if (referenceStation != null) referenceStation.SetActive(visible);
    }
    internal Vector3 Offset => referenceStation != null ? referenceStation.transform.localPosition : Vector3.zero;
    internal StationDraft? Layout { get; private set; }
    internal IReadOnlyList<(GameObject Visual, StockAsset Asset, StationModule Module)> Modules { get; private set; } = [];
    internal bool LodFallback { get; private set; }

    internal void Show(StockStationSource stock, StationDraft draft, string label) =>
        Show(label + " · stock", draft, reference => BuildStock(stock, reference));

    internal void Show(StationDraft other, StationDraft draft, string label)
    {
        var modules = new List<(GameObject Visual, StockAsset Asset, StationModule Module)>();
        Show(label + " · reference", draft, reference => BuildPrefab(other, reference, modules));
        Layout = other;
        Modules = modules;
    }

    private void Show(string name, StationDraft draft, Func<GameObject, Bounds?> build)
    {
        GameObject reference = createChild(name);
        Bounds bounds;
        Bounds draftBounds;
        try
        {
            bounds = build(reference) ?? throw new InvalidOperationException($"No comparison geometry was found for {name}.");
            draftBounds = StationGeometryBounds.Footprint(draft, projection.KnownGeometry);
        }
        catch
        {
            reference.SetActive(false);
            Object.Destroy(reference);
            throw;
        }

        Clear();
        referenceStation = reference;
        referenceBounds = bounds;
        PositionReference(reference, draftBounds);
    }

    private Bounds? BuildStock(StockStationSource stock, GameObject reference)
    {
        Transform layout = createChild("Stock geometry").transform;
        layout.SetParent(reference.transform, false);
        layout.SetLocalPositionAndRotation(stock.Layout.position, stock.Layout.rotation);
        Bounds? bounds = null;
        Copy(stock.Content, layout, isRoot: true);
        var attached = stock.Planetoid;
        if (attached != null && attached.gameObject.activeSelf)
        {
            Transform group = CopyTransform(attached.parent, layout);
            Copy(attached, group, includeInFrame: false);
        }
        return bounds;

        void Copy(Transform node, Transform target, bool isRoot = false, bool includeInFrame = true)
        {
            if (!isRoot) target = CopyTransform(node, target);
            if (node.TryGetComponent(out LineRenderer line) && line.enabled)
                Include(StockGeometry.CopyLine(line, target.gameObject).bounds);
            var mesh = StockStationSource.VisibleMesh(node);
            if (mesh != null)
            {
                target.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var copy = target.gameObject.AddComponent<MeshRenderer>();
                copy.sharedMaterials = node.GetComponent<MeshRenderer>().sharedMaterials;
                copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Include(copy.bounds);
            }
            foreach (Transform child in node)
            {
                if (stock.CopyChild(node, child)) Copy(child, target, includeInFrame: includeInFrame);
            }

            void Include(Bounds viewerBounds)
            {
                if (!includeInFrame) return;
                viewerBounds.center -= origin;
                Bounds total = bounds ?? viewerBounds;
                total.Encapsulate(viewerBounds);
                bounds = total;
            }
        }
    }

    private static Transform CopyTransform(Transform source, Transform parent)
    {
        Transform child = new GameObject(source.name) { layer = Workspace.Layer }.transform;
        child.SetParent(parent, false);
        child.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
        child.localScale = source.localScale;
        return child;
    }

    private Bounds? BuildPrefab(StationDraft other, GameObject reference,
        List<(GameObject Visual, StockAsset Asset, StationModule Module)> modules)
    {
        Bounds? bounds = null;
        Bounds? terrainBounds = null;
        foreach (StationModule module in other.Modules.Values)
        {
            StockAsset? asset = projection.AssetFor(module.AssetId);
            StockGeometry? stock = asset != null ? projection.ResolveGeometry(asset) : null;
            if (asset == null || stock == null) continue;
            GameObject visual = projection.CreateVisual(asset.Name, stock,
                asset.UsesStockScale ? stock.Scale : module.Scale, plant: module.Plant, parent: reference.transform,
                walls: module.ShipWalls, robotLight: module.EffectiveRobotLight);
            visual.transform.SetLocalPositionAndRotation(module.Pose.position, module.Pose.rotation);
            modules.Add((visual, asset, module));
            if (OriginalStationVisuals.IsOriginal(asset) && OriginalStationVisuals.IsAsteroid(asset))
                IncludeVisualBounds(visual, ref terrainBounds);
            else IncludeVisualBounds(visual, ref bounds);
        }
        return bounds ?? terrainBounds;
    }

    private void IncludeVisualBounds(GameObject visual, ref Bounds? bounds)
    {
        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>())
        {
            Bounds viewerBounds = renderer.bounds;
            viewerBounds.center -= origin;
            Bounds total = bounds ?? viewerBounds;
            total.Encapsulate(viewerBounds);
            bounds = total;
        }
    }

    internal void Reframe(StationDraft draft)
    {
        if (referenceStation != null)
            PositionReference(referenceStation, StationGeometryBounds.Footprint(draft, projection.KnownGeometry));
    }

    private void PositionReference(GameObject reference, Bounds draftBounds)
    {
        Vector3 offset = Vector3.right * (draftBounds.max.x - referenceBounds.min.x + 6f);
        reference.transform.localPosition = offset;
        draftBounds.Encapsulate(new Bounds(referenceBounds.center + offset, referenceBounds.size));
        Vector3 eye = draftBounds.center + new Vector3(0f, 0.8f, -1f).normalized * (draftBounds.size.magnitude * 0.65f + 7f);
        camera.transform.SetPositionAndRotation(origin + eye, Quaternion.LookRotation(draftBounds.center - eye));
    }

    internal void Clear()
    {
        ClearLod();
        if (referenceStation == null) return;
        wireframe.Forget(referenceStation.transform);
        clay.Forget(referenceStation.transform);
        referenceStation.SetActive(false);
        Object.Destroy(referenceStation);
        referenceStation = null;
        Layout = null;
        Modules = [];
    }

    internal bool TryBuildLod(Action<Transform, StationDraft, GeneratedMeshes> build, ManualLogSource log)
    {
        if (Layout is not { } layout || referenceStation == null) return false;
        lodPreview = createChild("Reference silhouette");
        lodPreview.transform.SetParent(referenceStation.transform, false);
        try
        {
            build(lodPreview.transform, layout, lodMeshes);
            if (lodPreview.GetComponentInChildren<MeshRenderer>() != null) return true;
        }
        catch (Exception error)
        {
            log.LogWarning($"Could not build Compare LOD for '{layout.Name}': {error}");
        }
        ClearLod();
        LodFallback = true;
        return false;
    }

    internal void ClearLod()
    {
        if (lodPreview != null)
        {
            lodPreview.SetActive(false);
            Object.Destroy(lodPreview);
            lodPreview = null;
        }
        lodMeshes.Release();
        LodFallback = false;
    }
}
