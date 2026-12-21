using System;
using MapBuilder;
using UnityEngine;
using Xunit;

public sealed class StockAssetFunctionTests
{
    private static readonly StockAsset[] Catalog = StockCatalog.Read();

    [Fact]
    public void FunctionLabelsSeparateStaticFromWorkingUnits()
    {
        string Label(string id) => StockCatalog.FunctionLabel(Array.Find(Catalog, asset => asset.Id == id)!);
        Assert.Equal("Interactive", Label("stock.furniture.decoding-console"));
        Assert.Equal("Interactive (fake)", Label("stock.furniture.data-console"));
        Assert.Equal("Interactive", Label(StockCatalog.LightSwitchId));
        Assert.Equal("Interactive", Label(StockCatalog.KeypadId));
        Assert.Equal("Interactive", Label("shipyard.prop.trash-can"));
        Assert.Equal("Interactive", Label("stock.storage.basket"));
        Assert.Equal("Interactive", Label("stock.prop.ore-common"));
        Assert.Equal("Static", Label("shipyard.floor.block"));
        Assert.Equal("Static", Label("stock.storage.metal-case"));
        Assert.DoesNotContain(Catalog, asset => asset.Name.EndsWith(" (static)", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("stock.prop.airlock-display", "Interactive")]
    [InlineData("stock.prop.mining-drill", "Interactive")]
    [InlineData("stock.prop.climate-panel", "Interactive (fake)")]
    [InlineData("stock.prop.oxygen-panel", "Interactive (fake)")]
    [InlineData("stock.prop.lifecare-panel", "Interactive (fake)")]
    [InlineData("stock.prop.breaker-panel", "Interactive (fake)")]
    [InlineData("stock.prop.cell-loader", "Interactive (fake)")]
    [InlineData("stock.prop.pilot-panel", "Interactive (fake)")]
    [InlineData("stock.prop.engine-panel", "Interactive (fake)")]
    [InlineData("stock.prop.fuel-generator", "Interactive (fake)")]
    [InlineData("shipyard.prop.cryo-capsule", "Interactive (fake)")]
    [InlineData("stock.furniture.suit-terminal", "Interactive (fake)")]
    [InlineData("stock.furniture.skin-changer", "Interactive (fake)")]
    [InlineData("stock.furniture.pin-changer", "Interactive (fake)")]
    [InlineData("stock.furniture.cryo-shell", "Static")]
    [InlineData("stock.furniture.cryo-door", "Static")]
    [InlineData("stock.furniture.blueprint-console", "Static")]
    [InlineData("stock.prop.battery-rack", "Static")]
    [InlineData("stock.prop.solar-tile", "Static")]
    [InlineData("stock.prop.climate-unit", "Static")]
    public void DeviceCardsDescribeTheirPlaytestBehavior(string id, string label)
    {
        StockAsset asset = Assert.Single(Catalog, asset => asset.Id == id);
        Assert.Equal(label, StockCatalog.FunctionLabel(asset));
        Assert.False(asset.UsesStockScale);
    }

    [Theory]
    [InlineData("stock.station.fuel-refiller")]
    [InlineData("stock.station.oxygen-refiller")]
    public void RefillCardsAdvertiseNativeCampaignServiceOnly(string id)
    {
        StockAsset asset = Assert.Single(Catalog, asset => asset.Id == id);
        Assert.True(asset.Native);
        Assert.True(StockCatalog.IsDevicePreview(id));
        Assert.Equal("Campaign only", StockCatalog.FunctionLabel(asset));
    }

    [Theory]
    [InlineData("stock.prop.canister-energy", "Energy_Cell")]
    [InlineData("stock.prop.canister-oxygen", "Oxygen_Cylinder")]
    [InlineData("stock.prop.canister-fuel", "Fuel_Barrel")]
    public void CanistersKeepPersistenceAndItemSource(string id, string invariantName)
    {
        StockAsset asset = Assert.Single(Catalog, asset => asset.Id == id);
        Assert.True(asset.StockCanister);
        Assert.True(asset.PersistentItem);
        Assert.False(asset.UsesStockScale);
        Assert.Equal(PropSection.LooseItems, asset.PropSection);
        Assert.Equal($"Resources:Prefabs/Items/{invariantName}", asset.Source);
        Assert.Equal("Interactive", StockCatalog.FunctionLabel(asset));
    }

    [Theory]
    [InlineData("stock.prop.green-seed-pack")]
    [InlineData("stock.prop.lime-seed-pack")]
    [InlineData("stock.prop.pink-seed-pack")]
    [InlineData("stock.prop.harvested-green")]
    [InlineData("stock.prop.harvested-lime")]
    [InlineData("stock.prop.harvested-pink")]
    public void GardenItemsUseNativePickups(string id)
    {
        StockAsset asset = Assert.Single(Catalog, asset => asset.Id == id);
        Assert.Equal(StockPickup.Native, asset.PlaytestPickup);
        Assert.False(asset.Native);
        Assert.True(asset.PersistentItem);
        Assert.Equal("Interactive", StockCatalog.FunctionLabel(asset));
    }

    [Fact]
    public void AllLooseItemCardsArePickupsInBothModes()
    {
        Assert.All(Array.FindAll(Catalog, asset => asset.PropSection == PropSection.LooseItems), asset =>
        {
            Assert.NotEqual(StockPickup.None, asset.PlaytestPickup);
            Assert.True(asset.PersistentItem);
            Assert.Equal("Interactive", StockCatalog.FunctionLabel(asset));
        });
    }

    [Fact]
    public void DeskRadioPickupKeepsSavedScale()
    {
        StockAsset radio = Assert.Single(Catalog, asset => asset.Id == StockCatalog.RadioId);
        Assert.Equal(StockPickup.Native, radio.PlaytestPickup);
        Assert.Equal("Resources:Prefabs/Items/Radio", radio.Source);
        Assert.False(radio.UsesStockScale);
        Assert.True(radio.PersistentItem);
    }

    [Theory]
    [InlineData("crushed-can")]
    [InlineData("cereal-open")]
    [InlineData("fish-can-open")]
    [InlineData("granola-open")]
    [InlineData("meatballs-open")]
    [InlineData("juice-open")]
    public void EmptyPackagingOmitsNativeContents(string suffix)
    {
        StockAsset asset = Assert.Single(Catalog, asset => asset.Id == $"stock.prop.{suffix}");
        Assert.Equal(StockPickup.Geometry, asset.PlaytestPickup);
        Assert.StartsWith("Resources:models/", asset.Source, StringComparison.OrdinalIgnoreCase);
        Assert.True(asset.PersistentItem);
        Assert.True(asset.TrashPickup);
    }

    [Theory]
    [InlineData("festive-hat")]
    [InlineData("pirate-hat")]
    public void ModelHatsKeepTheirStockTrashRestriction(string suffix)
    {
        StockAsset asset = Assert.Single(Catalog, asset => asset.Id == $"stock.prop.{suffix}");
        Assert.Equal(StockPickup.Geometry, asset.PlaytestPickup);
        Assert.False(asset.TrashPickup);
    }

    [Fact]
    public void SkinChangerIsVisibleAndPosesRoundTrip()
    {
        StockAsset legacy = Assert.IsType<StockAsset>(StockCatalog.Find(Catalog, StockCatalog.SuitTerminalId));
        StockAsset skinChanger = Assert.IsType<StockAsset>(StockCatalog.Find(Catalog, StockCatalog.ShipSkinChangerId));
        Assert.True(legacy.HiddenInBrowser);
        Assert.False(skinChanger.HiddenInBrowser);
        Assert.Equal("Ship skin changer", skinChanger.Name);
        Assert.Equal(skinChanger.Name, legacy.Name);
        Assert.Equal(legacy.Source, skinChanger.Source);
        Assert.Equal(legacy.Details, skinChanger.Details);
        Assert.Equal(180f, legacy.YawOffset);
        Assert.Equal(180f, skinChanger.PlacementYaw);
        Assert.Equal(StockCollision.OpenMesh, legacy.Collision);
        Assert.Equal(StockCollision.Compound, skinChanger.Collision);

        var draft = new StationDraft("0.9.0.5");
        var oldTerminal = draft.Place(legacy.Id, new Pose(new Vector3(1f, 2f, 3f), new Quaternion(0f, 1f, 0f, 0f)),
            new Vector3(1f, 1.5f, 2f), null, shared: true);
        var newTerminal = draft.Place(skinChanger.Id, new Pose(new Vector3(4f, 2f, 0f), Quaternion.identity),
            Vector3.one, null, shared: true);
        StationDraft reopened = StationFile.Read(StationFile.Record(draft, "Paint terminals"), Catalog);
        Assert.Equal(oldTerminal, reopened.Modules[oldTerminal.Id]);
        Assert.Equal(newTerminal, reopened.Modules[newTerminal.Id]);
    }

    [Theory]
    [InlineData("stock.trim.ceil-soffit")]
    [InlineData("stock.ship.cockpit")]
    [InlineData("stock.ship.engine")]
    [InlineData("stock.ship.room-cabin")]
    public void ShipCardsAreLabelledStatic(string id) => Assert.Equal("Static", StockCatalog.FunctionLabel(
        Array.Find(Catalog, asset => asset.Id == id)!));
}
