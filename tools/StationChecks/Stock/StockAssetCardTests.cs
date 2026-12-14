using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class StockAssetCardTests
{
    private readonly StockAsset[] catalog = StockCatalog.Read();

    [Fact]
    public void SolarTankCardUsesTheStripedSceneSource()
    {
        StockAsset tank = Assert.Single(catalog, asset => asset.Id == "solarstation.prop.fuel-tank-striped");
        Assert.Equal("StaticObjects[0]/SolarStationParts[0]/IndoorEnvironment[0]/SolarL[0]/SolarLContent[0]/FuelTank[0]",
            tank.Source);
        Assert.Equal(StockCollision.Source, tank.Collision);
        Assert.Null(tank.Material);
        Assert.False(tank.Native);
    }

    [Fact]
    public void HangingBayWireCardUsesMirroredVisualGeometry()
    {
        const string bay = "StaticObjects[0]/ShipyardStationParts[0]/Bay[0]";
        StockAsset card = Assert.Single(catalog, asset => asset.Id == "stock.prop.hanging-bay-wire");
        Assert.Equal(bay + "/Wire[0]", card.Source);
        Assert.True(card.VisualOnly);
        Assert.True(card.MirrorX);
        Assert.False(card.UsesStockScale);
        Assert.Empty(card.Connectors);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void OriginalBayWireIdsKeepTheirOwnLocators(int index)
    {
        const string bay = "StaticObjects[0]/ShipyardStationParts[0]/Bay[0]";
        string path = $"{bay}/Wire[{index}]";
        string id = StockCatalog.OriginalId(path, 0, mirrored: true);
        StockAsset exported = Assert.IsType<StockAsset>(StockCatalog.Find(catalog, id));
        Assert.Equal(id, exported.Id);
        Assert.Equal(path, exported.Source);
        Assert.True(exported.MirrorX);
    }

    [Fact]
    public void CatalogLabelsFitTheAssetCards()
    {
        Assert.All(catalog, asset => Assert.InRange(asset.Name.Length, 1, 24));
    }

    [Fact]
    public void GeneratorPreviewUsesItsAuthoredOrientation()
    {
        StockAsset generator = catalog.Single(a => a.Id == "stock.prop.engine-generator");
        Assert.Equal(180f, generator.YawOffset);
        Assert.NotNull(generator.PivotOffset);
        Assert.Equal([-0.0625f, 0f, -0.0625f], generator.PivotOffset);
    }

    [Theory]
    [InlineData("stock.trim.ceil-soffit", "ceil_side_slope")]
    [InlineData("stock.trim.ceil-soffit-wired", "ceil_side_slope_wires")]
    [InlineData("stock.trim.ceil-angle", "ceil_front_angle")]
    [InlineData("stock.trim.ceil-corner-angle", "ceil_corner_angle")]
    [InlineData("stock.trim.ceil-step", "ceil_elevation")]
    public void MovedCeilingCardsKeepTheirStockContract(string id, string part)
    {
        StockAsset card = Assert.Single(catalog, asset => asset.Id == id);
        Assert.Equal(StockCategory.Ships, card.Category);
        Assert.Equal($"Resources:Prefabs/ShipParts/{part}", card.Source);
        Assert.Equal(StockCollision.ConvexMesh, card.Collision);
        Assert.Empty(card.Details);
        Assert.Null(card.PivotOffset);
        Assert.Equal(0f, card.YawOffset);
        Assert.Equal(0f, card.PlacementYaw);
        Assert.False(card.TileConnectors);
        Assert.False(card.UsesStockScale);
    }

    [Theory]
    [InlineData("stock.ship.room-airlock", "airlock1x1_0", "RoomPart/EmptyWall/wall_short_outside")]
    [InlineData("stock.ship.room-bridge", "bridge3x1_0", "RoomPart/wall_long_door/SolidWall")]
    [InlineData("stock.ship.room-cabin", "cabin2x1_0", "RoomPartCore/CabinWall/Outside")]
    [InlineData("stock.ship.room-corridor-long", "corridor3x1_0", "RoomPart/wall_long_door/SolidWall")]
    [InlineData("stock.ship.room-engine", "engineroom2x1_1", "RoomPartFuel/StaticWall/wall_long_outside")]
    [InlineData("stock.ship.room-locker", "lockerroom1x1_0", "RoomPart/WallShort/wall_short_outside")]
    [InlineData("stock.ship.room-planting", "plantingroom4x4_0", "Part0/WallShort/wall_short_window")]
    [InlineData("stock.ship.room-storage", "storageroom1x1_0", "RoomPart/BlockBump")]
    public void ShipRoomCardsKeepTheStockRoomFrame(string id, string room, string detail)
    {
        StockAsset card = Assert.Single(catalog, asset => asset.Id == id);
        Assert.Equal(StockCategory.Ships, card.Category);
        Assert.Equal($"Resources:prefabs/shiprooms/{room}", card.Source);
        Assert.Equal(StockCollision.Compound, card.Collision);
        Assert.Contains(detail, card.Details);
        Assert.Null(card.PivotOffset);
        Assert.Equal(0f, card.YawOffset);
        Assert.Equal(0f, card.PlacementYaw);
        Assert.False(card.TileConnectors);
        Assert.False(card.UsesStockScale);
    }

    [Fact]
    public void ShipCabinCardPreviewsItsBow()
    {
        StockAsset cabin = Assert.Single(catalog, asset => asset.Id == "stock.ship.room-cabin");
        Assert.NotNull(cabin.PreviewDirection);
        Assert.Equal([-0.9f, 0.6f, -1.2f], cabin.PreviewDirection);
    }

    [Fact]
    public void ShipWallCardsSelectOneHullVariantWithoutDoorSystems()
    {
        StockAsset[] walls = catalog.Where(asset => asset.Category == StockCategory.Ships &&
            asset.Source.StartsWith("Resources:prefabs/shipwalls/", StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.Equal(15, walls.Length);
        Assert.All(walls, wall =>
        {
            Assert.Equal(StockCollision.Compound, wall.Collision);
            string variant = Assert.Single(wall.Details);
            Assert.DoesNotContain("pin", variant, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("regular", variant, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void ShipEngineCardCentersTheModelOnItsPivot()
    {
        StockAsset engine = Assert.Single(catalog, asset => asset.Id == "stock.ship.engine");
        Assert.Equal("Resources:prefabs/parts/engine", engine.Source);
        Assert.Equal(["EngineModel"], engine.Details);
        Assert.Equal(StockCollision.Compound, engine.Collision);
        Assert.NotNull(engine.PivotOffset);
        Assert.Equal([-2.375f, 0.75f, 0.0625f], engine.PivotOffset);
    }
}
