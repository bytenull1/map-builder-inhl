using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using Space;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using static MapBuilder.StationAssembly;





namespace MapBuilder;

/// <summary>Runs the real player in a disposable station at the world origin while campaign geometry is suspended.</summary>
internal sealed class StationPlaytest : IDisposable
{
    private static readonly Vector3 Origin = Vector3.zero;
    private static int nextScene;
    private readonly PlaytestHud hud;
    private readonly GameObject root;
    private readonly NativePlayerState original;
    private readonly GameManager game;
    private readonly PlaytestObjects objects;
    private readonly List<GameObject> suspendedWorld = [];
    private readonly List<Mesh> ownedMeshes = [];
    private readonly Scene gameScene;
    private readonly ManualLogSource log;
    private readonly PlaytestOccupancy occupancy;
    private bool disposed;
    private readonly bool playerMoved;
    private bool focusSuspended;
    private readonly PlaytestShadowRelease? shadowRelease;

    internal Scene Scene { get; }
    internal IReadOnlyDictionary<Guid, Room> Rooms { get; }
    internal IReadOnlyDictionary<Guid, GameObject> Modules { get; }
    internal IReadOnlyDictionary<Guid, EntryDetector> Doors { get; }
    internal Player Pilot { get; }
    internal Camera Camera { get; }
    internal Vector3 EntryPosition { get; }
    internal string? ExitReason { get; private set; }

