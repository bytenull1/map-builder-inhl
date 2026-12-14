using System;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private Guid? isolatedRoom;
    private int isolatedVisibilityVersion = -1;
    private bool validatingLayout;

    private bool IsModuleVisible(StationDraft draft, StationModule module, StockAsset? asset) =>
        (validatingLayout || !ReferenceEquals(draft, Draft) || !hiddenModules.Contains(module.Id)) &&
        InRoomView(draft, module) && (showCeilings || asset == null || !IsHiddenWithRoof(asset, module, draft));

    private bool HasHiddenModules()
    {
        foreach (Guid id in hiddenModules)
            if (Draft.Modules.ContainsKey(id)) return true;
        return false;
    }

    private bool InRoomView(StationDraft draft, StationModule module) =>
        !isolatedRoom.HasValue || module.RoomId == isolatedRoom ||
        draft.Links.TryGetValue(module.Id, out DoorwayLink? link) &&
        (link.FrontRoomId == isolatedRoom || link.BackRoomId == isolatedRoom);

    private void ToggleRoomIsolation()
    {
        if (isolatedRoom.HasValue)
        {
            SetIsolatedRoom(null);
            return;
        }
        if (activeRoom is not { } room || !Draft.Rooms.ContainsKey(room)) return;
        if (ViewMode == ViewportViewMode.Lod) SetViewMode(ViewportViewMode.Normal);
        SetIsolatedRoom(room);
        if (!inspectRoom)
        {
            selectedModules.RemoveWhere(id => !InRoomView(Draft, Draft.Modules[id]));
            if (selectedModule is { } primary && !selectedModules.Contains(primary)) selectedModule = FirstSelectedId();
            if (selectedModules.Count == 0) SelectHierarchyRoom(room);
        }
        FrameSelection();
    }

    private void SetIsolatedRoom(Guid? room)
    {
        if (room == isolatedRoom) return;
        CancelGesture();
        isolatedRoom = room;
        RefreshDraftVisibility();
        comparison.SetVisible(!room.HasValue);
    }

    private void RefreshDraftVisibility()
    {
        foreach (Instance instance in projection.Instances)
        {
            StationModule module = instance.Module;
            StockAsset? asset = projection.AssetFor(module.AssetId);
            instance.Object.SetActive(IsModuleVisible(Draft, module, asset));
            if (asset?.Category == StockCategory.Room)
                StockGeometry.SetShellRoof(instance.Object, showCeilings);
        }
        projection.InvalidatePhysics();
        isolatedVisibilityVersion = Draft.Version;
    }
}
