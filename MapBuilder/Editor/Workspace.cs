using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using InputKeyboard = UnityEngine.InputSystem.Keyboard;

namespace MapBuilder;

/// <summary>
/// Owns the editor scene and suspends campaign input and time while the workspace is open.
/// Projects the library draft into the scene and hands input and rendering to the active playtest.
/// </summary>
internal sealed partial class Workspace : IDisposable
{
    private static readonly Vector3 Origin = WorkspaceScene.Origin;
    internal const int Layer = WorkspaceScene.Layer;

    private readonly IReadOnlyList<StockAsset> catalog;
    private readonly BlockbenchAssets? blockbenchAssets;
    private readonly AssetThumbnails thumbnails;
    private readonly AssetBrowserPanel assetBrowser;
    private readonly WorkspaceLayout panelLayout;
    private readonly WorkspaceGui gui;
    private readonly AssetBrowserPanel.Controls browserControls;
    private readonly DraftHierarchyPanel.Actions hierarchyActions;
    private readonly WorkspaceToolbar toolbar;
    private readonly WorkspaceViewportInput viewportInput;
    private readonly DraftHierarchyPanel hierarchy;
    private readonly DraftInspectorPanel inspector;
    private readonly DraftSceneProjection projection;
    private readonly StationLibrary library;
    private readonly PrefabLibraryPanel prefabPanel;
    private readonly ManualLogSource log;
    private readonly GameManager game;
    private readonly WorkspaceCampaignState campaignState;
    private readonly bool canPlaytest;
    private readonly CampaignStations? campaign;
    private readonly CampaignPlacementDialog placementDialog;
    private readonly WorkspaceScene editorScene = new();
    private readonly WorkspacePlaytest? playtest;
    private readonly ViewportPlacement placement;
    private readonly ViewportTransformGesture transformGesture;
    private readonly ViewportGuides guides;
    private readonly ViewportSelectionOutline selectionOutline;
    private readonly StockStationComparison comparison;
    private readonly WorkspaceGrid workspaceGrid = new();
    private readonly ViewportBackgroundRenderer viewportBackground;
    private readonly ViewportNavigation navigation = new();
    private readonly SpawnMarker spawnMarker;

    internal Scene GameScene { get; }
    internal Camera Camera { get; }
    internal GameObject? Preview => placementPreview.Visual;
    internal StationDraft Draft => library.Draft;
    internal StationPlaytest? Playtest => playtest?.Active;

