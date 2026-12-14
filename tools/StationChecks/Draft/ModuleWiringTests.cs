using System;
using System.IO;
using MapBuilder;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Xunit;

public sealed class ModuleWiringTests
{
    private readonly StationDraft draft = new("0.9.0.5");

    [Theory]
    [InlineData("stock.prop.control-button-small", WiringAction.ToggleLight, "stock.lighting.strip")]
    [InlineData("stock.prop.control-switch-flush", WiringAction.ToggleLight, "stock.lighting.panel")]
    [InlineData("stock.prop.control-button", WiringAction.OpenDoor, StockCatalog.DoorId)]
    [InlineData(StationWiring.DisplayId, WiringAction.ReadHatch, StockCatalog.DockedHatchId)]
    public void ConnectionRoundTripsAndCanBeUndone(string assetId, object action, string targetAssetId)
    {
        StationModule source = Place(assetId);
        StationModule target = Place(targetAssetId);
        ModuleWire link = new((WiringAction)action, target.Id);

        Assert.True(draft.SetWire(source.Id, link));
        string file = Path.GetTempFileName();
        try
        {
            StockAsset[] catalog = StockCatalog.Read();
            StationFile.Write(file, draft, "Wiring", replace: true, catalog);
            Assert.Equal(link, StationFile.Read(file, catalog).Modules[source.Id].Wire);
        }
        finally
        {
            File.Delete(file);
        }
        draft.Undo();
        Assert.Null(draft.Modules[source.Id].Wire);
        draft.Redo();
        Assert.Equal(link, draft.Modules[source.Id].Wire);
    }

    [Fact]
    public void GroupDuplicateRemapsTheTargetAndHistoryPreservesTheCopyIds()
    {
        StationModule button = Place("stock.prop.control-button-small");
        StationModule light = Place("stock.lighting.strip");
        ModuleWire link = new(WiringAction.ToggleLight, light.Id);
        Assert.True(draft.SetWire(button.Id, link));
        Assert.Equal(link, draft.Duplicate(draft.Modules[button.Id]).Wire);

        StationModule[] copies = draft.DuplicateModules([draft.Modules[button.Id], light]);
        Assert.Equal(link with { TargetId = copies[1].Id }, Reopen().Modules[copies[0].Id].Wire);
        Assert.Equal(link, draft.Modules[button.Id].Wire);
        draft.Undo();
        Assert.False(draft.Modules.ContainsKey(copies[0].Id));
        draft.Redo();
        Assert.Equal(copies[0].Wire, draft.Modules[copies[0].Id].Wire);
    }

    [Fact]
    public void RemovingTheFixtureRestoresTheSwitchRoomDefaultAndUndoRestoresBoth()
    {
        StationModule toggle = Place(StockCatalog.LightSwitchId);
        StationModule light = Place("stock.lighting.strip");
        var room = draft.AddRoom("Stores", new Bounds(Vector3.zero, Vector3.one));
        draft.SetControlsRoom(toggle.Id, room.Id);
        ModuleWire link = new(WiringAction.ToggleLight, light.Id);
        Assert.True(draft.SetWire(toggle.Id, link));
        Assert.Equal(room.Id, Reopen().Modules[toggle.Id].ControlsRoomId);

        draft.DeleteModule(light.Id);
        Assert.Null(Reopen().Modules[toggle.Id].Wire);
        Assert.Equal(room.Id, draft.Modules[toggle.Id].ControlsRoomId);
        draft.Undo();
        Assert.Equal(link, draft.Modules[toggle.Id].Wire);
        Assert.True(draft.Modules.ContainsKey(light.Id));
        draft.Redo();
        Assert.Null(draft.Modules[toggle.Id].Wire);
    }

    [Fact]
    public void TargetPreviewShowsLightsAndIdentifiesMatedHatchesAsReadOnly()
    {
        Assert.True(StationWiring.ShowsTarget("stock.lighting.strip", WiringAction.ToggleLight));
        Assert.False(StationWiring.ShowsTarget("stock.lighting.strip", WiringAction.OpenDoor));
        Assert.True(StationWiring.ShowsTarget(StockCatalog.DockedHatchId, WiringAction.OpenDoor));
        Assert.False(StationWiring.CanTarget(StockCatalog.DockedHatchId, WiringAction.OpenDoor));
        Assert.True(StationWiring.CanTarget(StockCatalog.DockedHatchId, WiringAction.ReadHatch));
    }

    [Fact]
    public void RejectsCommandsToDockingHatchesAndRejectsDanglingFileLinks()
    {
        StationModule button = Place("stock.prop.control-button-small");
        StationModule dock = Place(StockCatalog.DockId);
        StationModule mated = Place(StockCatalog.DockedHatchId);
        Assert.False(draft.SetWire(button.Id, new ModuleWire(WiringAction.OpenDoor, dock.Id)));
        Assert.False(draft.SetWire(button.Id, new ModuleWire(WiringAction.OpenDoor, mated.Id)));
        Assert.False(draft.SetWire(button.Id, new ModuleWire(WiringAction.ReadHatch, dock.Id)));

        JObject file = StationFile.Record(draft, "Wiring");
        file["modules"]![0]!["wiring"] = new JObject
        {
            ["action"] = "ToggleLight", ["targetId"] = Guid.NewGuid().ToString()
        };
        Assert.Throws<InvalidDataException>(() => StationFile.Read(file, StockCatalog.Read()));
    }

    private StationModule Place(string assetId) => draft.Place(assetId, Pose.identity, Vector3.one, null);

    private StationDraft Reopen() => StationFile.Read(StationFile.Record(draft, "Wiring"), StockCatalog.Read());
}
