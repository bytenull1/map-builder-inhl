using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MapBuilder;

internal enum StockCategory { Floor, Wall, Doorway, Ceiling, Prop, Dock, Window, Room, Furniture, Storage, Lighting, Trim, Ships }
internal enum PropSection { None, Equipment, Plants, Robots, PostersAndDecals, LooseItems, Decorations, ExteriorScenery }
internal enum StockCollision { Box, OpenMesh, ConvexMesh, Compound, BoundsBox, Source }
internal enum StockPickup { None, Native, Geometry }
internal enum ConnectorKind { FloorEdge, Threshold, WallFace, Jamb, CeilingEdge }
/// <summary>
/// An asset-local snap point with a facing rotation and a kind that determines compatibility.
/// </summary>
internal readonly record struct StockConnector(ConnectorKind Kind, Vector3 Position, Quaternion Rotation)
{
    internal StockConnector(ConnectorKind kind, Vector3 position, float yaw)
        : this(kind, position, Quaternion.Euler(0, yaw, 0)) { }

    internal bool Fits(StockConnector other) => Kind switch
    {
        ConnectorKind.FloorEdge => other.Kind is ConnectorKind.FloorEdge or ConnectorKind.Threshold,
        ConnectorKind.Threshold => other.Kind == ConnectorKind.FloorEdge,
        ConnectorKind.WallFace => other.Kind == ConnectorKind.Jamb,
        ConnectorKind.Jamb => other.Kind == ConnectorKind.WallFace,
        ConnectorKind.CeilingEdge => other.Kind == ConnectorKind.CeilingEdge,
        _ => false
    };
}

