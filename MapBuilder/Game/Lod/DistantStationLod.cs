using System;
using System.Collections.Generic;
using UnityEngine;

using static MapBuilder.StationAssembly;
using static MapBuilder.StationLodVolumes;

namespace MapBuilder;

internal static class DistantStationLod
{
    internal static bool ReplacesInCutaway(StockAsset asset)
    {
        // The cutaway keeps editable room geometry where the distant shell omits it.
        string id = OriginalStationVisuals.LodId(asset);
        if (id is "stock.support.bay" or "stock.support.bay-thin" or "stock.support.bay-angle") return true;
        if (!OriginalStationVisuals.IsOriginal(asset))
            return OriginalStationVisuals.IsAsteroid(asset) || id.StartsWith("stock.support.", StringComparison.Ordinal) ||
                id is "stock.prop.antennas" or "solarstation.prop.array" or "fuelstation.prop.tank";
        if (asset.Source.Contains("/IndoorEnvironment[", StringComparison.Ordinal)) return false;
        return asset.Name.StartsWith("HugeFuelTank", StringComparison.Ordinal) ||
            asset.Name.StartsWith("AntennasArray", StringComparison.Ordinal) ||
            asset.Name.StartsWith("SolarPanel", StringComparison.Ordinal) &&
                OriginalStationLod.SolarAssemblyPath(asset.Source) != null ||
            asset.Name.StartsWith("Pipe02", StringComparison.Ordinal) && asset.Source.Contains("/Structures[", StringComparison.Ordinal);
    }

