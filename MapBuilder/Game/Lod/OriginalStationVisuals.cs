using System;
using UnityEngine;

namespace MapBuilder;

/// <summary>View roles for scene locators in both fresh and schema 1 exports.</summary>
internal static class OriginalStationVisuals
{
    internal static bool IsOriginal(StockAsset asset) =>
        asset.Id.StartsWith("original:", StringComparison.Ordinal) ||
        asset.Id.StartsWith("original-native:", StringComparison.Ordinal);

    // The export's gameplay category still decides room ownership and culling.
    internal static StockCategory Category(StockAsset asset)
    {
        if (!IsOriginal(asset)) return asset.Category;
        string name = asset.Name;
        if (asset.Source.Contains("/Ceil[", StringComparison.Ordinal)) return StockCategory.Ceiling;
        if (IsPanelLight(name)) return StockCategory.Lighting;
        if (name.StartsWith("Office", StringComparison.Ordinal) ||
            name.StartsWith("VendingMachine", StringComparison.Ordinal) ||
            name is "Chair" or "PilotChair" or "ShopStation" or "SellStation")
            return StockCategory.Furniture;
        if (name.StartsWith("Locker", StringComparison.Ordinal) || name.StartsWith("Shelf", StringComparison.Ordinal) ||
            name.StartsWith("Chest", StringComparison.Ordinal)) return StockCategory.Storage;
        if (name.StartsWith("DoorFrame", StringComparison.Ordinal)) return StockCategory.Doorway;
        return StructuralCategory(asset);
    }

    internal static StockCategory StructuralCategory(StockAsset asset)
    {
        if (!IsOriginal(asset) || asset.NativeOriginal) return asset.Category;
        string name = asset.Name;
        if (name.StartsWith("BlockFloor", StringComparison.Ordinal) || name.StartsWith("BlockStairs", StringComparison.Ordinal))
            return StockCategory.Floor;
        if (name.StartsWith("BlockCeil", StringComparison.Ordinal)) return StockCategory.Ceiling;
        if (name.StartsWith("BlockAirlock", StringComparison.Ordinal)) return StockCategory.Dock;
        if (name.StartsWith("Glass", StringComparison.Ordinal) || name.Contains("WallOutside", StringComparison.Ordinal) &&
            (name.Contains("Window", StringComparison.Ordinal) || name.Contains("Widnow", StringComparison.Ordinal)))
            return StockCategory.Window;
        if (name.StartsWith("BlockWall", StringComparison.Ordinal) || name.StartsWith("GroundWall", StringComparison.Ordinal))
            return StockCategory.Wall;
        if (name.StartsWith("BlockPile", StringComparison.Ordinal) || name.StartsWith("BlockStructurePile", StringComparison.Ordinal) ||
            name.StartsWith("StructurePile", StringComparison.Ordinal) || name.StartsWith("SolarPanel", StringComparison.Ordinal) ||
            name.StartsWith("HugeFuelTank", StringComparison.Ordinal) || name.StartsWith("AntennasArray", StringComparison.Ordinal))
            return StockCategory.Trim;
        return asset.Category;
    }

    internal static bool IsCeilingFixture(StockAsset asset, Pose pose) =>
        asset.IsDownwardLightPanel(pose) ||
        (IsOriginal(asset) && IsPanelLight(asset.Name) &&
         asset.Source.Contains("/IndoorEnvironment[", StringComparison.Ordinal) && pose.up.y < -0.9f);

