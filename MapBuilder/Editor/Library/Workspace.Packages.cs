using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Space.Data;
using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private Dictionary<Guid, List<string>> ReadPackageModelUsage() =>
        library.ModelUsage(SaveParser.SaveFilesPath, ActiveModelReferences());

    private static IEnumerable<(string Id, string Label)> ActiveModelReferences()
    {
        if (SceneLoader.Instance == null || SceneLoader.Instance.SaveData is not { } save)
            throw new InvalidOperationException("The active campaign could not be checked.");
        if (CampaignStationRecords.SavedPlacements(save) is { } record)
        {
            foreach (JValue token in record.Descendants().OfType<JValue>())
            {
                if (token.Value is string id) yield return (id, "Active campaign station");
            }
        }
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
