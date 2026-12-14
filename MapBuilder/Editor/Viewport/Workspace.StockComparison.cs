using System.Collections.Generic;
using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private StationLibrary.PrefabEntry[] comparisonPrefabs = [];
    private Vector2 comparisonScroll;
    private string? ComparisonViewHint => !comparison.IsVisible ? null : comparison.Layout == null
        ? "This stock reference uses Normal view. View controls still apply to the draft."
        : comparison.LodFallback ? "The reference has no LOD preview. Its textured geometry is shown." : null;

    private void OpenComparisonDialog()
    {
        comparisonPrefabs = library.OpenEntries();
        prefabPanel.Show(PrefabLibraryPanel.Dialog.Compare);
    }

    private void DrawStockComparisonOptions()
    {
        gui.Heading("Read-only station comparison");
        comparisonScroll = GUILayout.BeginScrollView(comparisonScroll, GUILayout.MaxHeight(260f));
        GUILayout.Label("Stock stations", styles.ButtonLabelStyle);
        foreach (SpaceStation station in OriginalStations())
            gui.Button(station.name, () => prefabPanel.Run("Compare stock station", () => ShowStockComparison(station)));
        if (comparisonPrefabs.Length > 0)
        {
            GUILayout.Space(6f);
            GUILayout.Label("Library prefabs", styles.ButtonLabelStyle);
            foreach (StationLibrary.PrefabEntry entry in comparisonPrefabs)
            {
                StationLibrary.PrefabEntry chosen = entry;
                gui.Button(chosen.Label, () => prefabPanel.Run("Compare prefab", () => ShowPrefabComparison(chosen)));
            }
        }
        GUILayout.EndScrollView();
        if (comparison.HasReference) gui.Button("Hide reference", () => { comparison.Clear(); prefabPanel.Close(); });
    }

    private IEnumerable<SpaceStation> OriginalStations()
    {
        foreach (Transform destination in game.WorldObjects)
            if (destination != null && destination.TryGetComponent<SpaceStation>(out var station) && station is not CampaignStation)
                yield return station;
    }

    private void ShowStockComparison(SpaceStation station)
    {
        var stock = new StockStationSource(station, projection.AssetFor);
        string? sample = stock.Content.name switch
        {
            "ShipyardStationParts" => "ShipyardStation (Original)",
            "FuelStationParts" => "FuelStation (Original)",
            "OxygenStationParts" => "OxygenStation (Original)",
            "SolarStationParts" => "SolarStation (Original)",
            _ => null
        };
        SetCameraView(CameraView.Perspective);
        SetIsolatedRoom(null);
        if (sample != null) comparison.Show(library.ReadSample(sample), Draft, station.name);
        else comparison.Show(stock, Draft, station.name);
        FinishComparison($"{station.name} stock reference");
    }

    private void ShowPrefabComparison(StationLibrary.PrefabEntry entry)
    {
        StationDraft other = entry.Read();
        SetCameraView(CameraView.Perspective);
        SetIsolatedRoom(null);
        comparison.Show(other, Draft, entry.Label);
        FinishComparison($"'{entry.Label}' reference");
    }

    private void FinishComparison(string label)
    {
        RefreshComparisonView();
        prefabPanel.Close();
        status = ComparisonViewHint ?? $"{label} is to the right of the editable draft.";
    }

    private void RefreshComparisonView()
    {
        if (comparison.Layout is not { } layout) return;
        comparison.ClearLod();
        bool lod = ViewMode == ViewportViewMode.Lod && comparison.TryBuildLod((parent, layout, meshes) =>
            shading.BuildLodPreview(parent, layout, meshes, showCeilings), log);
        foreach (var (visual, asset, module) in comparison.Modules)
        {
            if (asset.Category == StockCategory.Room) StockGeometry.SetShellRoof(visual, showCeilings);
            bool roofVisible = showCeilings || !IsHiddenWithRoof(asset, module, layout);
            bool replacedByLod = lod && (showCeilings || DistantStationLod.ReplacesInCutaway(asset));
            visual.SetActive(roofVisible && !replacedByLod);
            if (ViewMode == ViewportViewMode.Wireframe) shading.ApplyModuleWireframe(visual, asset);
            else if (ViewMode == ViewportViewMode.Clay) shading.ApplyModuleClay(visual, asset);
        }
    }
}
