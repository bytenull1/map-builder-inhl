using System;
using System.Collections.Generic;
using UnityEngine;

using static MapBuilder.StationLodVolumes;

namespace MapBuilder;

internal sealed class OriginalStationLod(StationLodMeshBatches output, StationLodRooms rooms,
    Material? wallsMat, Material? pilesMat, Material? solarMat, Material? barrelsMat,
    bool editorPreview, bool showRoofs)
{
    private sealed record BoxRun(Material? Material, Quaternion Rotation, Vector3 Gap, List<Bounds> Parts);

    private readonly List<Bounds> axisAlignedSupports = [];
    private readonly Dictionary<string, List<BoxRun>> boxRuns = new(StringComparer.Ordinal);

    internal void Add(StationModule record, StockAsset asset, StockGeometry geometry,
        Vector3 center, Vector3 size, List<Bounds> uncoveredStructural)
    {
        StockCategory category = editorPreview
            ? OriginalStationVisuals.Category(asset) : OriginalStationVisuals.StructuralCategory(asset);
        bool structural = category is StockCategory.Floor or StockCategory.Ceiling or StockCategory.Wall or StockCategory.Window;
        if (!editorPreview)
        {
            if (structural) output.AddMesh(record, asset, geometry, wallsMat);
            else if (category == StockCategory.Trim)
            {
                Material? material = pilesMat;
                if (asset.Name.StartsWith("SolarPanel", StringComparison.Ordinal)) material = solarMat;
                else if (asset.Name.StartsWith("HugeFuelTank", StringComparison.Ordinal)) material = barrelsMat;
                else if (asset.Name.StartsWith("AntennasArray", StringComparison.Ordinal)) material = wallsMat;
                output.AddMesh(record, asset, geometry, material);
            }
            return;
        }

        string name = asset.Name;
        string source = asset.Source;
        if (source.Contains("/IndoorEnvironment[", StringComparison.Ordinal) ||
            name.StartsWith("Glass", StringComparison.Ordinal) ||
            name.StartsWith("BlockWallInside", StringComparison.Ordinal)) return;

        Quaternion rotation = record.Pose.rotation;
        Bounds bounds = StationGeometryBounds.ModuleWorldBounds(record, geometry);
        if (structural && showRoofs && rooms.OriginalBody.Exists(body => Contains(body, bounds, 0.10f))) return;

        if (name.StartsWith("SolarPanel", StringComparison.Ordinal) && SolarAssemblyPath(source) is { } array)
        {
            AddToRun(array, solarMat, center, new Vector3(size.x, 0.20f * record.Scale.y, size.z),
                rotation, new Vector3(0.20f, 0.02f, 0.20f));
        }
        else if (name.StartsWith("AntennasArray", StringComparison.Ordinal))
        {
            output.AddBox(wallsMat, center, new Vector3(Mathf.Min(size.x, record.Scale.x), size.y,
                Mathf.Min(size.z, record.Scale.z)), rotation);
        }
        else if (name.StartsWith("HugeFuelTank", StringComparison.Ordinal))
        {
            output.AddBox(barrelsMat, center, size, rotation);
        }
        else if (name.StartsWith("Pipe02", StringComparison.Ordinal) && source.Contains("/Structures[", StringComparison.Ordinal))
        {
            // The omitted pipe collars bridge a 0.50 m gap in the stock Fuel runs.
            AddToRun("exterior pipes", pilesMat, center, size, rotation, new Vector3(0.04f, 0.52f, 0.04f));
        }
        else if (name.StartsWith("BlockStairs", StringComparison.Ordinal))
        {
            // A ramp follows the rise of the steps while hiding their treads and rails.
            float rise = StockCatalog.HorizontalStep * record.Scale.y;
            Quaternion pitch = Quaternion.Euler(-Mathf.Atan2(rise, size.z) * Mathf.Rad2Deg, 0f, 0f);
            float length = new Vector2(rise, size.z).magnitude;
            AddToRun("exterior stairs", wallsMat, center,
                new Vector3(size.x, Mathf.Min(size.y, 0.30f), length), rotation * pitch, Vector3.one * 0.10f);
        }
        else if (structural)
        {
            if (IsAxisAligned(rotation)) uncoveredStructural.Add(bounds);
            else output.AddBox(wallsMat, center, size, rotation);
        }
        else if (category == StockCategory.Trim)
        {
            if (IsAxisAligned(rotation)) axisAlignedSupports.Add(bounds);
            else AddToRun("inclined supports", pilesMat, center, size, rotation, Vector3.one * 0.06f);
        }
    }

    internal void Emit()
    {
        CoalesceAxisAlignedBoxes(axisAlignedSupports);
        foreach (Bounds support in axisAlignedSupports) output.AddBox(pilesMat, support.center, support.size);
        foreach (List<BoxRun> runs in boxRuns.Values)
            foreach (BoxRun run in runs)
            {
                foreach (Bounds bounds in ConnectedVolumes(run.Parts, run.Gap))
                    output.AddBox(run.Material, run.Rotation * bounds.center, bounds.size, run.Rotation);
            }
    }

    private void AddToRun(string key, Material? material, Vector3 center, Vector3 size, Quaternion rotation, Vector3 gap)
    {
        if (!boxRuns.TryGetValue(key, out List<BoxRun>? runs))
        {
            runs = [];
            boxRuns.Add(key, runs);
        }
        BoxRun? run = runs.Find(candidate => Quaternion.Angle(candidate.Rotation, rotation) < 0.5f);
        if (run == null)
        {
            run = new BoxRun(material, rotation, gap, []);
            runs.Add(run);
        }
        Quaternion inverse = Quaternion.Inverse(run.Rotation);
        var relative = new Pose(inverse * center, inverse * rotation);
        run.Parts.Add(StationGeometryBounds.TransformBounds(new Bounds(Vector3.zero, size), relative, Vector3.one));
    }

    internal static string? SolarAssemblyPath(string locator)
    {
        const string mount = "/SolarPanels[0]/SolarPanel[";
        int start = locator.IndexOf(mount, StringComparison.Ordinal);
        if (start < 0) return null;
        int end = locator.IndexOf('/', start + mount.Length);
        return end < 0 ? null : locator[..end];
    }
}