/// <summary>
/// A catalog entry describing a stock source, its expected root collision, and category-based connectors.
/// </summary>
internal sealed class StockAsset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
    public StockCategory Category { get; set; }
    public PropSection PropSection { get; set; }
    public StockCollision Collision { get; set; }
    public string[] Details { get; set; } = [];
    public bool TileConnectors { get; set; } = true;
    public bool MirrorX { get; set; }
    public string? Material { get; set; }
    public string? MaterialPrefab { get; set; }
    public string? MaterialPrefabChild { get; set; }
    public bool Native { get; set; }
    public bool VisualOnly { get; set; }
    public bool HiddenInBrowser { get; set; }
    public StockPickup PlaytestPickup { get; set; }
    public float[]? PivotOffset { get; set; }
    public float YawOffset { get; set; }
    public float PlacementYaw { get; set; }
    public float[]? PreviewDirection { get; set; }
    public float PreviewRoll { get; set; }
    internal int OriginalParentLevels { get; init; }
    internal Transform? ImportedSource { get; init; }
    internal bool FromPrefabPackage { get; init; }
    internal bool ArchivedPackageModel { get; set; }
    internal bool GrabbableImport { get; init; }
    internal Action<GameObject, Vector3>? BuildImportedCabinet { get; init; }
    [JsonProperty]
    internal bool NativeOriginal { get; init; }
    internal bool OriginalActive { get; init; } = true;
    internal bool StockCanister => StockCatalog.IsStockCanister(Id);
    internal bool TrashPickup => Id is "stock.prop.crushed-can" or "stock.prop.cereal-open" or
        "stock.prop.fish-can-open" or "stock.prop.granola-open" or "stock.prop.meatballs-open" or "stock.prop.juice-open";
    internal bool PersistentItem => GrabbableImport || StockCanister || PlaytestPickup != StockPickup.None ||
        NativeOriginal && OriginalItem;
    internal bool OriginalItem { get; init; }
    internal bool OriginalLocker { get; init; }
    internal bool OriginalPlant { get; init; }
    internal bool OriginalWindowGlass { get; init; }
    internal bool OriginalFenceGate => OriginalParentLevels == 0 && Source is
        "StaticObjects[0]/FuelStationParts[0]/Structures[0]/FenceGate[0]" or
        "StaticObjects[0]/FuelStationParts[0]/Structures[0]/FenceGate%20%281%29[0]";
    internal string? OriginalItemFallback { get; init; }

    internal Vector3 Offset => PivotOffset is { Length: 3 } o ? new Vector3(o[0], o[1], o[2]) : Vector3.zero;
    internal Quaternion Orientation => YawOffset == 0f ? Quaternion.identity : Quaternion.Euler(0f, YawOffset, 0f);

    // The emitting face is local +Y. The same panel can be used on a wall or ceiling.
    internal bool IsDownwardLightPanel(Pose pose) =>
        Id is "stock.lighting.panel" or "stock.lighting.strip" && pose.up.y < -0.9f;

    /// <summary>
    /// Native interactive rigs, doorways, docks, and multi-part room shells require stock scale so
    /// colliders, moving gates, mount points, and docking alignments remain accurate. Static structural,
    /// decorative, trim, shelf, and prop meshes may be freely resized in the Inspector.
    /// </summary>
    internal bool UsesStockScale => BuildImportedCabinet != null ||
        Native && !OriginalFenceGate && !StockCatalog.IsOxygenRobot(Id) &&
        !StationWiring.IsStandaloneControl(Id) && !StockCatalog.IsResizableFurniture(Id) ||
        Category is StockCategory.Doorway or StockCategory.Dock or StockCategory.Room;

    internal StockConnector[] Connectors => !TileConnectors ? [] : Category switch
    {
        StockCategory.Floor => ConnectorPoses.Floor,
        StockCategory.Wall => ConnectorPoses.Wall,
        StockCategory.Doorway => ConnectorPoses.Doorway,
        StockCategory.Ceiling => ConnectorPoses.Ceiling,
        StockCategory.Dock => ConnectorPoses.Dock,
        _ => []
    };

    private static class ConnectorPoses
    {
        private const float HalfTile = StockCatalog.HorizontalStep / 2f;
        internal static readonly StockConnector[] Floor = TileFaces(ConnectorKind.FloorEdge);
        internal static readonly StockConnector[] Wall = TileFaces(ConnectorKind.WallFace);
        internal static readonly StockConnector[] Ceiling = TileFaces(ConnectorKind.CeilingEdge);
        internal static readonly StockConnector[] Dock =
            [new(ConnectorKind.Threshold, Vector3.back * StockCatalog.DockInsideOffset, 180f)];
        internal static readonly StockConnector[] Doorway =
        [
            new(ConnectorKind.Threshold, Vector3.zero, 0f),
            new(ConnectorKind.Threshold, Vector3.zero, 180f),
            new(ConnectorKind.Jamb, new Vector3(HalfTile, 0f, 0f), 90f),
            new(ConnectorKind.Jamb, new Vector3(-HalfTile, 0f, 0f), -90f)
        ];

        private static StockConnector[] TileFaces(ConnectorKind kind) =>
        [
            new(kind, new Vector3(0f, 0f, HalfTile), 0f),
            new(kind, new Vector3(HalfTile, 0f, 0f), 90f),
            new(kind, new Vector3(0f, 0f, -HalfTile), 180f),
            new(kind, new Vector3(-HalfTile, 0f, 0f), -90f)
        ];
    }
}

