using System;
using System.Collections.Generic;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MapBuilder;

internal sealed class WorkspaceCampaignState(GameManager game, Scene gameScene) : IDisposable
{
    private const TimeScaleSource WorkspacePause = (TimeScaleSource)0x4D42;
    private readonly InputHandler input = game.InputHandler;
    private readonly List<Behaviour> hidden = [];
    private readonly List<Canvas> hiddenOverlays = [];
    private readonly List<GameObject> suspendedCampaign = [];
    private readonly Light? campaignSun = RenderSettings.sun;
    private bool suspended;
    private bool paused;
    private bool cursorOwned;
    private CursorLockMode priorLock;
    private bool priorVisible;
    private bool priorCursorIntent;
    private Bus musicBus;
    private bool? priorMusicPause;
    private MusicManager? music;
    private bool priorMusicLock;

    /// <summary>
    /// Take ownership of campaign input, time, and rendering. Record state as it is acquired
    /// so <see cref="Dispose"/> can restore it after partial setup.
    /// </summary>
    internal void Acquire(Camera editorCamera)
    {
        priorLock = Cursor.lockState;
        priorVisible = Cursor.visible;
        priorCursorIntent = InputHandler.CursorVisible;
        cursorOwned = true;
        suspended = true;
        input.Suspend();
        paused = true;
        GameTime.Set(WorkspacePause, 0f);
        musicBus = RuntimeManager.GetBus("bus:/master/music");
        if (musicBus.getPaused(out bool musicPaused) == FMOD.RESULT.OK &&
            musicBus.setPaused(true) == FMOD.RESULT.OK)
            priorMusicPause = musicPaused;
        music = MusicManager.Instance;
        if (music != null)
        {
            priorMusicLock = music.lockedMusic;
            music.lockedMusic = true;
        }

        foreach (Camera camera in Camera.allCameras)
        {
            if (camera != editorCamera) Hide(camera);
        }
        HideSceneCanvases();
        Space.Player pilot = Space.Players.Local;
        if (game.GameCanvas != null && game.GameCanvas.HelmetOverlay != null &&
            pilot != null && pilot.EquipmentSystem.SuitEquipped &&
            !game.GameCanvas.HelmetOverlay.Enabled)
        {
            // Entering right after save load can interrupt HelmetAnimator.EquipRoutine mid-slide.
            PlaytestEquipment.SettleHelmetOverlay(game.GameCanvas.HelmetOverlay, equipped: true);
        }
        SuspendCampaignWorld();
    }

    internal static bool ShouldHideOverlayCanvas(bool sameScene, bool enabled, RenderMode renderMode) =>
        sameScene && enabled && renderMode != RenderMode.WorldSpace;

    private void HideSceneCanvases()
    {
        Transform? gameCanvasRoot = game.GameCanvas != null ? game.GameCanvas.transform : null;
        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            if (canvas == null || !ShouldHideOverlayCanvas(canvas.gameObject.scene == gameScene, canvas.enabled, canvas.renderMode))
                continue;
            if (gameCanvasRoot != null && canvas.transform.IsChildOf(gameCanvasRoot))
            {
                if (!hidden.Contains(canvas)) hidden.Add(canvas);
            }
            else if (!hiddenOverlays.Contains(canvas))
            {
                hiddenOverlays.Add(canvas);
            }
            canvas.enabled = false;
        }
    }

    private void SuspendCampaignWorld()
    {
        Space.Player? pilot = Space.Players.Local;
        void Suspend(GameObject? target)
        {
            if (target == null || !target.activeSelf) return;
            if ((pilot != null && pilot.transform.IsChildOf(target.transform)) || game.transform.IsChildOf(target.transform))
                return;
            suspendedCampaign.Add(target);
            target.SetActive(false);
        }
        Suspend(game.WorldAnchor != null ? game.WorldAnchor.gameObject : null);
        Suspend(game.PlayerShip != null ? game.PlayerShip.gameObject : null);
        foreach (GameObject sceneRoot in gameScene.GetRootGameObjects())
            if (sceneRoot.name == "StaticObjects") Suspend(sceneRoot);
        // Suspending StaticObjects/WorldAnchor cancels any pending Docker init timer before it can
        // call SoundManager.EndInitialization(), which would leave bus:/master/sfx muted permanently.
        if (SoundManager.Instance != null && SoundManager.Instance.Initializing &&
            SceneLoader.Instance != null && !SceneLoader.Instance.initializationStage)
            SoundManager.Instance.ResetInitialization();
    }

    private void Hide(Behaviour behaviour)
    {
        hidden.Add(behaviour);
        behaviour.enabled = false;
    }

    internal void ResumeForPlaytest(Camera playtestCamera)
    {
        foreach (Behaviour behaviour in hidden)
            if (behaviour != null && (behaviour == playtestCamera || behaviour is Canvas)) behaviour.enabled = true;
        input.Resume();
        suspended = false;
        GameTime.Clear(WorkspacePause);
        paused = false;
    }

    internal void PauseAfterPlaytest()
    {
        if (!suspended)
        {
            suspended = true;
            input.Suspend();
        }
        paused = true;
        GameTime.Set(WorkspacePause, 0f);
        foreach (Behaviour behaviour in hidden)
            if (behaviour != null) behaviour.enabled = false;
        HideSceneCanvases();
    }

    public void Dispose()
    {
        foreach (GameObject world in suspendedCampaign)
        {
            if (world != null) world.SetActive(true);
        }
        suspendedCampaign.Clear();
        if (SceneManager.GetActiveScene() == gameScene)
            RenderSettings.sun = campaignSun != null ? campaignSun : null;
        foreach (Canvas overlay in hiddenOverlays)
        {
            if (overlay != null) overlay.enabled = true;
        }
        hiddenOverlays.Clear();
        foreach (Behaviour behaviour in hidden)
        {
            if (behaviour != null) behaviour.enabled = true;
        }
        try
        {
            if (suspended && input != null) input.Resume();
        }
        finally
        {
            if (paused) GameTime.Clear(WorkspacePause);
            if (music != null) music.lockedMusic = priorMusicLock;
            if (priorMusicPause is { } musicPaused && musicBus.isValid()) musicBus.setPaused(musicPaused);
            if (cursorOwned && SceneManager.GetActiveScene() == gameScene)
            {
                InputHandler.CursorVisible = priorCursorIntent;
                Cursor.lockState = priorLock;
                Cursor.visible = priorVisible;
            }
        }
    }
}
