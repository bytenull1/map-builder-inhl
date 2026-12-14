using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class StockCatalogTests
{
    private readonly StockAsset[] catalog = StockCatalog.Read();

    [Fact]
    public void CatalogHasUniqueIdsAndCompleteEntries()
    {
        Assert.Equal(1, StockCatalog.Revision);
        Assert.Equal(365, catalog.Count(asset => !asset.HiddenInBrowser));
        Assert.Equal(catalog.Length, catalog.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(catalog, asset =>
        {
            Assert.False(string.IsNullOrWhiteSpace(asset.Id));
            Assert.False(string.IsNullOrWhiteSpace(asset.Name));
            Assert.False(string.IsNullOrWhiteSpace(asset.Source));
            Assert.Equal(asset.Category == StockCategory.Prop, asset.PropSection != PropSection.None);
        });
    }

    [Fact]
    public void ShipCardsAreResizableStaticScenery()
    {
        StockAsset[] ships = catalog.Where(asset => asset.Category == StockCategory.Ships).ToArray();
        Assert.Equal(45, ships.Length);
        Assert.All(ships, asset =>
        {
            Assert.False(asset.HiddenInBrowser);
            Assert.False(asset.Native);
            Assert.False(asset.VisualOnly);
            Assert.NotEqual(StockCollision.Source, asset.Collision);
            Assert.Equal("Static", StockCatalog.FunctionLabel(asset));
            Assert.False(asset.UsesStockScale);
            Assert.Empty(asset.Connectors);
        });
    }

    [Fact]
    public void ShipCardsUseOnlyInertHullSources()
    {
        // Room, airlock, and docker prefabs carry live ship systems. Their cards copy hull
        // meshes and colliders only.
        Assert.All(catalog.Where(asset => asset.Category == StockCategory.Ships), asset =>
        {
            string source = asset.Source;
            Assert.True(
                source.StartsWith("Resources:prefabs/shipparts/", StringComparison.OrdinalIgnoreCase) ||
                source.StartsWith("Resources:prefabs/shipwalls/", StringComparison.OrdinalIgnoreCase) ||
                source.StartsWith("Resources:prefabs/shiprooms/", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(source, "Resources:prefabs/parts/engine", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(source, "Resources:prefabs/parts/airlock", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(source, "Resources:prefabs/parts/docker", StringComparison.OrdinalIgnoreCase), asset.Source);
        });
    }

    // One hull variant per wall slot: the first entry of each stock exposedWalls list.
    private static readonly string[] WallVariants =
    [
        "wall_long_outside", "wall_short_outside", "wall_short_window", "wall_corner", "SolidWall", "CorridorFront",
        "Outside",
    ];

    private static bool IsWallVariant(string detail) =>
        WallVariants.Contains(detail[(detail.LastIndexOf('/') + 1)..], StringComparer.Ordinal);

    private static bool IsHullDetail(string detail)
    {
        string[] parts = detail.Split('/');
        // Unity numbers same-named siblings " (1)", " (2)".
        string leaf = parts[^1].Split(' ')[0];
        return parts.All(part => !part.EndsWith("Content", StringComparison.OrdinalIgnoreCase)) &&
            (WallVariants.Contains(leaf, StringComparer.Ordinal) || leaf is "Structure" or "cockpit" or
                "Glass" or "floor" or "floor_corner" or "corridor_floor" or "corner" or "BlockBump" or
                "DecoEnginePipe" ||
                leaf.StartsWith("ceil", StringComparison.Ordinal) ||
                leaf.StartsWith("SolarPanel", StringComparison.Ordinal) && leaf.EndsWith("Cover", StringComparison.Ordinal));
    }

    [Fact]
    public void ShipRoomCardsListHullDetailsAndOneVariantPerWallSlot()
    {
        // Room prefabs carry doors, PIN pads, lights, and content. Each card lists the
        // structural meshes and one hull variant per wall slot, so no script is copied.
        StockAsset[] rooms = catalog.Where(asset =>
            asset.Source.StartsWith("Resources:prefabs/shiprooms/", StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.Equal(14, rooms.Length);
        Assert.All(rooms, room =>
        {
            Assert.Equal(StockCategory.Ships, room.Category);
            Assert.Equal(StockCollision.Compound, room.Collision);
            Assert.Null(room.PivotOffset);
            Assert.Equal(0f, room.YawOffset);
            string[] slots = room.Details.Where(IsWallVariant)
                .Select(detail => detail[..detail.LastIndexOf('/')]).ToArray();
            Assert.Equal(slots.Length, slots.Distinct(StringComparer.Ordinal).Count());
            Assert.NotEmpty(slots);
            Assert.All(room.Details, detail => Assert.True(IsHullDetail(detail), detail));
        });
    }

    [Theory]
    [InlineData("stock.ship.airlock", "Resources:prefabs/parts/airlock")]
    [InlineData("stock.ship.docker", "Resources:prefabs/parts/docker")]
    public void ShipPartCardsCopyOnlyTheRootShell(string id, string source)
    {
        // Both prefabs carry gate systems. Listing no detail keeps every child out, so the
        // card is the root shell mesh and its stock collider.
        StockAsset part = Assert.Single(catalog, asset => asset.Id == id);
        Assert.Equal(StockCategory.Ships, part.Category);
        Assert.Equal(source, part.Source);
        Assert.Equal(StockCollision.OpenMesh, part.Collision);
        Assert.Empty(part.Details);
        Assert.Null(part.PivotOffset);
        Assert.Equal(0f, part.YawOffset);
    }

    [Theory]
    [InlineData("stock.prop.poster-softlock", (int)PropSection.PostersAndDecals)]
    [InlineData("stock.prop.poster-death", (int)PropSection.PostersAndDecals)]
    [InlineData("stock.prop.decal-blood-smudge-1", (int)PropSection.PostersAndDecals)]
    [InlineData("stock.prop.decal-secret-3", (int)PropSection.PostersAndDecals)]
    [InlineData("stock.prop.cereal-open", (int)PropSection.LooseItems)]
    [InlineData("stock.prop.meatballs-open", (int)PropSection.LooseItems)]
    public void RuntimeVariantsKeepTheirPropSections(string id, int section)
    {
        StockAsset asset = Assert.IsType<StockAsset>(StockCatalog.Find(catalog, id));
        Assert.Equal((PropSection)section, asset.PropSection);
        Assert.False(asset.Native);
    }

    [Theory]
    [InlineData("stock.window.curved-decor")]
    [InlineData("stock.prop.breathless")]
    [InlineData("stock.prop.breathless-legacy")]
    [InlineData("stock.ship.old-cabin")]
    [InlineData("stock.ship.old-wing")]
    [InlineData("stock.ship.ariral")]
    public void RemovedModelsDoNotResolve(string id) => Assert.Null(StockCatalog.Find(catalog, id));

    [Fact]
    public void OriginalNativeItemRetainsLocatorAndDormantState()
    {
        const string path = "World[0]/Station[0]/Content[0]/Box%20%2F%20A[2]";
        const string fallback = "Resources:Prefabs/Items/Trophy";
        string id = StockCatalog.NativeOriginalId(path, active: false, item: true, locker: false, itemFallback: fallback);
        StockAsset asset = Assert.IsType<StockAsset>(StockCatalog.Find(catalog, id));
        Assert.Equal(path, asset.Source);
        Assert.Equal(fallback, asset.OriginalItemFallback);
        Assert.Equal("Box / A", asset.Name);
        Assert.True(asset.NativeOriginal);
        Assert.True(asset.PersistentItem);
        Assert.False(asset.OriginalActive);
        Assert.False(asset.OriginalLocker);
        Assert.Null(StockCatalog.Find(catalog, "original-native:ax:" + path));
        Assert.False(StockCatalog.Find(catalog, StockCatalog.OriginalId(path, 0, false))!.Native);
    }
}
