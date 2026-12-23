using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

/// <summary>
/// Copies stock renderers and solid collision without loading campaign behaviour into the workspace.
/// </summary>
internal sealed partial class StockGeometry
{
    private sealed record Part(Transform Source, Mesh? Mesh, Material[] Materials, Collider[] Colliders, Part[] Children,
        Material[]? PlantMaterials, LineRenderer? Line = null, int? CollisionLayer = null, bool RobotLight = false);

    private readonly Part root;
    private readonly Dictionary<Transform, ShipWall> shipWalls;
    private readonly bool boundsCollision;
    private readonly bool mirrorX;
    private readonly Vector3 pivotOffset;
    private readonly Quaternion orientation;
    private readonly bool hasSolidParts;
    private readonly bool permanentlyOpen;
    internal Vector3 Scale { get; }
    internal Bounds Bounds { get; }
    internal float FloorSupport { get; }
    internal Gate? GateSource { get; }
    internal bool HasSourceColliders => hasSolidParts;

    private StockGeometry(Part root, Vector3 scale, Bounds bounds, bool boundsCollision, bool mirrorX,
        Vector3 pivotOffset, Quaternion orientation, Gate? gate, bool hasSolidParts, float floorSupport,
        Dictionary<Transform, ShipWall> shipWalls, bool permanentlyOpen)
    {
        this.root = root;
        this.shipWalls = shipWalls;
        this.boundsCollision = boundsCollision;
        this.mirrorX = mirrorX;
        this.pivotOffset = pivotOffset;
        this.orientation = orientation;
        Scale = scale;
        Bounds = new Bounds(Reflect(bounds.center), bounds.size);
        FloorSupport = floorSupport;
        GateSource = gate;
        this.hasSolidParts = hasSolidParts;
        this.permanentlyOpen = permanentlyOpen;
    }