    internal static bool IsRoofAttachment(StockAsset asset, Pose pose)
    {
        if (asset.Id is "stock.prop.antennas" or "solarstation.prop.array")
            return pose.position.y >= StockCatalog.WallHeight && pose.up.y > 0.9f;
        if (!IsOriginal(asset)) return false;

        // These two complete arrays are mounted on the roof. The other four sit on lateral supports.
        if (asset.Source.Contains("/SolarPanels[0]/SolarPanel[0]/", StringComparison.Ordinal) ||
            asset.Source.Contains("/SolarPanels[0]/SolarPanel[3]/", StringComparison.Ordinal)) return true;
        // The inclined Oxygen braces include end mounts below the roof height.
        if (asset.Source.Contains("/OxygenStationParts[", StringComparison.Ordinal) &&
            asset.Source.Contains("/Piles[0]/GameObject", StringComparison.Ordinal)) return true;

        if (asset.Name.StartsWith("AntennasArray", StringComparison.Ordinal)) return pose.up.y > 0.9f;
        return pose.position.y >= StockCatalog.WallHeight &&
            (asset.Source.Contains("/Piles[", StringComparison.Ordinal) ||
             asset.Source.Contains("/Structures[", StringComparison.Ordinal)) &&
            StructuralCategory(asset) == StockCategory.Trim &&
            !asset.Name.StartsWith("HugeFuelTank", StringComparison.Ordinal);
    }

    internal static bool IsCeilingWire(StockAsset asset, StationModule module, StockGeometry geometry, StationRoom room)
    {
        if (!IsOriginal(asset) || !IsWire(asset.Name) ||
            !asset.Source.Contains("/IndoorEnvironment[", StringComparison.Ordinal)) return false;
        Bounds wire = StationGeometryBounds.ModuleWorldBounds(module, geometry);
        if (room.DetectionBoxes == null) return ReachesCeiling(wire, room.Bounds);
        foreach (Bounds box in room.DetectionBoxes)
        {
            if (ReachesCeiling(wire, box)) return true;
        }
        return false;

        // Include the wiring below the ceiling lining and risers ending in it.
        static bool ReachesCeiling(Bounds wire, Bounds room) =>
            wire.max.y >= room.max.y - 0.9f && wire.min.y <= room.max.y + 0.25f &&
            wire.max.x >= room.min.x - 0.1f && wire.min.x <= room.max.x + 0.1f &&
            wire.max.z >= room.min.z - 0.1f && wire.min.z <= room.max.z + 0.1f;
    }

    internal static bool IsWire(string name) =>
        name.StartsWith("ThinWire", StringComparison.Ordinal) || name.StartsWith("Wire", StringComparison.Ordinal);

    internal static bool IsAsteroid(StockAsset asset) =>
        LodId(asset).StartsWith("stock.prop.asteroid", StringComparison.Ordinal);

    private static bool IsPanelLight(string name) =>
        name.StartsWith("LightPanel", StringComparison.Ordinal) || name == "Lighting00";

    internal static bool OmitWireframeDetail(StockAsset asset) =>
        IsOriginal(asset) && (asset.Name.StartsWith("Dirt", StringComparison.Ordinal) ||
            IsWire(asset.Name) ||
            asset.Name.StartsWith("TrashPaper", StringComparison.Ordinal) ||
            asset.Name.StartsWith("TrashCardboard", StringComparison.Ordinal) ||
            asset.Name.StartsWith("Blood", StringComparison.Ordinal) ||
            asset.Name.StartsWith("MediumAsteroid", StringComparison.Ordinal));

    internal static string LodId(StockAsset asset)
    {
        if (!IsOriginal(asset) || asset.NativeOriginal) return asset.Id;
        string name = asset.Name;
        if (name.StartsWith("BlockPileBayTilted", StringComparison.Ordinal)) return "stock.support.bay-angle";
        if (name.StartsWith("BlockPileBayThin", StringComparison.Ordinal)) return "stock.support.bay-thin";
        if (name.StartsWith("BlockPileBay", StringComparison.Ordinal)) return "stock.support.bay";
        if (name.StartsWith("BlockAirlockWindow", StringComparison.Ordinal)) return "stock.hull.dock-window";
        if (name.StartsWith("BlockAirlockThin", StringComparison.Ordinal)) return "stock.hull.dock-thin";
        if (name.StartsWith("BlockAirlock", StringComparison.Ordinal)) return "stock.hull.dock-solid";
        if (name.StartsWith("MediumAsteroid", StringComparison.Ordinal)) return "stock.prop.asteroid-medium";
        return asset.Id;
    }
}
