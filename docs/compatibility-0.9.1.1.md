# Isolated Inhale 0.9.1.1 compatibility

The full Map Builder editor requires BepInEx and HarmonyX for its Unity API
and game hooks. The native prototype uses the game's built-in loader.
Stock Windows 0.9.1.1 fails before any BepInEx patcher runs because platform
detection calls the absent `System.Reflection.Module.GetPEKind`.

## Built-in loader and BepInEx

| | Built-in loader | BepInEx 5 with HarmonyX |
| --- | --- | --- |
| Installation | A game-specific package under `Mods/<package>/` with a `mod.json` manifest. The game's Mods menu controls enablement and trust. | An external Doorstop bootstrap loads the preloader and chainloader. Plugins live under `BepInEx/plugins/`, preloader patchers under `BepInEx/patchers/`. |
| Integration | `GameMod` callbacks, manifest dependencies, console commands, asset bundles, game-profile configuration and per-mod save data through `ModContext`. The mod uses APIs present in the shipped game. | Unity plugins with BepInEx dependency metadata, configuration and logs. HarmonyX can intercept selected game methods. The preloader can patch assemblies before they load. |
| When to use it | Use it on a stock install for packages whose features fit the game API. It removes the external bootstrap and Unity library override from that install. | Use it for existing plugins and features that depend on early initialization, method interception, or Unity APIs absent from the stock build. The Windows setup below supplies the required libraries. |

The built-in loader is useful today for localization, mod-owned save data
and supported gameplay. Each package needs an entry point for its loader.
EntrypointPatcher configures the BepInEx startup path. Built-in packages
use the game's own startup path.

On stock Windows, the five native gameplay packages can load together
without the external bootstrap. A manifest translation can be selected
in the main and campaign menus and restored from the game profile.
Removing the Russian translation package lets the stock loader resolve
the saved selection to English.

### Loader and game API limitations