/// <summary>
/// Loads the embedded Shipyard kit and resolves asset IDs and scene locators.
/// See docs/stock-assets.md.
/// </summary>
internal static class StockCatalog
{
    internal const int Revision = 1;
    internal const string OxygenRobotCardId = "stock.prop.oxygen-bot";
    internal const string OxygenRobotId = "original-native:ap0+StaticObjects[0]/OxygenStationParts[0]/" +
        "IndoorEnvironment[0]/OxygenMain[0]/OxygenMainContent[0]/OxygenBot[0]";
    internal const string ShipyardBotId = "stock.prop.shipyard-bot";
    internal const string MaintenanceBotId = "stock.prop.maintenance-bot";
    internal static bool IsOxygenRobot(string id) => id is OxygenRobotCardId or OxygenRobotId;
    internal static bool HasRobotLight(string id) => id is ShipyardBotId or MaintenanceBotId || IsOxygenRobot(id);
    internal static bool DefaultRobotLight(string id) => id != MaintenanceBotId;
    internal const string DoorFrameId = "shipyard.door.frame";
    internal const string DoorId = "shipyard.door.gate";
    internal const string DockId = "shipyard.dock.airlock";
    internal const string BoardingHatchId = "shipyard.door.boarding-hatch";
    internal const string DockedHatchId = "shipyard.door.docked-hatch";
    internal const string EvaAirlockId = "stock.station.eva-airlock";
    internal const string ElevatorId = "stock.station.elevator";
    internal const string FuelRefillerId = "stock.station.fuel-refiller";
    internal const string OxygenRefillerId = "stock.station.oxygen-refiller";
    internal const string SolarControllerId = "stock.station.solar-controller";
    internal const string CellEnergyId = "stock.station.cell-energy";
    internal const string CellOxygenId = "stock.station.cell-oxygen";
    internal const string CellFuelId = "stock.station.cell-fuel";
    internal const string FurnaceId = "stock.station.furnace";
    internal const string FenceGateId = "stock.trim.fence-gate";
    internal const float DockInsideOffset = 1.25f;
    internal const float DockOutsideOffset = 1.875f;
    internal const float HorizontalStep = 1.25f;
    internal const string FuelPlanetoidId = "stock.prop.asteroid-planetoid";
    internal const string ShipyardPlanetoidId = "stock.prop.asteroid-shipyard";
    internal const string LockerId = "stock.storage.locker";
    internal static bool IsShipRoom(string id) => id.StartsWith("stock.ship.room-", StringComparison.Ordinal);
    internal static bool HasPlant(string id) =>
        id is "stock.prop.plant" or "stock.prop.plant-brown" or "stock.prop.plant-red" or "stock.prop.plants-panel" ||
        IsNativeKind(id, 'f');

    internal const string LightSwitchId = "stock.lighting.switch";
    internal const string KeypadId = "stock.prop.keypad";
    internal const string DefaultPinCode = "1234";
    internal const float SlabHeight = 0.625f;
    internal const float WallHeight = 3.125f;
    internal static bool IsLinkableDoor(string id) => id is DoorFrameId or DoorId or BoardingHatchId;

    internal static bool IsResizableFurniture(string id) =>
        id is "fuelstation.prop.dining-table" or "stock.storage.metal-case" or "stock.storage.metal-case-closed";

    internal static bool HasValidScale(StockAsset asset, Vector3 moduleScale, Vector3 stockScale)
    {
        if (!IsPositiveFinite(moduleScale.x) || !IsPositiveFinite(moduleScale.y) || !IsPositiveFinite(moduleScale.z))
            return false;
        if (!asset.UsesStockScale || moduleScale == stockScale) return true;
        // Samples and offline templates use unit scale to request the native prefab's stock scale.
        return asset.Native && moduleScale == Vector3.one;

        static bool IsPositiveFinite(float value) => value > 0f && !float.IsInfinity(value);
    }
    private static readonly HashSet<string> InteractiveIds = new(StringComparer.Ordinal)
    {
        "stock.furniture.bed", "stock.furniture.single-bed", "stock.furniture.single-bed-red", "stock.furniture.office-chair",
        "stock.furniture.chair", "stock.furniture.pilot-chair", "stock.furniture.couch", "stock.furniture.couch-red",
        "stock.furniture.armchair", "stock.furniture.fridge", "stock.furniture.decoding-console",
        "stock.furniture.task-dispenser", "stock.furniture.sell-kiosk", "shipyard.prop.sell-station",
        "shipyard.prop.shop-terminal", "stock.storage.locker", "stock.storage.closet", "stock.storage.chest",
        "stock.lighting.switch", "stock.lighting.alarm", "stock.prop.keypad", "stock.prop.plants-panel",
        "shipyard.prop.trash-can", "stock.storage.cardboard", "stock.storage.basket", "stock.storage.gold-crate",
        "stock.prop.decal-dirt", "stock.prop.decal-dust", "stock.prop.decal-footprints",
        "stock.prop.decal-blood", "stock.prop.decal-blood-smudge"
    };

