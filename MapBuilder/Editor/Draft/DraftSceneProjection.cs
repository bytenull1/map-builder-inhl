using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed record Instance(GameObject Object, StationModule Module, Collider[] Colliders);

internal sealed class DraftSceneProjection(Scene gameScene, IReadOnlyList<StockAsset> catalog, ManualLogSource log,
    Func<string, GameObject> createChild, Action<GameObject, StockAsset?, StationModule, StationDraft> styleInstance)
{
    private readonly Dictionary<string, (StockGeometry Geometry, StockAsset Asset)> geometry = [];
    private readonly HashSet<string> unavailableAssets = [];
    private readonly Dictionary<Guid, Instance> instances = [];
    private readonly Dictionary<Collider, Guid> pickIds = [];
    private int renderedVersion = -1;
    private bool physicsDirty = true;

    internal IEnumerable<Instance> Instances => instances.Values;
    internal IEnumerable<Instance> WiringTargets(WiringAction action, HashSet<Guid> unpickable)
    {
        foreach (Instance instance in instances.Values)
        {
            StationModule module = instance.Module;
            if (instance.Object.activeSelf && instance.Colliders.Length > 0 && !unpickable.Contains(module.Id) &&
                StationWiring.ShowsTarget(module.AssetId, action)) yield return instance;
        }
    }

    internal bool IsUnavailable(string id) => unavailableAssets.Contains(id);
    internal void RetryImportedAssets()
    {
        unavailableAssets.RemoveWhere(id => id.StartsWith(PrefabPackages.AssetPrefix, StringComparison.Ordinal));
        renderedVersion = -1;
    }
    internal int MissingModules { get; private set; }
    internal StockGeometry? KnownGeometry(string id) => geometry.TryGetValue(id, out var stock) ? stock.Geometry : null;
    internal bool TryGetInstance(Guid id, [NotNullWhen(true)] out Instance? instance) => instances.TryGetValue(id, out instance);
    internal bool TryPick(Collider collider, out Guid id) => pickIds.TryGetValue(collider, out id);

    internal void InvalidatePhysics() => physicsDirty = true;

    internal void PreviewScale(Guid id, Vector3 scale)
    {
        if (!instances.TryGetValue(id, out Instance? instance) || instance.Object == null) return;
        ApplyScale(instance.Object.transform, AssetFor(instance.Module.AssetId), scale);
        InvalidatePhysics();
    }

    private static void ApplyScale(Transform transform, StockAsset? asset, Vector3 scale) =>
        transform.localScale = asset?.MirrorX == true ? new Vector3(-scale.x, scale.y, scale.z) : scale;

    internal void SyncPhysics()
    {
        if (!physicsDirty) return;
        Physics.SyncTransforms();
        physicsDirty = false;
    }

    internal void Clear()
    {
        foreach (Instance instance in instances.Values) DestroyInstance(instance);
        instances.Clear();
        pickIds.Clear();
    }

    internal void Install(IEnumerable<Instance> staged, StationDraft draft)
    {
        foreach (Instance instance in staged) RegisterInstance(instance);
        renderedVersion = draft.Version;
        physicsDirty = true;
        MissingModules = instances.Values.Count(instance => instance.Colliders.Length == 0);
    }

    // A package model can be archived or restored while its geometry is still in use.
    internal StockAsset? AssetFor(string id) =>
        geometry.TryGetValue(id, out var entry) && !entry.Asset.ArchivedPackageModel
            ? entry.Asset : StockCatalog.Find(catalog, id);

    internal string ModuleName(StationModule module) => instances.TryGetValue(module.Id, out Instance? instance) &&
        instance.Colliders.Length > 0 ? instance.Object.name : $"Missing: {module.AssetId}";

    internal StockGeometry? ResolveGeometry(StockAsset asset)
    {
        if (KnownGeometry(asset.Id) is { } result) return result;
        if (unavailableAssets.Contains(asset.Id)) return null;
        return ReadGeometry(asset, StockCatalog.Resolve(gameScene, asset, StockStationDefaults.Find));
    }

    internal StockGeometry? ResolveGeometry(StockAsset asset, Transform? source)
    {
        if (KnownGeometry(asset.Id) is { } result) return result;
        return unavailableAssets.Contains(asset.Id) ? null : ReadGeometry(asset, source);
    }

    private StockGeometry? ReadGeometry(StockAsset asset, Transform? source)
    {
        if (source == null)
        {
            unavailableAssets.Add(asset.Id);
            log.LogWarning($"[assets] {asset.Id} is missing at {asset.Source}.");
            return null;
        }
        StockGeometry? result = StockGeometry.Read(source, asset, editor: true);
        if (result == null)
        {
            unavailableAssets.Add(asset.Id);
            log.LogWarning($"[assets] {asset.Id} could not read its stock geometry, details, or {asset.Collision} collision at {asset.Source}.");
            return null;
        }

        geometry.Add(asset.Id, (result, asset));
        return result;
    }

    internal GameObject CreateVisual(string name, StockGeometry stock, Vector3 scale, bool solid = false,
        StationPlant plant = StationPlant.Pink, Transform? parent = null, IReadOnlyDictionary<string, ShipWallStyle>? walls = null,
        bool robotLight = true)
    {
        GameObject visual = createChild(name);
        if (parent != null) visual.transform.SetParent(parent, false);
        stock.ApplyVisual(visual, scale, solid, plant, pickable: solid, walls: walls, robotLight: robotLight);
        stock.ApplyGateVisual(visual, pickable: solid);
        foreach (MeshRenderer renderer in visual.GetComponentsInChildren<MeshRenderer>())
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        return visual;
    }

    /// <summary>
    /// Update the scene projection after draft edits, including undo and redo.
    /// </summary>
    internal bool Synchronize(StationDraft draft)
    {
        if (renderedVersion == draft.Version) return false;
        foreach (Guid id in instances.Keys.Where(id => !draft.Modules.ContainsKey(id)).ToArray())
        {
            Instance previous = instances[id];
            foreach (Collider collider in previous.Colliders) pickIds.Remove(collider);
            DestroyInstance(previous);
            instances.Remove(id);
        }

        foreach (StationModule module in draft.Modules.Values)
        {
            if (instances.TryGetValue(module.Id, out Instance? previous))
            {
                StockAsset? asset = AssetFor(module.AssetId);
                bool importRecovered = previous.Colliders.Length == 0 && asset?.ImportedSource != null &&
                    !unavailableAssets.Contains(module.AssetId);
                if (previous.Module.Plant != module.Plant || previous.Module.ShipWalls != module.ShipWalls ||
                    previous.Module.RobotLight != module.RobotLight || importRecovered)
                {
                    Instance replacement = CreateInstance(module, draft);
                    foreach (Collider collider in previous.Colliders) pickIds.Remove(collider);
                    DestroyInstance(previous);
                    instances.Remove(module.Id);
                    RegisterInstance(replacement);
                    continue;
                }
                bool changed = previous.Module != module;
                if (changed)
                {
                    if (!previous.Module.Pose.Equals(module.Pose))
                    {
                        Workspace.ApplyPose(previous.Object.transform, module.Pose);
                    }
                    if (!previous.Module.Scale.Equals(module.Scale))
                    {
                        ApplyScale(previous.Object.transform, asset, module.Scale);
                    }
                    instances[module.Id] = previous with { Module = module };
                }
                if (changed || asset != null && OriginalStationVisuals.IsWire(asset.Name))
                    styleInstance(previous.Object, previous.Colliders.Length > 0 ? asset : null, module, draft);
                continue;
            }

            RegisterInstance(CreateInstance(module, draft));
        }

        MissingModules = instances.Values.Count(instance => instance.Colliders.Length == 0);
        renderedVersion = draft.Version;
        physicsDirty = true;
        return true;
    }

    internal Instance CreateInstance(StationModule module, StationDraft draft)
    {
        StockAsset? asset = AssetFor(module.AssetId);
        StockGeometry? stock = asset == null ? null : ResolveGeometry(asset);
        if (asset == null || stock == null)
        {
            GameObject placeholder = createChild($"Missing: {module.AssetId}");
            Workspace.ApplyPose(placeholder.transform, module.Pose);
            styleInstance(placeholder, null, module, draft);
            return new Instance(placeholder, module, []);
        }

        // Unity's lossyScale can differ by a few bits after a stock rotation.
        if (!StockCatalog.HasValidScale(asset, module.Scale, stock.Scale))
            throw new InvalidDataException($"{asset.Name} ({module.Id}) has a modified scale. Restore its stock scale in the prefab.");
        GameObject visual = CreateVisual(asset.Name, stock, asset.UsesStockScale ? stock.Scale : module.Scale,
            solid: true, plant: module.Plant, walls: module.ShipWalls, robotLight: module.EffectiveRobotLight);
        try
        {
            Workspace.ApplyPose(visual.transform, module.Pose);
            styleInstance(visual, asset, module, draft);
            return new Instance(visual, module, visual.GetComponentsInChildren<Collider>(true));
        }
        catch
        {
            visual.SetActive(false);
            Object.Destroy(visual);
            throw;
        }
    }

    private void RegisterInstance(Instance instance)
    {
        instances.Add(instance.Module.Id, instance);
        foreach (Collider collider in instance.Colliders) pickIds.Add(collider, instance.Module.Id);
    }

    internal static void DestroyInstance(Instance instance)
    {
        instance.Object.SetActive(false);
        Object.Destroy(instance.Object);
    }
}
