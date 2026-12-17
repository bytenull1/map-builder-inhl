using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Space;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using InputKeyboard = UnityEngine.InputSystem.Keyboard;

namespace MapBuilder;

/// <summary>
/// BepInEx entry point for station authoring and playtesting. Owns startup, the editor hotkey, and
/// workspace teardown during game scene transitions. See docs/architecture.md.
/// </summary>
[BepInPlugin(Id, "Map Builder", PluginVersion)]
public sealed class MapBuilderPlugin : BaseUnityPlugin
{
    internal const string Id = "com.bytenull1.mapbuilder";
    internal const string PluginVersion = "1.0.0";
    private ConfigEntry<Key>? toggleKey;
    private ConfigEntry<ViewportBackground>? viewportBackground;
    private AssetLibraryHistory? assetHistory;
    private Harmony? harmony;
    private Harmony? playtestHarmony;
    private Harmony? campaignHarmony;
    private CampaignStations? campaign;
    private bool canPlaytest;
    private readonly List<StockAsset> catalog = [];
    private BlockbenchAssets? blockbenchAssets;
    private StationLibrary? library;
    private bool workspaceFocused;
    private bool releaseCursorAtMenu;
    internal Workspace? Editor { get; private set; }

    private void Awake()
    {
        try
        {
            Logger.LogInfo("[mod] Initializing...");
            toggleKey = Config.Bind("Editor", "ToggleKey", Key.F1,
                "Keyboard key that opens or closes Map Builder during gameplay.");
            viewportBackground = Config.Bind("Editor", "ViewportBackground", ViewportBackground.NeutralGray,
                "Background used by the Map Builder viewport.");
            assetHistory = new AssetLibraryHistory(Config.Bind("Editor", "AssetLibraryHistory", "{}",
                "Favorite and recent asset IDs saved by Map Builder."), Logger);
            var enableWorldPacks = Config.Bind("Campaign", "EnableWorldPacks", true,
                "Add missing World Pack stations on campaign load. Existing saved placements are always restored.");
            var disabledPacks = Config.Bind("Campaign", "DisabledPacks", "",
                "Comma-separated pack IDs to skip when adding new World Pack stations.");
            var logMissingTranslations = Config.Bind("Diagnostics", "LogMissingTextSignatures", false,
                "Log the stock missing text signature warnings.");
            catalog.AddRange(StockCatalog.Read());
            Logger.LogInfo($"[assets] Loaded {catalog.Count} entries from stock catalog revision {StockCatalog.Revision}.");
            string configDirectory = Path.Combine(Paths.ConfigPath, "MapBuilder");
            blockbenchAssets = new BlockbenchAssets(configDirectory, catalog, transform, Logger);
            try { blockbenchAssets.Load(); }
            catch (Exception error) { Logger.LogWarning($"Could not open the custom asset library: {error.Message}"); }
            library = new StationLibrary(configDirectory, Application.version, catalog, Logger, Paths.PluginPath);
            harmony = new Harmony(Id);
            GameInternals.HookSceneTransitions(harmony, BeforeGameLoad);
            StockDefaultsBindings.Hook(harmony, Logger);
            ShipyardBindings.Hook(harmony);
            StationPropBindings.HookStationFurniture(harmony);
            ImportedItemBindings.Hook(harmony);
            TranslationBindings.Hook(harmony, () => logMissingTranslations.Value);
            Logger.LogInfo("[mod] Applied workspace teardown hooks for scene changes and save loads.");
            playtestHarmony = new Harmony(Id + ".playtest");
            try
            {
                PlaytestGameBindings.ResolvePlaytestInternals();
                PlaytestGameBindings.HookPlaytest(playtestHarmony);
                canPlaytest = true;
                Logger.LogInfo("[mod] Applied native player playtest hooks for object lookup, campaign isolation, and interrupted tests.");
            }
            catch (Exception error)
            {
                Unpatch(ref playtestHarmony);
                Logger.LogError($"[internals] Playtest unavailable: {error}");
            }
            campaignHarmony = new Harmony(Id + ".campaign");
            try
            {
                var packs = new WorldPacks(Paths.PluginPath, configDirectory, new Version(PluginVersion + ".0"),
                    () => enableWorldPacks.Value, () => disabledPacks.Value, Logger);
                var stations = new CampaignStations(catalog, Logger, packs);
                CampaignGameBindings.HookCampaign(campaignHarmony, Logger);
                campaign = stations;
                Logger.LogInfo("[mod] Applied campaign station placement and save hooks.");
            }
            catch (Exception error)
            {
                Unpatch(ref campaignHarmony);
                Logger.LogError($"[internals] Campaign placement unavailable: {error}");
            }
            SceneManager.sceneLoaded += RestoreCampaignStations;
            SceneManager.activeSceneChanged += SceneChanged;
            Logger.LogInfo("[mod] Ready.");
        }
        catch (Exception error)
        {
            Logger.LogError(error);
            RemoveGameHooks();
            enabled = false;
        }
    }