    /// <summary>
    /// Build a multi-material silhouette for SpaceObject OptimizationLevel.LOD matching stock stations:
    /// stock LOD materials per structural role, docking sleeves, and faceted terrain meshes.
    /// The shell has no colliders, lights, or scripts.
    /// </summary>
    internal static GameObject Build(Transform root, CampaignStation station, StationDraft draft,
        Dictionary<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)> sources,
        SpaceStation stock, GameManager game, Vector3 layoutPos, Quaternion layoutRot)
    {
        GameObject lod = Child(root, "LOD", stock != null ? stock.gameObject.layer : 0);
        CampaignLodBindings.LodPalette palette = CampaignLodBindings.ReadLodMaterials(game, stock);
        GameObject silhouette = Child(lod.transform, "Silhouette");
        BuildVisual(silhouette.transform, station.name, 0, draft,
            id => sources.TryGetValue(id, out var entry) ? entry : null, palette, station.ShellMeshes);
        silhouette.transform.SetLocalPositionAndRotation(layoutPos, layoutRot);
        lod.SetActive(false);
        return lod;
    }

    internal static void BuildVisual(Transform silhouette, string label, int layer, StationDraft draft,
        Func<string, (StockAsset Asset, Transform Source, StockGeometry Geometry)?> resolveModule,
        CampaignLodBindings.LodPalette palette, GeneratedMeshes meshes, bool editorPreview = false, bool showRoofs = true)
    {
        Material? fallbackMat = palette.WallsOutside;
        if (fallbackMat == null)
        {
            foreach (StationModule record in draft.Modules.Values)
            {
                if (resolveModule(record.AssetId) is { } entry &&
                    entry.Source.TryGetComponent(out MeshRenderer r) && r.sharedMaterial != null)
                {
                    fallbackMat = r.sharedMaterial;
                    break;
                }
            }
        }
        Material? wallsMat = palette.WallsOutside != null ? palette.WallsOutside : fallbackMat;
        Material? airlockMat = palette.Airlock != null ? palette.Airlock : wallsMat;
        Material? pilesMat = palette.Piles != null ? palette.Piles : wallsMat;
        Material? solarMat = palette.SolarPanel != null ? palette.SolarPanel : wallsMat;
        Material? barrelsMat = palette.Barrels != null ? palette.Barrels : wallsMat;

        var output = new StationLodMeshBatches(silhouette, layer);
        var rooms = new StationLodRooms();
        rooms.Build(draft, resolveModule, editorPreview, showRoofs, wallsMat, output);
        var docks = new StationLodDocks(output, airlockMat);
        var solar = new StationLodSolar(output, solarMat, airlockMat, rooms.Boxes);
        var originals = new OriginalStationLod(output, rooms, wallsMat, pilesMat, solarMat, barrelsMat,
            editorPreview, showRoofs);
        var bayPieces = new List<(string Role, StationModule Record, StockGeometry Geometry, Vector3 Center, Vector3 Size, Bounds WorldBounds)>();
        var uncoveredStructural = new List<Bounds>();

        foreach (StationModule record in draft.Modules.Values)
        {
            if (resolveModule(record.AssetId) is not { } resolved) continue;
            var (asset, _, geometry) = resolved;
            bool original = OriginalStationVisuals.IsOriginal(asset);
            if (!showRoofs && (!ReplacesInCutaway(asset) || OriginalStationVisuals.IsRoofAttachment(asset, record.Pose) ||
                original && OriginalStationVisuals.Category(asset) == StockCategory.Ceiling)) continue;
            string id = OriginalStationVisuals.LodId(asset);
            Vector3 size = Vector3.Scale(geometry.Bounds.size, record.Scale);
            Vector3 center = record.Pose.position + record.Pose.rotation * Vector3.Scale(geometry.Bounds.center, record.Scale);

            if (OriginalStationVisuals.IsAsteroid(asset))
            {
                if (!editorPreview || !OriginalStationVisuals.IsOriginal(asset))
                    output.AddMesh(record, asset, geometry, overrideMaterial: null);
            }
            else if (id.StartsWith("stock.hull.dock-", StringComparison.Ordinal))
            {
                docks.AddSleeve(record, center, size);
            }
            else if (OriginalStationVisuals.IsOriginal(asset) && asset.Name.StartsWith("Glass", StringComparison.Ordinal) &&
                asset.Source.Contains("/Airlocks[", StringComparison.Ordinal))
            {
                docks.AddPane(record, asset, geometry);
            }
            else if (id == StockCatalog.DockId)
            {
                docks.AddCollar(record, geometry, center, size);
            }
            else if (OriginalStationVisuals.IsOriginal(asset) && asset.Name.StartsWith("Airlock", StringComparison.Ordinal))
            {
                output.AddBox(airlockMat, center, size, record.Pose.rotation);
            }
            else if (asset.Category == StockCategory.Dock)
            {
                output.AddBox(airlockMat, center, size, record.Pose.rotation);
                if (id == StockCatalog.EvaAirlockId)
                {
                    // Fill the 1-tile threshold recess immediately behind the EVA airlock so it coalesces with
                    // the flanking BlockWall cheeks into a seamless WallsOutsideLOD bulkhead (matching stock stations).
                    Vector3 thresholdCenter = record.Pose.position
                        - record.Pose.forward * (StockCatalog.DockInsideOffset + StockCatalog.HorizontalStep * 0.5f)
                        + Vector3.up * (StockCatalog.WallHeight * 0.5f);
                    Vector3 thresholdSize = new(StockCatalog.HorizontalStep, StockCatalog.WallHeight, StockCatalog.HorizontalStep);
                    if (IsAxisAligned(record.Pose.rotation))
                    {
                        Bounds tb = new(thresholdCenter, thresholdSize);
                        if (!rooms.Covers(tb)) uncoveredStructural.Add(tb);
                    }
                    else
                    {
                        output.AddBox(wallsMat, thresholdCenter, thresholdSize, record.Pose.rotation);
                    }
                }
            }
            else if (id is "stock.support.bay" or "stock.support.bay-thin" or "stock.support.bay-angle")
            {
                bayPieces.Add((id, record, geometry, center, size, StationGeometryBounds.ModuleWorldBounds(record, geometry)));
            }
            else if (original)
            {
                originals.Add(record, asset, geometry, center, size, uncoveredStructural);
            }
            else if (id.StartsWith("stock.support.", StringComparison.Ordinal))
            {
                output.AddBox(pilesMat, center, size, record.Pose.rotation);
            }
            else if (id == "solarstation.prop.array")
            {
                solar.AddArray(record, geometry, size);
            }
            else if (id == "fuelstation.prop.tank")
            {
                output.AddBox(barrelsMat, center, size, record.Pose.rotation);
            }
            else if (id == "stock.prop.antennas")
            {
                // Match stock ShipyardStation/SolarStation LOD antenna: a single tall narrow cube rotated 45° around Y.
                float width = Mathf.Max(0.4f, Mathf.Abs(record.Scale.x));
                float depth = Mathf.Max(0.4f, Mathf.Abs(record.Scale.z));
                output.AddBox(wallsMat, center, new Vector3(width, size.y, depth),
                    record.Pose.rotation * Quaternion.Euler(0f, 45f, 0f));
            }
            else if (record.RoomId == null &&
                     id != StockCatalog.ElevatorId &&
                     id != "stock.hull.base" &&
                     asset.Category is StockCategory.Wall or StockCategory.Floor or StockCategory.Ceiling or StockCategory.Window or StockCategory.Room)
            {
                Bounds wb = StationGeometryBounds.ModuleWorldBounds(record, geometry);
                if (!rooms.Covers(wb))
                {
                    if (IsAxisAligned(record.Pose.rotation)) uncoveredStructural.Add(wb);
                    else output.AddBox(wallsMat, center, size, record.Pose.rotation);
                }
            }
            else if (record.RoomId == null && asset.Category == StockCategory.Prop && size.sqrMagnitude >= 4f &&
                     id != "stock.prop.hanging-bay-wire")
            {
                output.AddBox(wallsMat, center, size, record.Pose.rotation);
            }
        }

        solar.EmitBeams();
        docks.Emit(editorPreview);
        if (uncoveredStructural.Count > 0)
        {
            CoalesceAxisAlignedBoxes(uncoveredStructural);
            foreach (Bounds slab in uncoveredStructural)
                output.AddBox(wallsMat, slab.center, slab.size);
        }

        originals.Emit();
        if (bayPieces.Count > 0) StationLodBay.Emit(bayPieces, pilesMat, output.AddBox);

        if (!editorPreview && showRoofs && output.IsEmpty && wallsMat != null)
            output.AddBox(wallsMat, Vector3.zero, Vector3.one * 4f);

        output.Attach(label, meshes);
    }
}
