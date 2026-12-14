using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MapBuilder;

internal sealed class WorkspacePlaytest(GameManager game, Scene gameScene, Camera camera,
    WorkspaceScene editorScene, WorkspaceCampaignState campaignState, ManualLogSource log, Action resetFlight)
{
    private Light? editorSun;

    internal StationPlaytest? Active { get; private set; }

    internal void Start(StationDraft draft, IReadOnlyList<StockAsset> catalog, StationModule? dock)
    {
        GL.wireframe = false;
        editorSun = RenderSettings.sun;
        // Disable the workspace scene root during Playtest so editor directional lights cannot
        // compete with Playtest Sun for URP's main light slot.
        editorScene.SetActive(false);
        StationPlaytest test;
        try { test = new StationPlaytest(gameScene, draft, catalog, game, log, dock); }
        catch
        {
            RestoreEditorView();
            throw;
        }
        Active = test;
        camera.enabled = false;
        campaignState.ResumeForPlaytest(test.Camera);
        if (SoundManager.Instance != null && SoundManager.Instance.Initializing &&
            SceneLoader.Instance != null && !SceneLoader.Instance.initializationStage)
            SoundManager.Instance.ResetInitialization();
        test.Pilot.Controller.LockedCursor = true;
        log.LogInfo(dock == null ? $"Playtest started for '{draft.Name}'." :
            $"Dock approach playtest started for '{draft.Name}' at {dock.Id}.");
    }

    /// <summary>
    /// End the test and restore the editor camera and input state.
    /// </summary>
    internal string? Stop()
    {
        if (Active is not { } test) return null;
        try { campaignState.PauseAfterPlaytest(); }
        finally
        {
            try { test.Dispose(); }
            finally
            {
                Active = null;
                RestoreEditorView();
            }
        }
        return test.ExitReason ?? "Playtest ended.";
    }

    private void RestoreEditorView()
    {
        if (SceneManager.GetActiveScene() != gameScene) return;
        editorScene.SetActive(true);
        RenderSettings.sun = editorSun != null ? editorSun : null;
        if (camera != null) camera.enabled = true;
        resetFlight();
    }
}
