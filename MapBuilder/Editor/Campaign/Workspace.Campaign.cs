using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace MapBuilder;

internal sealed partial class Workspace
{
    private CampaignStationRemoval.Entry[] campaignStationEntries = [];
    private Vector2 campaignStationScroll;

    private void ShowCampaignStations()
    {
        campaignStationScroll = Vector2.zero;
        campaignStationEntries = CampaignStationRemoval.Entries(SceneLoader.Instance.SaveData);
        prefabPanel.Show(PrefabLibraryPanel.Dialog.CampaignStations);
    }

    private void DrawCampaignStations()
    {
        gui.Heading("Campaign stations");
        GUILayout.Label("Save the campaign and reload that save to apply scheduled removals.", styles.WrappedLabelStyle);
        if (campaignStationEntries.Length == 0)
            GUILayout.Label("This campaign has no Map Builder placements.", styles.WrappedLabelStyle);
        campaignStationScroll = GUILayout.BeginScrollView(campaignStationScroll);
        foreach (CampaignStationRemoval.Entry station in campaignStationEntries)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(station.Pending ? $"{station.Name} (removal scheduled)" : station.Name,
                styles.StationNameStyle, GUILayout.ExpandWidth(true));
            gui.Button(station.Pending ? "Cancel removal" : "Remove", () => RequestCampaignRemoval(station),
                true, GUILayout.Width(130f));
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();
    }

    private void RequestCampaignRemoval(CampaignStationRemoval.Entry station)
    {
        if (station.Pending) SetCampaignRemoval(station, pending: false);
        else prefabPanel.Confirm($"Remove {station.Name} from this campaign on reload?", "Schedule removal",
            () => SetCampaignRemoval(station, pending: true),
            station.LooseItemCount > 0
                ? $"{station.LooseItemCount} saved loose item record(s) in its rooms will be deleted with the station when the removal is applied."
                : null);
    }

    private void SetCampaignRemoval(CampaignStationRemoval.Entry station, bool pending)
    {
        ShowCampaignStations();
        prefabPanel.Run("Campaign removal", () =>
        {
            CampaignStationRemoval.SetPending(game, SceneLoader.Instance.SaveData, station.Id, pending);
            campaignStationEntries = CampaignStationRemoval.Entries(SceneLoader.Instance.SaveData);
            status = pending ? $"Scheduled removal of {station.Name}. Save the campaign, then reload that save." :
                $"Cancelled removal of {station.Name}. Save the campaign to keep this change.";
        });
    }

    private void ShowCampaignPlacement()
    {
        if (!library.HasSavedPrefab || IsDirty)
        {
            status = "Save this prefab before placing it in the campaign.";
            return;
        }
        StationModule[] docks = Draft.Modules.Values.Where(module => module.AssetId == StockCatalog.DockId).ToArray();
        StationModule? dock = docks.Length == 1 ? docks[0] : Array.Find(docks, module => module.Id == selectedModule);
        if (dock == null)
        {
            status = docks.Length == 0 ? "Add and save a Docking airlock before placing this prefab." :
                "Select the Docking airlock to use for this placement.";
            return;
        }
        prefabPanel.Run("Campaign placement", () => ShowCampaignMap(dock));
    }

    private void ShowCampaignMap(StationModule dock)
    {
        CampaignDocking.FindAirlock(Draft, dock.Id);
        ValidateDockFloor(dock);
        if (projection.MissingModules > 0) throw new InvalidDataException("Replace the missing assets marked in amber and save the prefab.");
        placementDialog.Initialize(dock, Draft, projection.KnownGeometry);
        prefabPanel.Show(PrefabLibraryPanel.Dialog.Campaign);
    }

    private void RequestCampaignPlacement() => prefabPanel.Run("Campaign placement", () =>
    {
        if (campaign == null || !library.HasSavedPrefab) return;
        if (placementDialog.SelectedPosition is not { } selected) throw new InvalidDataException("Click the map to select a location.");
        if (!placementDialog.TryYaw(out float rotation)) throw new InvalidDataException("Enter a finite station yaw in degrees.");
        string name = placementDialog.DestinationName;
        StationDraft saved = library.ReadSaved();
        var (dock, _) = CampaignDocking.FindAirlock(saved, placementDialog.AirlockId);
        ValidateDockFloor(dock);
        campaign.Place(game, saved, placementDialog.AirlockId, name, CampaignFlightMap.FlightPosition(selected), rotation, placementDialog.Global);
        prefabPanel.Close();
        status = placementDialog.Global ? $"Placed {name} and saved its World Pack. Save the campaign to keep this placement." :
            $"Placed {name}. Save the campaign to keep the station.";
    });

    private void ValidateDockFloor(StationModule dock)
    {
        Vector3 entry = CampaignDocking.DockInteriorPoint(dock.Pose);
        if (!HasWalkableFloor(entry))
            throw new InvalidDataException($"Docking airlock at {dock.Pose.position.ToString("F2", CultureInfo.InvariantCulture)} has no aligned floor at {entry.ToString("F2", CultureInfo.InvariantCulture)}. Snap its station-side threshold to a floor edge at the same height.");
    }
}