    internal const string MiningDrillId = "stock.prop.mining-drill";
    internal const string ClimatePanelId = "stock.prop.climate-panel";
    internal const string OxygenPanelId = "stock.prop.oxygen-panel";

    internal const string BreakerPanelId = "stock.prop.breaker-panel";
    internal const string StatusScreenId = "stock.prop.lifecare-panel";
    internal const string CellLoaderId = "stock.prop.cell-loader";
    internal const string PilotConsoleId = "stock.prop.pilot-panel";
    internal const string RadioId = "stock.prop.radio";

    internal const string EnginePanelId = "stock.prop.engine-panel";
    internal const string FuelGeneratorId = "stock.prop.fuel-generator";
    internal const string CryoCapsuleId = "shipyard.prop.cryo-capsule";
    internal const string SuitTerminalId = "stock.furniture.suit-terminal";
    internal const string ShipSkinChangerId = "stock.furniture.skin-changer";
    internal const string CodeLockId = "stock.furniture.pin-changer";
    internal const string DataBenchId = "stock.furniture.data-console";

    internal static bool IsStockCanister(string id) => id is "stock.prop.canister-energy" or
        "stock.prop.canister-oxygen" or "stock.prop.canister-fuel";

    internal static bool IsDevicePreview(string id) => id is ClimatePanelId or OxygenPanelId or
        BreakerPanelId or StatusScreenId or CellLoaderId or PilotConsoleId or FuelRefillerId or OxygenRefillerId or
        EnginePanelId or FuelGeneratorId or CryoCapsuleId or SuitTerminalId or ShipSkinChangerId or DataBenchId or
        CodeLockId;

    internal static string FunctionLabel(StockAsset asset)
    {
        if (asset.Id is FuelRefillerId or OxygenRefillerId) return "Campaign only";
        if (IsDevicePreview(asset.Id)) return "Interactive (fake)";
        bool interactive = asset.BuildImportedCabinet != null || asset.PersistentItem ||
            asset.PlaytestPickup != StockPickup.None || asset.NativeOriginal || asset.OriginalFenceGate ||
            asset.Id is MiningDrillId or StationWiring.DisplayId or DoorId or DockId or BoardingHatchId or DockedHatchId ||
            asset.Category is StockCategory.Dock or StockCategory.Room ||
            StationWiring.IsStandaloneControl(asset.Id) || HasPlant(asset.Id) || InteractiveIds.Contains(asset.Id) ||
            asset.Id == FenceGateId ||
            asset.Id.StartsWith("stock.furniture.vending", StringComparison.Ordinal) ||
            (asset.Native && asset.Source.StartsWith("Resources:Prefabs/Items/", StringComparison.OrdinalIgnoreCase)) ||
            (asset.Native && asset.Id.StartsWith("stock.station.", StringComparison.Ordinal));
        return interactive ? "Interactive" : "Static";
    }

    internal static StockAsset? Find(IReadOnlyList<StockAsset> catalog, string id)
    {
        // Original station locators are embedded in the ID, outside the stock and imported catalogs.
        if (id.StartsWith(NativeOriginalPrefix, StringComparison.Ordinal) ||
            id.StartsWith(OriginalPrefix, StringComparison.Ordinal)) return ReadOriginalAsset(id);
        for (int i = 0; i < catalog.Count; i++)
            if (catalog[i].Id == id && !catalog[i].ArchivedPackageModel) return catalog[i];
        return null;
    }

    private const string OriginalPrefix = "original:";
    private const string NativeOriginalPrefix = "original-native:";
    private static readonly char[] LocatorSigns = ['+', '-'];

    internal static string NativeOriginalId(string locator, bool active, bool item, bool locker,
        int parentLevels = 0, bool mirrored = false, string? itemFallback = null, bool plant = false,
        bool airlock = false)
    {
        char kind = item ? 'g' : locker ? 'l' : plant ? 'f' : airlock ? 'a' : 'p';
        string id = $"{NativeOriginalPrefix}{(active ? 'a' : 'i')}{kind}{parentLevels}{(mirrored ? '-' : '+')}{locator}";
        return itemFallback == null ? id : $"{id}|{itemFallback}";
    }