    internal Workspace(Scene gameScene, GameManager game, IReadOnlyList<StockAsset> assets, StationLibrary library,
        ManualLogSource log, bool canPlaytest, ConfigEntry<ViewportBackground> background, AssetLibraryHistory assetHistory,
        CampaignStations? campaign = null,
        BlockbenchAssets? blockbenchAssets = null)
    {
        gui = new WorkspaceGui(styles);
        GameScene = gameScene;
        this.game = game;
        this.canPlaytest = canPlaytest;
        this.campaign = campaign;
        placementDialog = new CampaignPlacementDialog(game);
        viewportBackground = new ViewportBackgroundRenderer(background, workspaceGrid, CreateChild);
        campaignState = new WorkspaceCampaignState(game, gameScene);
        catalog = assets;
        this.blockbenchAssets = blockbenchAssets;
        this.library = library;
        prefabPanel = new PrefabLibraryPanel(library, log, ReplaceDraft, OnDialogOpened, OnDialogClosed,
            value => status = value, CaptureExteriorPhoto, RefreshPackageAssets, ReadPackageModelUsage, PrefabUsage);
        this.log = log;
        selectionOutline = new ViewportSelectionOutline(log);
        projection = new DraftSceneProjection(gameScene, catalog, log, CreateChild, StyleInstance);
        draftSession = new WorkspaceDraftSession(library, projection);
        placementPreview = new PlacementPreview(projection);
        stroke = new PlacementStroke(projection);
        shading = new ViewportShading(game, gameScene, projection, CreateChild, () => editorScene.HasRoot, NeedsDetailedDraft);
        refreshComparisonView = RefreshComparisonView;
        thumbnails = new AssetThumbnails(catalog, log, CreateChild, projection.ResolveGeometry,
            (name, stock, scale) => projection.CreateVisual(name, stock, scale));
        assetBrowser = new AssetBrowserPanel(catalog, thumbnails, projection.IsUnavailable, assetHistory);
        panelLayout = new WorkspaceLayout(assetBrowser);
        hierarchy = new DraftHierarchyPanel(projection.ModuleName);
        hierarchyActions = new(() => SetTool(WorkspaceTool.Room), () => { activeRoom = null; inspectRoom = false; },
            ToggleRoomIsolation, SelectHierarchyRoom, SelectHierarchyModule, gui.QueueButton);
        browserControls = new(gui.Heading, gui.Controls.TextField, gui.Controls.StyledButton,
            index => gui.Queue(() => ShowAsset(index, recordRecent: true)),
            blockbenchAssets == null ? null : OpenBlockbenchImport, gui.QueueButton);
        inspector = new DraftInspectorPanel(projection, shading.InvalidateDraft,
            new(value => status = value, () => SetTool(WorkspaceTool.Entry), () => inspectRoom = false,
                module => prefabPanel.Run("Dock approach", () => BeginPlaytest(module)), RoomAt));
        editorScene.Open();
        placement = new ViewportPlacement(projection, editorScene.Physics, Origin,
            (draft, module) => !hiddenModules.Contains(module.Id) && InRoomView(draft, module));
        transformGesture = new ViewportTransformGesture(projection);

        try
        {
            Camera = editorScene.CreateCamera();
            roomTool = new ViewportRoomTool(placement, Camera, () => SetTool(WorkspaceTool.Select), AddRoom);
            entryTool = new ViewportEntryTool(placement, Camera, () => SetTool(WorkspaceTool.Select), value => status = value);
            viewportInput = new WorkspaceViewportInput(Camera, panelLayout, navigation, transformGesture, prefabPanel, gui,
                new(() => tool, SetTool, HasActiveGesture, CancelGesture, HandleShortcuts, StationRay, BeginGesture,
                    FinishGesture, UpdatePlacement, UpdateRoomGesture, UpdateEntryGesture, PickModule, SelectBox, BeginOrbit,
                    CancelWiring, PickWiringTarget));
            playtest = new WorkspacePlaytest(game, gameScene, Camera, editorScene, campaignState, log, ResetFlight);
            toolbar = new WorkspaceToolbar(gui, styles, prefabPanel,
                new(OpenComparisonDialog, SaveCurrentDraft, CaptureCurrentViewPhoto,
                    campaign == null ? null : ShowCampaignPlacement,
                    campaign == null ? null : ShowCampaignStations, RequestPlaytest),
                new(SetTool, () => { CancelGesture(); Draft.Undo(); }, () => { CancelGesture(); Draft.Redo(); },
                    DuplicateSelection, DeleteSelection, FrameSelection, mode => { CancelGesture(); Mode = mode; },
                    angle => AngleStep = angle, RotatePlacement, y => Elevation = y, ChangeElevation,
                    value => status = value),
                new(SetViewMode, background => viewportBackground.Select(background, Camera),
                    () => showGuides = !showGuides, ToggleCeilings, editorScene.ToggleFillLights, ToggleCatalog,
                    () => showWiring = !showWiring));
            comparison = new StockStationComparison(Camera, Origin, CreateChild, projection, shading.Wireframe, shading.Clay);
            guides = new ViewportGuides(Camera, Origin, projection, transformGesture);
            spawnMarker = new SpawnMarker(game, log, Camera.transform.parent, Layer);
            editorScene.ConfigureLighting(Camera);
            workspaceGrid.Build(CreateChild("Grid"));
            viewportBackground.Apply(Camera);
            UpdateViewport();
            ShowAsset(0);
            if (Draft.Modules.Count > 0 || Draft.Rooms.Count > 0) SetTool(WorkspaceTool.Select);
            SynchronizeProjection();
            ApplyGridElevation();
            workspaceGrid.Update(Draft, Camera);
            campaignState.Acquire(Camera);
            ResetFlight();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private GameObject CreateChild(string name) => editorScene.CreateChild(name);

    /// <summary>
    /// Cancel any transform preview and require a fresh right-button press before capturing the cursor.
    /// </summary>
    internal void ResetFlight()
    {
        CancelGesture();
        panelLayout.CancelResize();
        navigation.Reset();
    }

    internal void Update()
    {
        prefabPanel.UpdateOnline();
        gui.ApplyQueuedEdit();
        if (Playtest is { } test)
        {
            test.Update();
            if (test.ExitReason != null) EndPlaytest();
            return;
        }

        if (inspector.Scaling)
        {
            if (InputKeyboard.current?.escapeKey.wasPressedThisFrame == true || Mouse.current is not { } mouse)
                inspector.CancelScale();
            else if (!mouse.leftButton.isPressed)
                inspector.FinishScale(Draft);
            RefreshEditor();
            return;
        }
        RefreshEditor();
        viewportInput.Update(Draft);
    }

    private void ToggleCatalog()
    {
        CancelGesture();
        panelLayout.CatalogVisible = !panelLayout.CatalogVisible;
    }

    private void ToggleMaximized()
    {
        ResetFlight();
        panelLayout.Maximized = !panelLayout.Maximized;
        UpdateViewport();
    }

    internal void ChangeFocus(bool focused)
    {
        if (Playtest is { } test) test.SetFocus(focused);
        else ResetFlight();
    }

    private void BeginPlaytest(StationModule? dock = null)
    {
        CancelGesture();
        SetViewMode(ViewportViewMode.Normal);
        playtest!.Start(Draft, catalog, dock); // Start is available only after the workspace opens.
    }

    internal void EndPlaytest()
    {
        if (playtest?.Stop() is not { } reason) return;
        status = reason;
        log.LogInfo(status);
    }

    /// <summary>
    /// Tear down the workspace and restore campaign input, time, cameras, and cursor state.
    /// </summary>
    public void Dispose()
    {
        inspector.CancelScale();
        try { if (Playtest != null) EndPlaytest(); }
        catch (Exception error) { log.LogError($"Could not restore the playtest player: {error}"); }
        editorScene.SetActive(false);
        try { campaignState.Dispose(); }
        finally
        {
            workspaceGrid.Dispose();
            spawnMarker?.Dispose();
            selectionOutline.Dispose();
            comparison?.Clear();
            shading.Dispose();
            viewportBackground.Dispose();
            thumbnails.Dispose();
            prefabPanel.Dispose();
            styles.Dispose();
            editorScene.Dispose();
        }
    }
}
