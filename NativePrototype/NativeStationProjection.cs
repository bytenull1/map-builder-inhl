using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MapBuilder;

internal sealed class NativeStationProjection
{
    private readonly Dictionary<Guid, Transform> modules = [];
    private readonly Dictionary<Collider, (Guid Id, string Title)> furniture = [];
    private readonly List<NativePreviewGate> gates = [];
    private NativePreviewGate? collarGate;
    internal int Renderers { get; private set; }

    internal NativeStationProjection(Scene scene, Transform root, StationDraft draft, IReadOnlyList<StockAsset> catalog,
        Guid? airlock, Action<string> log)
    {
        var sources = new Dictionary<string, (StockAsset? Asset, Transform? Source)>(StringComparer.Ordinal);
        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (StationModule module in draft.Modules.Values)
        {
            if (!sources.TryGetValue(module.AssetId, out var entry))
            {
                StockAsset? asset = StockCatalog.Find(catalog, module.AssetId);
                entry = (asset, asset == null ? null : StockCatalog.Resolve(scene, asset));
                sources.Add(module.AssetId, entry);
            }
            if (entry.Asset is not { } found || entry.Source == null)
            {
                missing.Add(module.AssetId);
                continue;
            }

            var placement = new GameObject(found.Name);
            placement.transform.SetParent(root, false);
            modules.Add(module.Id, placement.transform);
            Apply(module);
            var geometry = new GameObject("Geometry");
            geometry.transform.SetParent(placement.transform, false);
            geometry.transform.SetLocalPositionAndRotation(found.Offset, found.Orientation);
            Vector3 scale = entry.Source.lossyScale;
            geometry.transform.localScale = new Vector3(Mathf.Abs(scale.x) * (found.MirrorX ? -1f : 1f),
                Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            Material? finish = found.Material != null ? Resources.Load<Material>(found.Material) : null;
            int before = Renderers;
            bool selectedCollar = module.Id == airlock && module.AssetId == StockCatalog.DockId;
            bool isGate = selectedCollar || module.AssetId is StockCatalog.DoorId or StockCatalog.BoardingHatchId;
            Dictionary<Transform, Transform>? copies = isGate ? [] : null;
            CopyMeshes(entry.Source, geometry, finish, found, copies, rootNode: true);
            if (Renderers == before) missing.Add(module.AssetId);
            if (isGate)
            {
                Gate? stock = FindGate(entry.Source);
                if (stock != null && copies != null && NativePreviewGate.Copy(stock, copies) is { } gate)
                {
                    gates.Add(gate);
                    if (selectedCollar) collarGate = gate;
                }
                else
                    missing.Add(found.Id + " (moving leaves)");
            }
            if (found.Category is StockCategory.Furniture or StockCategory.Storage)
            {
                foreach (Collider collider in geometry.GetComponentsInChildren<Collider>(true))
                    furniture.Add(collider, (module.Id, found.Name));
            }
        }

        foreach (StationRoom room in draft.Rooms.Values)
        {
            if (room.DetectionBoxes is { Count: > 0 } boxes)
            {
                foreach (Bounds box in boxes) AddFloor(box);
            }
            else AddFloor(room.Bounds);
        }
        if (missing.Count > 0) log($"Preview asset unavailable: {string.Join(", ", missing)}");
        if (Renderers == 0) throw new InvalidOperationException("No stock geometry was resolved for this station.");

        void AddFloor(Bounds bounds)
        {
            // The catalog includes hollow dock sections. Use room detection bounds for a walkable base.
            const float thickness = 0.1f;
            var floor = new GameObject("Walkthrough room floor");
            floor.transform.SetParent(root, false);
            var collider = floor.AddComponent<BoxCollider>();
            collider.center = new Vector3(bounds.center.x, bounds.min.y - thickness / 2f, bounds.center.z);
            collider.size = new Vector3(bounds.size.x, thickness, bounds.size.z);
        }
    }

    internal void Apply(StationModule module)
    {
        if (!modules.TryGetValue(module.Id, out Transform target)) return;
        target.SetLocalPositionAndRotation(module.Pose.position, module.Pose.rotation);
        target.localScale = module.Scale;
    }

    private static Gate? FindGate(Transform source)
    {
        if (source.TryGetComponent(out Docker docker)) return docker.Door;
        EntryDetector detector = source.GetComponentInChildren<EntryDetector>(true);
        return detector == null ? null : detector.Door;
    }

    internal bool HasCollarGate => collarGate != null;

    internal void UpdateGates(Vector3 walker, bool latched)
    {
        bool moved = false;
        foreach (NativePreviewGate gate in gates)
            moved |= latched && gate == collarGate ? gate.SetOpen(true) : gate.Update(walker);
        if (moved) Physics.SyncTransforms();
    }

    internal void OpenGates()
    {
        foreach (NativePreviewGate gate in gates) gate.SetOpen(true);
    }

    internal string? RotateFurniture(Collider collider, HashSet<Guid> edited)
    {
        if (!furniture.TryGetValue(collider, out var item) ||
            !modules.TryGetValue(item.Id, out Transform target)) return null;
        target.localRotation = Quaternion.Euler(0f, 15f, 0f) * target.localRotation;
        edited.Add(item.Id);
        Physics.SyncTransforms();
        return item.Title;
    }

    private void CopyMeshes(Transform source, GameObject target, Material? finish, StockAsset asset,
        Dictionary<Transform, Transform>? copies, bool rootNode)
    {
        copies?.Add(source, target.transform);
        if (source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null &&
            source.TryGetComponent(out MeshRenderer renderer))
        {
            Mesh mesh = filter.sharedMesh;
            target.AddComponent<MeshFilter>().sharedMesh = mesh;
            target.AddComponent<MeshRenderer>().sharedMaterials = finish != null ? [finish] : renderer.sharedMaterials;
            Renderers++;
            if (asset.Category is StockCategory.Wall or StockCategory.Window or StockCategory.Doorway &&
                asset.Collision is StockCollision.OpenMesh or StockCollision.Compound &&
                copies == null)
            {
                // A box over an airlock shell blocks the opening.
                target.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            else if (asset.Category is StockCategory.Floor or StockCategory.Wall or StockCategory.Furniture
                or StockCategory.Storage or StockCategory.Window)
            {
                var box = target.AddComponent<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
            }
        }
        if (rootNode && asset.Collision == StockCollision.Source && !asset.NativeOriginal) return;

        for (int i = 0; i < source.childCount; i++)
        {
            Transform child = source.GetChild(i);
            if (!child.gameObject.activeSelf) continue;
            var part = new GameObject(child.name);
            part.transform.SetParent(target.transform, false);
            part.transform.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
            part.transform.localScale = child.localScale;
            CopyMeshes(child, part, finish, asset, copies, rootNode: false);
        }
    }
}