- **Game lifecycle.** The game's callbacks support in-game mods and
  mod-owned data. Full Map Builder campaign integration needs the
  [load, registration, save and teardown hooks](#game-api-needed-for-native-campaign-persistence)
  below. This is the main blocker for feature parity.
- **Mod implementation.** The native NPC walker handles loaded floors,
  selected stairs and stock gates. Whole-station navigation, independent
  zero-gravity movement and higher-level NPC behavior still need native
  implementations. Map Builder's native editor handles furniture edits,
  undo, redo and prefab export. The legacy editor and gameplay playtest
  have additional UI and game integration requirements.
- **Managed stripping.** The shipped Windows player lacks managed
  members required by some mods and by the BepInEx bootstrap. A documented
  preservation policy or supported modding references would help authors
  target a stable surface. Preserved members must also be present at runtime.
- **Reload and dependencies.** Reload recreates mod instances and clears
  registrations. The loader caches DLLs by path and timestamp in the
  shared Mono process, and resolves dependencies by simple assembly name.
  Restart the game after changing DLLs. Coexistence of conflicting library
  versions is unverified. Documenting dependency resolution and which
  changes require a restart would help mod authors package updates.

## Unity libraries by platform

Use the BepInEx package for your game platform. If your build needs a DLL
override, use the matching Unity version and Mono player libraries for that
platform. Unity 6000.6.5f1 provides `unityjit-win32`, `unityjit-linux`, and
`unityjit-macos` corlib profiles under `Editor/Data/MonoBleedingEdge/lib/mono`.
The platform's Standalone Support module supplies the engine assemblies.
For Linux and macOS, configure the Mono DLL search path in the supplied
`run_bepinex.sh` launcher. The exact override and gameplay route below
were verified on Windows x64. Linux and macOS runtime checks are pending.

## Tested Windows x64 override

Install BepInEx 5.4.23.6 and the bundled EntrypointPatcher. Use DLLs from
Unity **6000.6.5f1** for the Windows Mono player. Create `unstripped_libs`
beside `Isolated Inhale.exe` and copy these files into it:

- From `Editor/Data/MonoBleedingEdge/lib/mono/unityjit-win32`, copy
  `mscorlib.dll`, `System.Core.dll`, and `System.dll`. Copy `netstandard.dll`
  from that profile's `Facades` directory into the same destination.
- From `Editor/Data/PlaybackEngines/windowsstandalonesupport/Variations/mono/Managed`,
  copy `UnityEngine.CoreModule.dll`, `UnityEngine.IMGUIModule.dll`,
  `UnityEngine.PhysicsModule.dll`, and `UnityEngine.AnimationModule.dll`.
  The latter is used by NPC.Core and YourBuddy in a combined install.

Set the existing option under `[UnityMono]` in the Doorstop configuration
shipped with BepInEx 5.4.23.6:

```ini
dll_search_path_override = unstripped_libs
```

Older Doorstop configurations spell the option `dllSearchPathOverride`.
Use the spelling in the configuration shipped with your loader. The
override keeps the original files in `Isolated Inhale_Data/Managed` on
disk and applies only when starting with Doorstop. Unity profiles are
platform-specific. This setup covers Windows x64.

## Editor and playtest

Map Builder already reads its F1 shortcut through Unity Input System.
The existing workspace also uses IMGUI for its controls, CoreModule APIs
for rendering and scene management, and PhysicsModule APIs for selection
and gameplay. Stock is missing members on all three paths, including
`GUI.Button`, `SceneManager.CreateScene`, and `PhysicsSceneExtensions.GetPhysicsScene`.

Legacy Playtest intercepts campaign saves, object IDs and lookups, gravity,
and gameplay commands while the pilot is in the disposable scene.
The built-in loader provides no cancellable save, object lookup override,
or disposable gameplay context. The native walkthrough uses mesh copies
and a separate controller to test doorway clearance and furniture poses.
See [Playtest](playtest.md) for the full campaign isolation requirements.

## Campaign saves

Campaign integration needs these lifecycle points.

| Lifecycle point | Legacy integration and stock boundary |
| --- | --- |
| Load the selected save, before scene activation | Legacy intercepts `SaveParser.ReadSaveFile` only during `SceneLoader.LoadGame`. This merges the sidecar before `GameManager.Awake` spawns saved furniture and loose items and keeps menu previews read-only. Stock needs a callback after the player confirms the load and before the scene activates, with access to the selected `SaveData`. |
| Register the station and finish item parenting | Unity's `sceneLoaded` runs after saved objects spawn in Awake and before Start. Legacy defers `Grabbable.ApplyData` room binding, builds and registers station, atmosphere, and room IDs at `sceneLoaded`, and rebinds items before autopilot and player initialization. Stock `OnGameLoaded` arrives after initialization. |
| Configure docking and show the station on the map | Stock Windows can wire a fresh `Docker` through its serialized fields before activation. The station can expose stable station, atmosphere, and room IDs to `GameManager.FindObjectByID` at `sceneLoaded`. `PilotDisplay.Scan` creates icons only when its list is empty. A late station can initialize one stock icon with itself as the owner and insert it into the existing list before a scan. These paths use private fields. A game API could provide typed setup, registration and icon removal. |
| Partition the snapshot and commit the sidecar | Legacy replaces the serialization and write calls inside `SaveParser.WriteSaveFile` and commits the paired sidecar after the base write returns. Stock catches write exceptions. Its public `OnFileSaved` event runs after the base write and preview sync. Its absence also covers preview-sync failures after a successful write. Stock `OnSave` and `ModContext.SetSaveData` store mod-owned data. The writer serializes the live `SaveData` and exposes no replacement snapshot, veto, or failure callback for reverting temporary mutations. |
| Clean up on transition and save deletion | Stock `OnGameUnloaded` is dispatched from `GameManager.OnDestroy` and can release preview objects. Legacy closes Playtest before a transition and hooks `SaveParser.DeleteSaveFile` and `ClearSaveFiles` to delete sidecars. The stock mod API provides no pre-transition or save-deletion callbacks. |

Campaign persistence requires all of the restore and write hooks above.

## Game API needed for native campaign persistence

- Dispatch a confirmed-load callback with the canonical save path and selected
  `SaveData` before starting scene activation. The callback must be able to
  merge stored objects into the instance that `GameManager.Awake` reads.
  Menu previews and canceled confirmations must skip it.
- Expose a pre-Start registration phase, after Awake spawns saved objects.
  Allow station registrations and room/item binding to complete before
  autopilot and the player resolve their saved IDs. A mod can use Unity's
  `sceneLoaded` for that phase if the game supports deferred room binding
  for saved items that resolve their parent during Awake.
- Give saving mods the destination and a replaceable snapshot for serialization,
  including world objects, player, ship and mod data. Keep gameplay's live
  snapshot separate. Report the result of the actual base write with the
  destination, write identity and fingerprint of the committed bytes.
  Report preview synchronization separately so preview failure cannot hide
  a successful base write. Sidecar replacement or removal depends on a
  matching successful write.
- Dispatch a pre-transition event for workspace teardown and a successful
  deletion event with the canonical paths removed, including bulk deletion.

The station JSON and sidecar formats are described in
[Station prefabs](station-prefabs.md) and [Campaign stations](campaign-stations.md).
The [native prototype](../NativePrototype/README.md) can import a sidecar
station as an editable prefab copy.

The v0.9.1.1 game API constructs `FurnitureData` with three arguments.
Map Builder supplies a null prefab name so the game does not spawn an
extra copy before the mod binds the furniture by saved ID.
This API adaptation is independent of managed stripping.