    internal static bool IsLocker(string id) => id == LockerId || IsNativeKind(id, 'l');

    internal static bool IsEvaAirlock(string id) =>
        id == EvaAirlockId || IsNativeKind(id, 'a');

    internal static string OriginalId(string locator, int parentLevels, bool mirrored) =>
        $"{OriginalPrefix}{parentLevels}{(mirrored ? '-' : '+')}{locator}";

    private static bool IsNativeKind(string id, char kind) =>
        id.Length > NativeOriginalPrefix.Length + 1 && id[NativeOriginalPrefix.Length + 1] == kind &&
        id.StartsWith(NativeOriginalPrefix, StringComparison.Ordinal) && TryNativeLocator(id, out _, out _, out _);

    private static bool TryNativeLocator(string id, out int sign, out int parents, out int fallback)
    {
        int start = NativeOriginalPrefix.Length;
        sign = parents = fallback = -1;
        if (id.Length <= start + 4 || id[start] is not ('a' or 'i') ||
            id[start + 1] is not ('g' or 'l' or 'p' or 'f' or 'a')) return false;
        int levelStart = start + 2;
        sign = id.IndexOfAny(LocatorSigns, levelStart);
        if (sign < 0 || !int.TryParse(id.Substring(levelStart, sign - levelStart), out parents) ||
            parents is < 0 or > 64) return false;
        fallback = id.IndexOf('|', sign + 1);
        if (fallback >= 0 && (id[start + 1] != 'g' || parents != 0)) return false;
        int end = fallback < 0 ? id.Length - 1 : fallback - 1;
        if (end <= sign || id[end] != ']') return false;
        int length = end - sign;
        int bracket = id.LastIndexOf('[', end, length);
        int slash = id.LastIndexOf('/', end, length);
        return bracket > Math.Max(slash, sign) + 1;
    }

    private static StockAsset? ReadOriginalAsset(string id)
    {
        if (id.StartsWith(NativeOriginalPrefix, StringComparison.Ordinal))
        {
            int start = NativeOriginalPrefix.Length;
            if (!TryNativeLocator(id, out int sign, out int parents, out int fallbackIndex)) return null;
            int end = fallbackIndex < 0 ? id.Length : fallbackIndex;
            string locator = id.Substring(sign + 1, end - sign - 1);
            int slash = locator.LastIndexOf('/');
            int bracket = locator.LastIndexOf('[');
            return new StockAsset
            {
                Id = id,
                Source = locator,
                Name = id == OxygenRobotId ? "Oxygen station robot" :
                    Uri.UnescapeDataString(locator.Substring(slash + 1, bracket - slash - 1)),
                Collision = StockCollision.Source,
                Native = true,
                NativeOriginal = true,
                OriginalParentLevels = parents,
                MirrorX = id[sign] == '-',
                OriginalActive = id[start] == 'a',
                OriginalItem = id[start + 1] == 'g',
                OriginalLocker = id[start + 1] == 'l',
                OriginalPlant = id[start + 1] == 'f',
                OriginalItemFallback = fallbackIndex < 0 ? null : id.Substring(fallbackIndex + 1),
                Category = id[start + 1] == 'a' ? StockCategory.Dock : StockCategory.Prop,
                TileConnectors = false
            };
        }
        if (!id.StartsWith(OriginalPrefix, StringComparison.Ordinal)) return null;
        int levelStart = OriginalPrefix.Length;
        bool windowGlass = id.Length > levelStart && id[levelStart] == 'g';
        if (windowGlass) levelStart++;
        int separator = id.IndexOfAny(LocatorSigns, levelStart);
        if (separator < 0 || !int.TryParse(id.Substring(levelStart, separator - levelStart), out int levels) ||
            levels is < 0 or > 64) return null;
        string path = id.Substring(separator + 1);
        int last = path.LastIndexOf('/');
        int ordinal = path.LastIndexOf('[');
        if (ordinal <= last + 1 || !path.EndsWith("]", StringComparison.Ordinal)) return null;
        var asset = new StockAsset
        {
            Id = id,
            Name = Uri.UnescapeDataString(path.Substring(last + 1, ordinal - last - 1)),
            Source = path,
            Category = StockCategory.Prop,
            Collision = StockCollision.Source,
            TileConnectors = false,
            MirrorX = id[separator] == '-',
            OriginalWindowGlass = windowGlass,
            OriginalParentLevels = levels
        };
        asset.Native = asset.OriginalFenceGate;
        return asset;
    }