    internal static StockGeometry? Read(Transform source, StockAsset asset, bool editor = false)
    {
        string[] details = asset.Details;
        if (editor && asset.Id == StockCatalog.DockId)
        {
            details = [.. details, .. ((string[])["Content/RefillingTerminalFuel", "Content/RefillingTerminalOxygen"])
                .Where(path => source.Find(path) != null)];
        }
        if (asset.NativeOriginal && (asset.OriginalItem != source.TryGetComponent(out Grabbable _) ||
            (source.gameObject.scene.IsValid() ? !StockStationSource.IsNativeSource(source) : !asset.OriginalItem))) return null;
        bool original = asset.Collision == StockCollision.Source && !asset.NativeOriginal;
        // The Fuel fence leaves put their physical shape under the interaction mesh.
        Transform? fenceCollider = original && asset.OriginalFenceGate ? source.Find("Collider") : null;
        Transform anchor = source;
        for (int level = 0; level < asset.OriginalParentLevels; level++)
        {
            if (anchor.parent == null) return null;
            anchor = anchor.parent;
        }
        Vector3 scale = anchor.lossyScale;
        scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        if (scale.x <= 0f || scale.y <= 0f || scale.z <= 0f) return null;

        Material? finish = asset.Material == null ? null : Resources.Load<Material>(asset.Material);
        if (asset.Material != null && finish == null) return null;
        if (asset.MaterialPrefab is { } materialPrefab)
        {
            if (asset.Native) return null;
            GameObject prefab = Resources.Load<GameObject>(materialPrefab);
            if (prefab == null) return null;
            Transform? materialSource = asset.MaterialPrefabChild is { } child ? prefab.transform.Find(child) : prefab.transform;
            if (materialSource == null || !materialSource.TryGetComponent(out MeshRenderer renderer)) return null;
            finish = renderer.sharedMaterial;
            if (finish == null) return null;
        }
        foreach (string path in details)
        {
            if (source.Find(path) == null) return null;
        }

        var plantMaterials = StockCatalog.HasPlant(asset.Id) || asset.NativeOriginal
            ? StationPropBindings.MaturePlantMaterials(source) : [];
        var emptyFood = asset.OriginalItem ? StationPropBindings.ReadEmptyFood(source) : default;
        Bounds? bounds = null;
        float colliderBottom = float.PositiveInfinity;
        int colliders = 0;
        bool shipRoom = StockCatalog.IsShipRoom(asset.Id);
        var shipWalls = new Dictionary<Transform, ShipWall>();
        bool boundsCollision = asset.Collision == StockCollision.BoundsBox;
        Matrix4x4 rootMatrix = Matrix4x4.TRS(asset.Offset, asset.Orientation, Vector3.one);
        Part? root = ReadPart(anchor, rootMatrix, "", asset.NativeOriginal && anchor == source);
        if (asset.NativeOriginal)
        {
            // Light-only and UI-only rigs still need a selectable module.
            root ??= new Part(anchor, null, [], [], [], null);
            bounds ??= new Bounds(Vector3.zero, Vector3.one * 0.125f);
        }
        if (root == null || bounds is not { } measuredBounds) return null;
        if (asset.Collision == StockCollision.Compound ? colliders == 0 :
            !boundsCollision && asset.Collision != StockCollision.Source && (root.Mesh == null || !root.Colliders.Any(MatchesRootCollider))) return null;

        Gate? gate = null;
        if (asset.Id == StockCatalog.DoorId)
        {
            EntryDetector detector = source.GetComponentInChildren<EntryDetector>(true);
            if (detector != null) gate = detector.Door;
        }
        else if ((asset.Id is StockCatalog.DockId or StockCatalog.BoardingHatchId or StockCatalog.DockedHatchId) &&
            source.TryGetComponent(out Docker docker))
        {
            gate = docker.Door;
        }
        if ((asset.Id is StockCatalog.DoorId or StockCatalog.DockId or StockCatalog.BoardingHatchId or StockCatalog.DockedHatchId) &&
            (gate == null || gate.transform.parent != source)) return null;

        return new StockGeometry(root, scale, measuredBounds, boundsCollision, asset.MirrorX,
            asset.Offset, asset.Orientation, gate, colliders > 0, Mathf.Min(measuredBounds.min.y, colliderBottom), shipWalls,
            asset.Id == StockCatalog.DockedHatchId);

        bool MatchesRootCollider(Collider collider) => asset.Collision switch
        {
            StockCollision.Box => collider is BoxCollider,
            StockCollision.OpenMesh => collider is MeshCollider mesh && !mesh.convex,
            StockCollision.ConvexMesh => collider is MeshCollider mesh && mesh.convex,
            _ => false
        };

        Part? ReadPart(Transform node, Matrix4x4 toRoot, string path, bool subtree = false, bool wallVariant = false)
        {
            Mesh? mesh = null;
            Material[] materials = [];
            Collider[] solid = [];
            LineRenderer? line = null;
            bool isRobotLight = StockCatalog.HasRobotLight(asset.Id) &&
                node.name == "Light" && node.parent != null && node.parent.name == "EyeAnchor";
            plantMaterials.TryGetValue(node, out Material[]? mature);
            bool insideSource = node == source || subtree || !original && !asset.NativeOriginal;
            if (insideSource && StockCatalog.SourceMesh(node) is MeshFilter filter && filter != null)
            {
                MeshRenderer renderer = node.GetComponent<MeshRenderer>();
                if (original || renderer.enabled || mature != null)
                {
                    mesh = emptyFood.Mesh != null && filter == emptyFood.Filter ? emptyFood.Mesh : filter.sharedMesh;
                    materials = renderer.sharedMaterials;
                }
            }
            if (mesh != null)
            {
                if (finish != null && (node == source || asset.MaterialPrefab != null)) materials = [finish];
                Bounds local = mesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = new((corner & 1) == 0 ? local.min.x : local.max.x,
                        (corner & 2) == 0 ? local.min.y : local.max.y, (corner & 4) == 0 ? local.min.z : local.max.z);
                    point = toRoot.MultiplyPoint3x4(point);
                    Bounds total = bounds ?? new Bounds(point, Vector3.zero);
                    total.Encapsulate(point);
                    bounds = total;
                }
            }
            if (insideSource && node.TryGetComponent(out LineRenderer sourceLine) && sourceLine.enabled)
            {
                line = sourceLine;
                for (int i = 0; i < line.positionCount; i++)
                {
                    Vector3 point = line.GetPosition(i);
                    if (line.useWorldSpace) point = node.InverseTransformPoint(point);
                    point = toRoot.MultiplyPoint3x4(point);
                    var width = Vector3.one * line.widthMultiplier;
                    Bounds total = bounds ?? new Bounds(point, width);
                    total.Encapsulate(new Bounds(point, width));
                    bounds = total;
                }
            }
            if (!boundsCollision && (node == fenceCollider ||
                insideSource && (mesh != null || wallVariant || Array.IndexOf(details, path) >= 0)))
            {
                solid = node.GetComponents<Collider>();
                int count = 0;
                foreach (Collider collider in solid)
                {
                    if (collider.enabled && !collider.isTrigger &&
                        (collider is BoxCollider || collider is MeshCollider shape && shape.sharedMesh != null))
                        solid[count++] = collider;
                }
                if (count != solid.Length) Array.Resize(ref solid, count);
                colliders += solid.Length;
                foreach (Collider collider in solid)
                {
                    Bounds shape = collider is BoxCollider box ? new Bounds(box.center, box.size) :
                        ((MeshCollider)collider).sharedMesh.bounds;
                    Vector3 half = shape.extents;
                    float bottom = toRoot.MultiplyPoint3x4(shape.center).y -
                        (Mathf.Abs(toRoot.m10) * half.x + Mathf.Abs(toRoot.m11) * half.y + Mathf.Abs(toRoot.m12) * half.z);
                    colliderBottom = Mathf.Min(colliderBottom, bottom);
                }
            }

            List<Part>? children = null;
            for (int index = 0; index < node.childCount; index++)
            {
                Transform child = node.GetChild(index);
                if (child == emptyFood.Content) continue;
                string childPath = details.Length == 0 ? "" : path.Length == 0 ? child.name : path + "/" + child.name;
                bool whole = false;
                if (original || asset.NativeOriginal && !subtree)
                {
                    bool pane = asset.OriginalWindowGlass && node == source &&
                        child.name == "Glass" && child.gameObject.activeSelf;
                    if (!pane && child != fenceCollider && child != source && !source.IsChildOf(child)) continue;
                    whole = pane || asset.NativeOriginal && child == source;
                }
                else if (asset.NativeOriginal && subtree)
                {
                    whole = true;
                    if (OriginalStationVisibility.IsVariant(child)) continue;
                    if (!child.gameObject.activeSelf && !plantMaterials.ContainsKey(child)) continue;
                }
                else
                {
                    whole = subtree || Array.IndexOf(details, childPath) >= 0;
                    if (!whole && !HasDescendant(details, childPath))
                        continue;
                    bool keepRobotLight = StockCatalog.HasRobotLight(asset.Id) &&
                        child.name == "Light" && node.name == "EyeAnchor";
                    if (subtree && (OriginalStationVisibility.IsVariant(child) || (!child.gameObject.activeSelf && !keepRobotLight)))
                        continue;
                }
                Matrix4x4 local = Matrix4x4.TRS(child.localPosition, child.localRotation, child.localScale);
                if (ReadPart(child, toRoot * local, childPath, whole) is { } part)
                    (children ??= []).Add(part);
            }

            if (shipRoom && !subtree && children is { Count: 1 } && node.TryGetComponent(out RoomWall _))
            {
                // Foot support and preview framing use the catalog hull.
                var measurements = (bounds, colliderBottom, colliders);
                Part stockWall = children[0];
                var variants = new Dictionary<ShipWallStyle, Part?>();
                foreach (Transform child in node)
                {
                    ShipWallStyle style = WallStyle(child.name);
                    if (child == stockWall.Source || style == ShipWallStyle.Default || variants.ContainsKey(style)) continue;
                    Matrix4x4 local = Matrix4x4.TRS(child.localPosition, child.localRotation, child.localScale);
                    Part? variant = ReadPart(child, toRoot * local, path + "/" + child.name, subtree: true, wallVariant: true);
                    if (style == ShipWallStyle.Open ? variant == null : variant != null)
                        variants.Add(style, variant);
                }
                (bounds, colliderBottom, colliders) = measurements;
                if (variants.Count > 0)
                {
                    string side = WallSide(node, stockWall.Source, toRoot);
                    var slot = new ShipWallSlot(WallSlotId(asset, source, node, stockWall.Source, side), side,
                        WallStyle(stockWall.Source.name), variants.Keys.OrderBy(style => style).ToArray());
                    shipWalls.Add(node, new ShipWall(slot, variants));
                }
            }

            return mesh != null || line != null || solid.Length > 0 || children != null
                ? new Part(node, mesh, materials, solid, children?.ToArray() ?? [], mature, line,
                    node == fenceCollider ? node.gameObject.layer : null, isRobotLight) : null;
        }
    }

    private static bool HasDescendant(string[] details, string path)
    {
        foreach (string detail in details)
            if (detail.Length > path.Length && detail[path.Length] == '/' && detail.StartsWith(path, StringComparison.Ordinal))
                return true;
        return false;
    }

    private Vector3 Reflect(Vector3 value) => mirrorX ? new Vector3(-value.x, value.y, value.z) : value;

    internal bool TryCollectShellInstances(Pose pose, Vector3 scale, IReadOnlyDictionary<string, ShipWallStyle>? walls,
        Func<Mesh, Material[], bool> canMerge, List<(Material Material, CombineInstance Instance)> output)
    {
        if (GateSource != null) return false;
        output.Clear();
        Matrix4x4 moduleMatrix = Matrix4x4.TRS(pose.position, pose.rotation, Reflect(scale));
        if (pivotOffset != Vector3.zero || orientation != Quaternion.identity)
            moduleMatrix *= Matrix4x4.TRS(pivotOffset, orientation, Vector3.one);
        return Collect(root, moduleMatrix);

        bool Collect(Part part, Matrix4x4 toLayout)
        {
            if (part.Line != null) return false;
            if (part.Mesh != null)
            {
                Material[] mats = part.PlantMaterials is { Length: > 0 } mature ? [mature[0]] : part.Materials;
                if (!canMerge(part.Mesh, mats)) return false;
                for (int sub = 0; sub < mats.Length; sub++)
                {
                    output.Add((mats[sub], new CombineInstance
                    {
                        mesh = part.Mesh,
                        subMeshIndex = sub,
                        transform = toLayout
                    }));
                }
            }
            if (walls != null && shipWalls.TryGetValue(part.Source, out ShipWall? wall) &&
                walls.TryGetValue(wall.Slot.Id, out ShipWallStyle style) && wall.Variants.TryGetValue(style, out Part? variant))
            {
                if (variant == null) return true;
                return CollectChild(variant, toLayout);
            }
            foreach (Part child in part.Children)
            {
                if (!CollectChild(child, toLayout)) return false;
            }
            return true;
        }

        bool CollectChild(Part child, Matrix4x4 parentToLayout)
        {
            Matrix4x4 local = Matrix4x4.TRS(child.Source.localPosition, child.Source.localRotation, child.Source.localScale);
            return Collect(child, parentToLayout * local);
        }
    }

    internal void ApplyVisual(GameObject instance, Vector3 scale, bool solid = false, StationPlant plant = StationPlant.Pink,
        bool pickable = false, IReadOnlyDictionary<string, ShipWallStyle>? walls = null, bool robotLight = true)
    {
        // The asset ID stores handedness so station files retain positive scale.
        instance.transform.localScale = Reflect(scale);
        GameObject targetRoot = instance;
        if (pivotOffset != Vector3.zero || orientation != Quaternion.identity)
        {
            targetRoot = new GameObject("Normalized") { layer = instance.layer };
            targetRoot.transform.SetParent(instance.transform, false);
            targetRoot.transform.SetLocalPositionAndRotation(pivotOffset, orientation);
        }
        Build(root, targetRoot);
        if ((solid && boundsCollision) || (pickable && !hasSolidParts))
        {
            BoxCollider box = instance.AddComponent<BoxCollider>();
            box.center = Reflect(Bounds.center);
            box.size = Vector3.Max(Bounds.size, Vector3.one * 0.015625f);
        }

        void Build(Part part, GameObject target)
        {
            if (part.RobotLight && !robotLight) return;
            // Adding a MeshCollider can cook an existing MeshFilter's render mesh before we
            // assign the authored collision mesh. Attach the renderers after the colliders.
            if (solid)
            {
                foreach (Collider collider in part.Colliders)
                {
                    // Reuse the open triangle collision so an interior ray can reach the panel.
                    // An unreadable convex mesh can still need a new hull cook for editor scaling.
                    if (pickable && collider is MeshCollider shape && shape != null && shape.convex && !shape.sharedMesh.isReadable)
                    {
                        Bounds bounds = shape.sharedMesh.bounds;
                        BoxCollider picking = target.AddComponent<BoxCollider>();
                        picking.center = bounds.center;
                        picking.size = Vector3.Max(bounds.size, Vector3.one * 0.015625f);
                    }
                    else CopyCollider(target, collider);
                }
            }
            if (part.Mesh != null && (part.PlantMaterials == null || plant != StationPlant.None))
            {
                target.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                int plantIndex = (int)plant - 1;
                target.AddComponent<MeshRenderer>().sharedMaterials =
                    part.PlantMaterials is { } mature && plantIndex >= 0 && plantIndex < mature.Length
                        ? [mature[plantIndex]] : part.Materials;
            }
            if (part.Line != null) CopyLine(part.Line, target);
            if (walls != null && shipWalls.TryGetValue(part.Source, out ShipWall? wall) &&
                walls.TryGetValue(wall.Slot.Id, out ShipWallStyle style) && wall.Variants.TryGetValue(style, out Part? variant))
            {
                if (variant != null) BuildChild(variant, target);
                return;
            }
            foreach (Part child in part.Children) BuildChild(child, target);
        }

        void BuildChild(Part child, GameObject parent)
        {
            var copy = new GameObject(child.Source.name) { layer = child.CollisionLayer ?? instance.layer };
            copy.transform.SetParent(parent.transform, false);
            copy.transform.SetLocalPositionAndRotation(child.Source.localPosition, child.Source.localRotation);
            copy.transform.localScale = child.Source.localScale;
            Build(child, copy);
        }
    }

    internal static LineRenderer CopyLine(LineRenderer source, GameObject instance)
    {
        var copy = instance.AddComponent<LineRenderer>();
        var points = new Vector3[source.positionCount];
        source.GetPositions(points);
        if (source.useWorldSpace)
            for (int i = 0; i < points.Length; i++) points[i] = source.transform.InverseTransformPoint(points[i]);
        copy.useWorldSpace = false;
        copy.positionCount = points.Length;
        copy.SetPositions(points);
        copy.sharedMaterials = source.sharedMaterials;
        copy.colorGradient = source.colorGradient;
        copy.widthCurve = source.widthCurve;
        copy.widthMultiplier = source.widthMultiplier;
        copy.textureMode = source.textureMode;
        copy.alignment = source.alignment;
        copy.numCapVertices = source.numCapVertices;
        copy.numCornerVertices = source.numCornerVertices;
        copy.loop = source.loop;
        copy.shadowCastingMode = source.shadowCastingMode;
        copy.receiveShadows = source.receiveShadows;
        return copy;
    }

    internal static bool IsShellFloor(Transform part) =>
        part.name.StartsWith("floor", StringComparison.Ordinal) || part.name == "corridor_floor";

    internal static void SetShellRoof(GameObject instance, bool visible)
    {
        Transform shell = instance.transform.Find("RoomPart");
        if (shell == null) return;
        foreach (Transform part in shell)
        {
            if (part.name.StartsWith("ceil", StringComparison.Ordinal)) part.gameObject.SetActive(visible);
        }
    }

    internal void ApplyGateVisual(GameObject instance, bool pickable = false)
    {
        if (GateSource == null) return;
        Dictionary<Transform, Vector3> closed = StationComponentBindings.GateAnchorPositions(GateSource);
        Dictionary<Transform, Vector3> shown = permanentlyOpen
            ? StationComponentBindings.GateAnchorPositions(GateSource, open: true) : closed;
        Bounds? pickBounds = null;
        CopyVisibleMeshes(GateSource.transform, instance.transform, Matrix4x4.identity, pickable);
        if (pickBounds is { } bounds)
        {
            // Wiring rays can select the aperture even when the leaves are open.
            BoxCollider aperture = instance.AddComponent<BoxCollider>();
            aperture.center = bounds.center;
            aperture.size = Vector3.Max(bounds.size, Vector3.one * 0.015625f);
            aperture.isTrigger = true;
        }
        if (permanentlyOpen) return;

        Transform parent = GateSource.transform.parent;
        for (int index = 0; index < parent.childCount; index++)
        {
            Transform child = parent.GetChild(index);
            if (child.name == "Detector") CopyVisibleMeshes(child, instance.transform, Matrix4x4.identity, measure: false);
        }

        void CopyVisibleMeshes(Transform source, Transform parent, Matrix4x4 toModule, bool measure)
        {
            Vector3 position = shown.TryGetValue(source, out Vector3 anchor) ? anchor : source.localPosition;
            if (measure)
            {
                Vector3 closedPosition = closed.TryGetValue(source, out Vector3 resting) ? resting : source.localPosition;
                toModule *= Matrix4x4.TRS(closedPosition, source.localRotation, source.localScale);
            }
            GameObject copy = new(source.name) { layer = instance.layer };
            copy.transform.SetParent(parent, false);
            copy.transform.SetLocalPositionAndRotation(position, source.localRotation);
            copy.transform.localScale = source.localScale;
            if (StockCatalog.SourceMesh(source) is MeshFilter filter && filter != null)
            {
                copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                copy.AddComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
                if (measure)
                {
                    Bounds mesh = filter.sharedMesh.bounds;
                    Bounds total = pickBounds ?? new Bounds(toModule.MultiplyPoint3x4(mesh.center), Vector3.zero);
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 point = new((corner & 1) == 0 ? mesh.min.x : mesh.max.x,
                            (corner & 2) == 0 ? mesh.min.y : mesh.max.y,
                            (corner & 4) == 0 ? mesh.min.z : mesh.max.z);
                        total.Encapsulate(toModule.MultiplyPoint3x4(point));
                    }
                    pickBounds = total;
                }
            }
            for (int index = 0; index < source.childCount; index++)
            {
                Transform child = source.GetChild(index);
                if (child.gameObject.activeSelf && child.name != "PlaceRestrictionArea")
                    CopyVisibleMeshes(child, copy.transform, toModule, measure);
            }
        }
    }

    internal static Collider CopyCollider(GameObject instance, Collider source)
    {
        if (source is BoxCollider box)
        {
            BoxCollider copy = instance.AddComponent<BoxCollider>();
            copy.center = box.center;
            copy.size = box.size;
            copy.isTrigger = box.isTrigger;
            copy.sharedMaterial = box.sharedMaterial;
            return copy;
        }

        var mesh = (MeshCollider)source;
        MeshCollider meshCopy = instance.AddComponent<MeshCollider>();
        meshCopy.cookingOptions = mesh.cookingOptions;
        meshCopy.convex = mesh.convex;
        meshCopy.sharedMesh = mesh.sharedMesh;
        meshCopy.isTrigger = mesh.isTrigger;
        meshCopy.sharedMaterial = mesh.sharedMaterial;
        return meshCopy;
    }
}
