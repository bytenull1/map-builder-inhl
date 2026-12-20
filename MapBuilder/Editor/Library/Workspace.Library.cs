using System;
using System.IO;
using UnityEngine;


namespace MapBuilder;

internal sealed partial class Workspace
{
    private readonly WorkspaceDraftSession draftSession;
    internal bool IsDirty => library.Dirty;
    internal string Status => status;

    private void SaveCurrentDraft()
    {
        if (library.CurrentPath is { } path) prefabPanel.RequestSave(path, Draft.Name);
        else prefabPanel.ShowSaveAs();
    }

    private void ShowEntryCoordinates() => prefabPanel.ShowEntryCoordinates();

    private void RequestPlaytest()
    {
        if (projection.MissingModules > 0)
        {
            status = "Replace the missing modules marked in amber before playtesting.";
            return;
        }
        if (!RoomAt(Draft.EntryPoint.position).HasValue)
        {
            SetTool(Draft.Rooms.Count == 0 ? WorkspaceTool.Room : WorkspaceTool.Entry);
            status = Draft.Rooms.Count == 0 ? "Draw a room over the floor, then place the entry." :
                "Click a floor tile inside exactly one room to set the entry point.";
            return;
        }
        prefabPanel.Run("Playtest", () =>
        {
            if (!HasWalkableFloor(Draft.EntryPoint.position))
                throw new InvalidDataException("The playtest spawn has no floor at its height. Use Entry to click a walkable surface.");
            BeginPlaytest();
        });
    }

    private void DrawLibraryDialog() => prefabPanel.Draw(status,
        new(PanelControls, styles.WrappedLabelStyle, styles.RichWrappedLabelStyle, styles.PrefabTitleStyle,
            styles.FooterStyle, styles.MutedCenteredStyle, styles.ListButtonStyle, styles.ActiveListButtonStyle,
            styles.WellBoxStyle, WorkspaceGui.BeginPanel, DrawPlacementDialog, DrawCampaignStations,
            DrawStockComparisonOptions, DrawBlockbenchImport));

    private void DrawPlacementDialog(float height)
    {
        gui.Heading("Place saved prefab in campaign");
        placementDialog.Draw(height, new(styles.ButtonLabelStyle, styles.ButtonStyle, styles.WrappedLabelStyle, styles.WorldLabelStyle),
            gui.TextField, (label, action, enabled) => gui.Button(label, action, enabled), RequestCampaignPlacement,
            () => status = "");
    }

    private void OnDialogOpened()
    {
        ResetFlight();
        if (tool == WorkspaceTool.Place) UpdatePreview(null);
        status = "";
    }

    private void OnDialogClosed()
    {
        gui.ClearFocusNextDraw();
        placementDialog.Close();
        status = "";
    }

    /// <summary>
    /// Stage a complete scene projection before replacing the active draft and its edit history.
    /// </summary>
    private void ReplaceDraft(StationDraft draft, string? path, bool fromRecovery = false, bool fromTemplate = false,
        StationLibrary.PrefabEntry? source = null, Action? beforeActivate = null)
    {
        string? recoveryWarning = draftSession.Replace(draft, path, fromRecovery, fromTemplate, source,
            beforeActivate, () => SetTool(WorkspaceTool.Select));
        wiringState = null;
        guides.InvalidateWiring();
        wiringButtons.Clear();
        hiddenModules.Clear();
        unpickableModules.Clear();
        SetIsolatedRoom(null);
        SetCameraView(CameraView.Perspective);
        comparison.Reframe(Draft);
        shading.InvalidateDraft();
        UpdateViewMode();
        workspaceGrid.InvalidateBounds();
        hierarchy.Reset();
        placement.InvalidateIndex();
        SelectModule(null);
        activeRoom = null;
        inspector.Reset();
        inspectorScroll = Vector2.zero;
        placementPreview.ResetRotation();
        ApplyGridElevation();
        workspaceGrid.Update(Draft, Camera);
        if (path != null && Draft.Modules.Count > 0 && !File.Exists(PrefabSummary.ExteriorPhotoPath(path)))
        {
            CaptureExteriorPhoto(path);
        }
        prefabPanel.Close();
        status = recoveryWarning ?? (fromRecovery ? "Recovered unsaved edits. Use Save As to keep this draft." :
            fromTemplate ? $"Opened {draft.Name} as a new draft." : source != null ? $"Opened {draft.Name}. Use Save As to save a local copy." :
            path == null ? "New station." : $"Opened {Path.GetFileName(path)}.");
    }

    private void UpdateRecovery()
    {
        if (draftSession.SnapshotIfDue() is { } warning) status = warning;
    }

    /// <summary>
    /// Attempt to snapshot unsaved edits and surface any write failure in the editor status.
    /// </summary>
    internal void FlushRecovery()
    {
        if (draftSession.Snapshot() is { } warning) status = warning;
    }
}