    internal static StockAsset[] Read()
    {
        using Stream stream = typeof(StockCatalog).Assembly.GetManifestResourceStream("MapBuilder.Resources.Catalog.StockAssets.json")
            ?? throw new InvalidDataException("Missing stock asset catalog.");
        using StreamReader reader = new(stream, System.Text.Encoding.UTF8);
        return JsonConvert.DeserializeObject<StockAsset[]>(reader.ReadToEnd())
            ?? throw new InvalidDataException("Empty stock asset catalog.");
    }

    /// <summary>
    /// Resolve a catalog path through scene roots and children, honoring same-named sibling indices.
    /// </summary>
    internal static Transform? Resolve(Scene scene, StockAsset asset, Func<Scene, string, Transform?>? defaults = null)
    {
        if (asset.ImportedSource != null) return asset.ImportedSource;
        bool original = asset.Collision == StockCollision.Source;
        Transform? source = defaults?.Invoke(scene, asset.Source);
        if (source == null) source = ResolvePath(scene, asset.Source, original);
        if (!asset.OriginalItem) return source;
        if (source != null && source.TryGetComponent(out Grabbable _)) return source;
        string? fallback = asset.OriginalItemFallback;
        if (fallback == null || fallback.StartsWith("Resources:", StringComparison.Ordinal) &&
            !fallback.StartsWith("Resources:Prefabs/Items/", StringComparison.Ordinal)) return null;
        Transform? sibling = defaults?.Invoke(scene, fallback);
        if (sibling == null) sibling = ResolvePath(scene, fallback, escaped: true);
        return sibling != null && sibling.TryGetComponent(out Grabbable _) ? sibling : null;
    }

    private static Transform? ResolvePath(Scene scene, string path, bool escaped)
    {
        const string resourcePrefix = "Resources:";
        if (path.StartsWith(resourcePrefix, StringComparison.Ordinal))
        {
            GameObject prefab = Resources.Load<GameObject>(path.Substring(resourcePrefix.Length));
            return prefab != null ? prefab.transform : null;
        }

        Transform? parent = null;
        foreach (string segment in path.Split('/'))
        {
            int bracket = segment.LastIndexOf('[');
            string name = bracket < 0 ? segment : segment.Substring(0, bracket);
            int ordinal = 0;
            if (bracket >= 0 && (!segment.EndsWith("]", StringComparison.Ordinal) ||
                !int.TryParse(segment.Substring(bracket + 1, segment.Length - bracket - 2), out ordinal) || ordinal < 0)) return null;
            if (escaped) name = Uri.UnescapeDataString(name);
            Transform? match = null;
            if (parent == null)
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.name != name || ordinal-- != 0) continue;
                    match = root.transform;
                    break;
                }
            }
            else
            {
                for (int i = 0; i < parent.childCount; i++)
                {
                    Transform child = parent.GetChild(i);
                    if (child.name != name || ordinal-- != 0) continue;
                    match = child;
                    break;
                }
            }
            if (match == null) return null;
            parent = match;
        }
        return parent;
    }

#if !MAP_BUILDER_NATIVE
    internal static MeshFilter? SourceMesh(Transform source)
    {
        return source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null &&
            source.TryGetComponent(out MeshRenderer renderer) && !renderer.isPartOfStaticBatch ? filter : null;
    }
#endif
}
