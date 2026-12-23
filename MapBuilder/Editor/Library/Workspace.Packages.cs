using System;
using System.Collections.Generic;
using System.Linq;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private Dictionary<Guid, List<string>> ReadPackageModelUsage() =>
        library.ModelUsage(SaveParser.SaveFilesPath, ActiveModelReferences());

    private static string? PrefabUsage(Guid prefabId)
    {
        if (SceneLoader.Instance == null || SceneLoader.Instance.SaveData is not { } save) return null;
        string[] names = CampaignStationRecords.StationNamesUsingPrefab(save, prefabId);
        return names.Length == 0 ? null :
            $"This prefab is placed in the active campaign as {string.Join(", ", names.Select(name => $"'{name}'"))}. Remove those stations first.";
    }

    private static IEnumerable<(string Id, string Label)> ActiveModelReferences()
    {
        if (SceneLoader.Instance == null || SceneLoader.Instance.SaveData is not { } save)
            throw new InvalidOperationException("The active campaign could not be checked.");
        foreach (string id in CampaignStationRecords.SavedAssetIds(save))
            yield return (id, "Active campaign station");
        foreach (GrabbableData item in save.objectsData.OfType<GrabbableData>())
        {
            if (item.PrefabName is { } id) yield return (id, "Active campaign item");
        }
        foreach (Grabbable item in UnityEngine.Object.FindObjectsByType<Grabbable>(FindObjectsInactive.Include))
        {
            if (item.Data?.PrefabName is { } id) yield return (id, "Live campaign item");
        }
    }

    private void RefreshPackageAssets(Guid? archived)
    {
        if (archived is { } id)
        {
            string key = $"{PrefabPackages.AssetPrefix}{id:N}";
            StockAsset? asset = catalog.FirstOrDefault(entry => entry.Id == key && entry.FromPrefabPackage);
            if (asset != null) asset.ArchivedPackageModel = true;
            if (catalog[assetIndex].Id == key) ShowAsset(0);
        }
        else if (blockbenchAssets?.LoadPackages() is > 0)
        {
            log.LogWarning("Some installed prefab models could not be loaded. See the asset warnings for filenames.");
        }
        assetBrowser.RefreshImports();
        projection.RetryImportedAssets();
    }
}
