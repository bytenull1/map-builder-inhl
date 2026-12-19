using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

internal sealed class PlacementStroke(DraftSceneProjection projection)
{
    private readonly List<Instance> stroke = [];
    private readonly HashSet<Vector3Int> strokeCells = [];
    private bool painting;
    private Vector2? lastPaintPixel;

    internal bool Active => painting;
    internal Vector2? LastPixel { get => lastPaintPixel; set => lastPaintPixel = value; }

    internal void Begin(StationDraft draft, string id)
    {
        painting = true;
        foreach (StationModule module in draft.Modules.Values)
        {
            if (module.AssetId == id) strokeCells.Add(BrushCell(module.Pose.position));
        }
    }

    private static Vector3Int BrushCell(Vector3 position) => new(
        Mathf.RoundToInt(position.x * 256f), Mathf.RoundToInt(position.y * 256f), Mathf.RoundToInt(position.z * 256f));

    internal void Stamp(PlacementPose placement, StockAsset asset, Guid? activeRoom)
    {
        if (!strokeCells.Add(BrushCell(placement.Pose.position))) return;
        StockGeometry stock = projection.KnownGeometry(asset.Id)
            ?? throw new InvalidOperationException("Missing placement geometry.");
        var module = new StationModule(Guid.NewGuid(), asset.Id, placement.Pose, stock.Scale, activeRoom, false);
        GameObject visual = projection.CreateVisual(asset.Name, stock, stock.Scale);
        Workspace.ApplyPose(visual.transform, module.Pose);
        stroke.Add(new Instance(visual, module, []));
    }

    internal bool Finish(StationDraft draft, bool commit, Action<Guid> select)
    {
        painting = false;
        lastPaintPixel = null;
        strokeCells.Clear();
        if (stroke.Count == 0) return false;
        if (commit)
        {
            draft.PlaceStroke(stroke.Select(stamp => stamp.Module).ToArray());
            select(stroke[^1].Module.Id);
        }
        foreach (Instance stamp in stroke) DraftSceneProjection.DestroyInstance(stamp);
        stroke.Clear();
        return commit;
    }
}