    internal StationPlaytest(Scene gameScene, StationDraft draft, IReadOnlyList<StockAsset> catalog, GameManager game, ManualLogSource log,
        StationModule? dock = null)
    {
        hud = new PlaytestHud(draft);
        this.game = game;
        this.gameScene = gameScene;
        this.log = log;
        if (PlaytestGameBindings.FailedPlaytestRestoreScene.isLoaded)
            throw new InvalidOperationException("Reload the campaign before starting another Playtest.");
        Pilot = Players.Local;
        if (Pilot == null || Pilot.CurrentRoom == null || Pilot.CurrentEnvironment == null ||
            Pilot.Controller.IsControlling || Pilot.Controller.lockedControls || Pilot.Controller.lockedMovement)
            throw new InvalidDataException("Stand in a campaign room and leave any seat or control panel before starting Playtest.");
        original = new NativePlayerState(Pilot);
        Camera = Pilot.Controller.CameraAnimator.GetComponent<Camera>();
        StationRoom entryRoom = dock is { } selectedDock ? CampaignDocking.FindAirlock(draft, selectedDock.Id).Room :
            draft.UniqueRoomAt(draft.EntryPoint.position) ??
            throw new InvalidDataException("Set the playtest spawn on a floor inside exactly one room.");
        Pose entry = dock is { } selected ? new Pose(
            selected.Pose.position + selected.Pose.forward * (StockCatalog.DockOutsideOffset + 0.70f) + Vector3.up * 0.08f,
            selected.Pose.rotation * Quaternion.Euler(0f, 180f, 0f)) : draft.EntryPoint;
        var sources = Resolve(gameScene, draft, catalog);

        objects = new PlaytestObjects(gameScene);

        Scene = SceneManager.CreateScene($"Map Builder Playtest {++nextScene}");
        root = new GameObject("Map Builder Playtest");
        try
        {
            SceneManager.MoveGameObjectToScene(root, Scene);
            root.SetActive(false);
            root.transform.position = Origin;
            EntryPosition = root.transform.TransformPoint(entry.position) + Vector3.up * original.FeetOffset;
            var layout = PlaytestStationAssembly.Build(root, gameScene, draft, catalog, game, entryRoom, entry, dock,
                TestId, sources, ownedMeshes);
            Rooms = layout.Rooms;
            Modules = layout.Modules;
            Doors = layout.Doors;
            occupancy = new PlaytestOccupancy(root, Pilot, layout, RequestExit);
            foreach (Airlock airlock in root.GetComponentsInChildren<Airlock>(true))
                PlaytestAudioBindings.ProtectAirlockAudio(airlock);

            PlaytestGameBindings.ActivePlaytest = this;
            FreezeWorld(game.WorldAnchor.gameObject);
            FreezeWorld(game.PlayerShip.gameObject);
            foreach (GameObject sceneRoot in gameScene.GetRootGameObjects())
                if (sceneRoot.name == "StaticObjects") FreezeWorld(sceneRoot);
            // Suppress punctual light shadows while Room.DelayedInit cycles all rooms active for 1 frame,
            // matching stock SpaceObject.ApplyData and preventing URP shadow-atlas overflow on playtest start.
            shadowRelease = root.AddComponent<PlaytestShadowRelease>();
            shadowRelease.Suppress(root);
            root.SetActive(true);
            objects.Register(root, layout);
            if (layout.DockGate != null) PlaytestGameBindings.OpenTestDock(layout.DockGate);

            Room occupied = occupancy.StageRooms(draft, entryRoom);
            playerMoved = true;
            original.Enter(EntryPosition, entry.rotation);
            occupancy.AssignRoom(occupied);
            original.SpawnPlaytestKit(Scene, occupied, TestId);
            Physics.SyncTransforms();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal uint TestId() => objects.TestId();

    private void FreezeWorld(GameObject world)
    {
        if (!world.activeInHierarchy) return;
        if (Pilot.transform.IsChildOf(world.transform) || game.transform.IsChildOf(world.transform))
            throw new InvalidOperationException($"Playtest cannot suspend {world.name} while it owns the player or game manager.");
        suspendedWorld.Add(world);
        world.SetActive(false);
    }

    internal GameObject? FindObject(uint id) => objects.FindObject(id);

    internal void RequestExit(string reason) => ExitReason ??= reason;

    internal void SetFocus(bool focused)
    {
        if (focusSuspended == !focused) return;
        if (game == null || Pilot == null || Pilot.Controller == null)
        {
            RequestExit("The campaign player changed.");
            return;
        }
        focusSuspended = !focused;
        if (focused) game.InputHandler.Resume();
        else game.InputHandler.Suspend();
        Pilot.Controller.LockedCursor = focused;
    }

    internal void Update() => occupancy.Update();

    internal void SetEjectedItemRoom(Grabbable item, Room? owner, Vector3 position)
    {
        Room? room = owner != null && owner.Contains(position) ? owner :
            Rooms.Values.FirstOrDefault(candidate => candidate != null && candidate.Contains(position));
        if (room != null)
        {
            item.SetParentRoom(room);
        }
        Room? environmentRoom = room != null ? room : owner;
        // Reapply the rigidbody setting even when the saved gravity flag already matches.
        item.UseGravity = environmentRoom != null && !occupancy.IsExterior(environmentRoom);
    }

    internal bool AssignItemRoom(Grabbable item, Room room)
    {
        Room parent = item.CachedParentRoom;
        bool testItem = item.gameObject.scene == Scene || objects.Tracks(item) ||
            parent != null && parent.gameObject.scene == Scene;
        bool testRoom = room != null && room.gameObject.scene == Scene;
        if (testItem != testRoom) return false;
        if (testItem)
        {
            objects.Track(item);
            bool gravity = !occupancy.IsExterior(room!); // testRoom requires a live room.
            if (item.UseGravity != gravity) item.UseGravity = gravity;
        }
        return true;
    }

    internal void ShowDisabledTerminal(string message = "This terminal is disabled during Playtest.") =>
        hud.ShowDisabledTerminal(message);

    internal void Draw(Key toggle) => hud.Draw(toggle);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            if (game != null && GameManager.Instance == game && SceneManager.GetActiveScene() == gameScene)
                PlaytestGameBindings.TryPlaytestCleanup(log, "close test menus", () => PlaytestMenuBindings.ClosePlaytestMenus(log));
            if (playerMoved && gameScene.isLoaded)
                RestorePlayer();
        }
        finally
        {
            try
            {
                if (game != null && GameManager.Instance == game)
                {
                    GameTime.Clear(TimeScaleSource.Sleep);
                    GameTime.Clear(TimeScaleSource.Console);
                    if (focusSuspended) game.InputHandler.Resume();
                }
                if (shadowRelease != null) shadowRelease.ReleaseNow();
                if (root != null) root.SetActive(false);
                objects.RemoveEscapedItems(Scene);
                foreach (GameObject world in suspendedWorld)
                    if (world != null) world.SetActive(true);
            }
            finally
            {
                if (PlaytestGameBindings.ActivePlaytest == this) PlaytestGameBindings.ActivePlaytest = null;
                if (Scene.IsValid() && Scene.isLoaded) SceneManager.UnloadSceneAsync(Scene);
                foreach (Mesh mesh in ownedMeshes) UnityEngine.Object.Destroy(mesh);
                ownedMeshes.Clear();
                if (playerMoved)
                    PlaytestGameBindings.TryPlaytestCleanup(log, "restore the campaign audio", () => original.RestoreAudio(game));
            }
        }
    }

    private void RestorePlayer()
    {
        try
        {
            if (Pilot == null || Players.Local != Pilot)
                throw new InvalidOperationException("The original campaign player was lost during Playtest.");
            original.Restore(game, log);
        }
        catch (Exception error)
        {
            PlaytestGameBindings.FailedPlaytestRestoreScene = gameScene;
            log.LogError($"Could not restore the playtest player. Campaign writes are blocked until reload: {error}");
        }
    }

    private sealed class PlaytestShadowRelease : MonoBehaviour
    {
        private List<Light>? suppressed;

        internal void Suppress(GameObject target) => suppressed = LightShadowSettings.Suppress(target);

        private System.Collections.IEnumerator Start()
        {
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ReleaseNow();
        }

        internal void ReleaseNow()
        {
            if (suppressed == null) return;
            LightShadowSettings.Release(suppressed);
            suppressed = null;
        }

        private void OnDestroy() => ReleaseNow();
    }
}
