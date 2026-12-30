# Windows 0.9.1.1 compatibility

Map Builder currently requires BepInEx and HarmonyX. A manifest for the game's
built-in loader cannot supply the Unity APIs and game hooks the editor uses.
Stock Windows 0.9.1.1 fails before any BepInEx patcher runs because platform
detection calls the absent `System.Reflection.Module.GetPEKind`.

## Editor and playtest

Map Builder already reads its F1 shortcut through Unity Input System.
The existing workspace also uses IMGUI for its controls, CoreModule APIs
for rendering and scene management, and PhysicsModule APIs for selection
and gameplay. Stock is missing members on all three paths, including
`GUI.Button`, `SceneManager.CreateScene`, and `PhysicsSceneExtensions.GetPhysicsScene`.

Playtest intercepts campaign saves, object IDs and lookups, gravity,
and gameplay commands while the pilot is in the disposable scene.
The built-in loader's `OnGameLoaded` and `OnUpdate` callbacks can drive
a workspace, but provide no cancellable save or disposable gameplay context.
See [Playtest](playtest.md) for the campaign isolation requirements.

## Campaign saves

Campaign loading currently reads the `.mapbuilder` sidecar alongside the
base save before scene initialization. This makes authored objects and IDs
available at the right stage of gameplay initialization. Save serialization
keeps authored records in the sidecar so the base save retains its fallback.
The built-in loader exposes `OnSave` for mod data and `OnGameLoaded` after
game initialization. A native version preserving existing saves needs a
pre-initialization restore path and a way to partition the serialized save.
The station JSON and sidecar formats are described in
[Station prefabs](station-prefabs.md) and [Campaign stations](campaign-stations.md).

The v0.9.1.1 game API constructs `FurnitureData` with three arguments.
Map Builder supplies a null prefab name so the game does not spawn an
extra copy before the mod binds the furniture by saved ID.
This API adaptation is independent of managed stripping.