    private void Update()
    {
        if (toggleKey is null) return;
        try
        {
            blockbenchAssets?.UpdateTextureOffsets(Time.unscaledTimeAsDouble);
            if (Editor is { } editor)
            {
                bool focused = GameInternals.HasEditorFocus(Application.isFocused);
                if (workspaceFocused != focused)
                {
                    workspaceFocused = focused;
                    editor.ChangeFocus(focused);
                }
                if (!focused) return;
            }
            Key key = toggleKey.Value;
            if (InputKeyboard.current is { } keyboard && key > Key.None && (int)key <= keyboard.allKeys.Count &&
                keyboard[key]?.wasPressedThisFrame == true)
            {
                if (Editor is null)
                {
                    if (GameInternals.HasEditorFocus(Application.isFocused)) Open();
                }
                else if (Editor.Playtest != null) Editor.EndPlaytest();
                else Close("toggle");
                return;
            }
            Editor?.Update();
        }
        catch (Exception error)
        {
            Logger.LogError(error);
            Close("editor failure");
        }
    }

    private void Open()
    {
        GameManager game = GameManager.Instance;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.buildIndex != 1 || game == null || !game.SceneFullyLoaded || Players.Local == null ||
            UINavigator.TopMenu != null || game.InputHandler.Suspended || GameTime.Scale <= 0f) return;

        if (library == null || viewportBackground == null || assetHistory == null) return;
        Editor = new Workspace(scene, game, catalog, library, Logger, canPlaytest, viewportBackground, assetHistory,
            campaign, blockbenchAssets);
        workspaceFocused = true;
        Logger.LogInfo("Workspace opened.");
    }

    private void OnGUI()
    {
        try
        {
            if (Editor is { } editor && toggleKey is { } key)
                editor.Draw(key.Value);
        }
        catch (Exception error)
        {
            Logger.LogError(error);
            Close("GUI failure");
        }
    }

    private void OnApplicationFocus(bool focused)
    {
        try
        {
            if (Editor is { } editor)
            {
                workspaceFocused = GameInternals.HasEditorFocus(focused);
                editor.ChangeFocus(workspaceFocused);
            }
        }
        catch (Exception error)
        {
            Logger.LogError(error);
            Close("focus recovery failure");
        }
    }

    private void BeforeGameLoad(int? sceneIndex)
    {
        if (Editor is null) return;
        releaseCursorAtMenu = sceneIndex == 0;
        Close("game transition");
    }

    private void RestoreCampaignStations(Scene scene, LoadSceneMode mode)
    {
        GameManager game = GameManager.Instance;
        if (scene.buildIndex == 1 && game != null && game.gameObject.scene == scene)
            campaign?.Restore(game);
    }

    private void SceneChanged(Scene previous, Scene next)
    {
        if (Editor is { } editor && editor.GameScene != next)
        {
            releaseCursorAtMenu = next.buildIndex == 0;
            Close("scene change");
        }
        if (next.buildIndex == 0) StockStationDefaults.Clear();
        if (releaseCursorAtMenu && next.buildIndex == 0)
        {
            Cursor.lockState = CursorLockMode.None;
            InputHandler.CursorVisible = true;
        }
        releaseCursorAtMenu = false;
    }

    private void Close(string reason)
    {
        if (Editor is not { } editor) return;
        Editor = null;
        try { editor.FlushRecovery(); }
        catch (Exception error) { Logger.LogError($"Could not flush workspace recovery: {error}"); }
        try
        {
            editor.Dispose();
            Logger.LogInfo($"Workspace closed ({reason}).");
        }
        catch (Exception error)
        {
            Logger.LogError(error);
        }
    }

    private void OnDisable() => Close("plugin disabled");

    private void OnDestroy()
    {
        RemoveGameHooks();
        try { StockStationDefaults.Clear(); }
        finally { blockbenchAssets?.Dispose(); }
    }

    private void RemoveGameHooks()
    {
        SceneManager.sceneLoaded -= RestoreCampaignStations;
        SceneManager.activeSceneChanged -= SceneChanged;
        GameInternals.ClearSceneTransitionHook();
        TranslationBindings.ClearHook();
        Unpatch(ref campaignHarmony);
        Unpatch(ref playtestHarmony);
        Unpatch(ref harmony);
    }

    private void Unpatch(ref Harmony? owner)
    {
        if (owner is null) return;
        try
        {
            owner.UnpatchSelf();
            owner = null;
        }
        catch (Exception error)
        {
            Logger.LogError($"[internals] Could not remove Harmony patches owned by '{owner?.Id}': {error}");
        }
    }
}
