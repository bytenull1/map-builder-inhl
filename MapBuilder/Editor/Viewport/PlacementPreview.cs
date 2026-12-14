using UnityEngine;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class PlacementPreview(DraftSceneProjection projection)
{
    internal GameObject? Visual { get; private set; }
    internal PlacementPose? Candidate { get; set; }
    internal float Yaw { get; private set; }

    internal bool Rebuild(StockAsset asset, float elevation, bool showRoofs, ViewportWireframe? wireframe, ViewportClay? clay = null)
    {
        if (Visual != null)
        {
            Visual.SetActive(false);
            Object.Destroy(Visual);
        }

        Visual = null;
        Candidate = null;
        StockGeometry? stock = projection.ResolveGeometry(asset);
        if (stock == null) return false;
        Visual = projection.CreateVisual(asset.Name + " preview", stock, stock.Scale);
        if (asset.Category == StockCategory.Room) StockGeometry.SetShellRoof(Visual, showRoofs);
        wireframe?.Apply(Visual, asset.Category);
        clay?.Apply(Visual, asset.Category);
        Workspace.ApplyPose(Visual.transform,
            new Pose(new Vector3(0f, elevation, 0f), Quaternion.Euler(0f, Yaw + asset.PlacementYaw, 0f)));
        return true;
    }

    internal void SetToolActive(bool active)
    {
        if (Visual != null) Visual.SetActive(active);
    }

    internal void Refresh(StockAsset asset, bool showRoofs)
    {
        if (Visual == null) return;
        if (Candidate is not { } placement)
        {
            Visual.SetActive(false);
            return;
        }
        Visual.SetActive(showRoofs || (asset.Category != StockCategory.Ceiling &&
            !OriginalStationVisuals.IsCeilingFixture(asset, placement.Pose)));
        Workspace.ApplyPose(Visual.transform, placement.Pose);
    }

    internal void Rotate(float degrees) => Yaw = Mathf.Repeat(Yaw + degrees, 360f);
    internal void ResetRotation() => Yaw = 0f;
}
