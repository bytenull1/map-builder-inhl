using System;
using System.Linq;
using UnityEngine;

namespace MapBuilder.Api;

public static partial class MapBuilderApi
{
    /// <summary>
    /// Visit the current campaign snapshot on the Unity thread. Each callback receives the module ID,
    /// asset ID, a borrowed live transform and the linked doorway gate, if any.
    /// Missing modules have no transform. Never mutate or retain scene references.
    /// </summary>
    public static bool TryVisitCampaignModulesV1(SpaceStation station, Action<Guid, string, Transform?, Gate?> visit)
    {
        if (station == null || station is not CampaignStation placed || SceneLoader.Instance == null ||
            SceneLoader.Instance.SaveData is not { } save || placed.Placement is not { PendingRemoval: false } record ||
            CampaignStationRecords.SavedPlacements(save) is not { } records || !records.Stations.Contains(record) ||
            records.Stations.Count(other => other.ObjectId == record.ObjectId) != 1) return false;

        if (placed.Modules.Any(m => m.Linked && (m.Module == null || m.Door == null))) return false;
        foreach (var (id, asset, module, door, linked) in placed.Modules)
            visit(id, asset, module == null ? null : module.transform, linked ? door : null);
        return true;
    }
}
