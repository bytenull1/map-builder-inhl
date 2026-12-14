using System;

namespace MapBuilder;

internal enum WiringAction { ToggleLight, OpenDoor, ReadHatch }

internal readonly record struct ModuleWire(WiringAction Action, Guid TargetId);

internal static class StationWiring
{
    internal const string DisplayId = "stock.prop.airlock-display";

    internal static bool IsButton(string assetId) => assetId is "stock.prop.control-button" or
        "stock.prop.control-button-small" or "stock.prop.control-button-flush";

    internal static bool IsStandaloneControl(string assetId) =>
        IsButton(assetId) || assetId == "stock.prop.control-switch-flush";

    internal static bool CanUse(string assetId, WiringAction action) => action switch
    {
        WiringAction.ToggleLight => IsStandaloneControl(assetId) || assetId == StockCatalog.LightSwitchId,
        WiringAction.OpenDoor => IsButton(assetId),
        WiringAction.ReadHatch => assetId == DisplayId,
        _ => false
    };

    internal static bool CanTarget(string assetId, WiringAction action) => action switch
    {
        WiringAction.ToggleLight => assetId is "stock.lighting.panel" or "stock.lighting.strip" or
            "stock.lighting.white-lamp" or "stock.lighting.purple-lamp" or "stock.lighting.street-lamp",
        WiringAction.OpenDoor => assetId is StockCatalog.DoorId or StockCatalog.BoardingHatchId,
        WiringAction.ReadHatch => assetId is StockCatalog.DockedHatchId or StockCatalog.DockId ||
            CanTarget(assetId, WiringAction.OpenDoor),
        _ => false
    };

    internal static bool IsCompatible(StationModule source, WiringAction action, StationModule target) =>
        source.Id != target.Id && CanUse(source.AssetId, action) && CanTarget(target.AssetId, action);

    internal static bool ShowsTarget(string assetId, WiringAction action) => CanTarget(assetId, action) ||
        action == WiringAction.OpenDoor && assetId == StockCatalog.DockedHatchId;

    internal static string Label(WiringAction action) => action switch
    {
        WiringAction.ToggleLight => "Toggle light",
        WiringAction.OpenDoor => "Request door open",
        WiringAction.ReadHatch => "Read hatch state",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };
}
