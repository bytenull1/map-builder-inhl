using System;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using MapBuilder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class StockAssetPlacementTests
{
    private readonly StockAsset[] catalog = StockCatalog.Read();

    [Theory]
    [InlineData("stock.furniture.skin-changer")]
    [InlineData("stock.prop.emergency-panel")]
    [InlineData("stock.prop.form-tablet")]
    [InlineData("stock.prop.notepad-tablet")]
    [InlineData("stock.prop.pilot-manual")]
    [InlineData("stock.prop.ship-manual")]
    [InlineData("stock.prop.stash-tablet")]
    public void FrontCorrectionAppliesToNewPlacements(string id)
    {
        StockAsset asset = Assert.Single(catalog, asset => asset.Id == id);
        Assert.Equal(180f, asset.PlacementYaw);
        Assert.Equal(0f, asset.YawOffset);
    }

    [Fact]
    public void CatalogDerivesScaleLocksFromAssetKind()
    {
        Assert.All(catalog, asset =>
        {
            bool expectedLock = asset.Native && !StockCatalog.IsOxygenRobot(asset.Id) &&
                !StationWiring.IsStandaloneControl(asset.Id) && !StockCatalog.IsResizableFurniture(asset.Id) ||
                asset.Category is StockCategory.Doorway or StockCategory.Dock or StockCategory.Room;
            Assert.Equal(expectedLock, asset.UsesStockScale);
        });
        Assert.False(catalog.Single(a => a.Id == "stock.prop.asteroid-medium").UsesStockScale);
        Assert.False(catalog.Single(a => a.Id == "stock.prop.asteroid-planetoid").UsesStockScale);
        Assert.False(catalog.Single(a => a.Id == "stock.prop.miner-bot-sitting").UsesStockScale);
        Assert.False(catalog.Single(a => a.Id == "stock.prop.mining-drill").UsesStockScale);
        Assert.False(catalog.Single(a => a.Id == "stock.prop.pipe-industrial").UsesStockScale);
        Assert.False(catalog.Single(a => a.Id == "stock.support.truss-brace").UsesStockScale);
        Assert.False(catalog.Single(a => a.Id == "stock.prop.pipe").UsesStockScale);
        Assert.False(catalog.Single(a => a.Id == "stock.prop.ventilation").UsesStockScale);
        Assert.False(catalog.Single(a => a.Id == "stock.trim.ceil-soffit").UsesStockScale);
        Assert.False(catalog.Single(a => a.Id == "shipyard.prop.corner-shelf").UsesStockScale);
        Assert.True(catalog.Single(a => a.Id == StockCatalog.DoorId).UsesStockScale);
        Assert.True(catalog.Single(a => a.Id == StockCatalog.DockId).UsesStockScale);
        Assert.True(catalog.Single(a => a.Id == "stock.furniture.task-dispenser").UsesStockScale);
        Assert.True(catalog.Single(a => a.Id == "stock.furniture.vending-energy").UsesStockScale);
        Assert.True(catalog.Single(a => a.Id == "stock.prop.keypad").UsesStockScale);
    }

    [Fact]
    public void InteractiveContainersUseBoundsCollision()
    {
        StockAsset basket = catalog.Single(a => a.Id == "stock.storage.basket");
        Assert.Equal(StockCollision.BoundsBox, basket.Collision);
        Assert.True(basket.Native);
        StockAsset goldCrate = catalog.Single(a => a.Id == "stock.storage.gold-crate");
        Assert.Equal(StockCollision.BoundsBox, goldCrate.Collision);
        Assert.True(goldCrate.Native);
    }

    [Theory]
    [InlineData("fuelstation.prop.dining-table")]
    [InlineData("stock.storage.metal-case")]
    [InlineData("stock.storage.metal-case-closed")]
    public void ResizableFurnitureClonesNativeComponentWithoutLockingScale(string id)
    {
        StockAsset asset = Assert.Single(catalog, a => a.Id == id);
        Assert.True(asset.Native);
        Assert.False(asset.UsesStockScale);
        Assert.True(StockCatalog.HasValidScale(asset, new Vector3(0.78f, 1f, 0.78f), Vector3.one));
    }

    [Fact]
    public void ResizableAssetsRequireFinitePositiveScale()
    {
        StockAsset resizable = catalog.Single(a => a.Id == "stock.prop.asteroid-medium");
        Assert.True(StockCatalog.HasValidScale(resizable, new Vector3(2.2f, 1.1f, 0.8f), Vector3.one));
        Assert.False(StockCatalog.HasValidScale(resizable, new Vector3(0f, 1f, 1f), Vector3.one));
        Assert.False(StockCatalog.HasValidScale(resizable, new Vector3(-1f, 1f, 1f), Vector3.one));
        Assert.False(StockCatalog.HasValidScale(resizable, new Vector3(float.NaN, 1f, 1f), Vector3.one));
    }

    [Fact]
    public void NativeRefillersAcceptStockScaleAndUnitScale()
    {
        StockAsset fuelRefiller = catalog.Single(a => a.Id == "stock.station.fuel-refiller");
        Vector3 stockScale = new(1.3f, 1.3f, 1.3f);
        Assert.True(StockCatalog.HasValidScale(fuelRefiller, stockScale, stockScale));
        Assert.True(StockCatalog.HasValidScale(fuelRefiller, Vector3.one, stockScale));
        Assert.False(StockCatalog.HasValidScale(fuelRefiller, new Vector3(2f, 2f, 2f), stockScale));
    }

    [Fact]
    public void DoorwaysRejectNonStockScale()
    {
        StockAsset doorway = catalog.Single(a => a.Id == StockCatalog.DoorId);
        Assert.True(StockCatalog.HasValidScale(doorway, Vector3.one, Vector3.one));
        Assert.False(StockCatalog.HasValidScale(doorway, new Vector3(1.5f, 1f, 1f), Vector3.one));
    }
}
