# Isolated Inhale 0.9.1.1 compatibility

The full Map Builder editor requires BepInEx and HarmonyX for its Unity API
and game hooks. The native prototype uses the game's built-in loader.
Stock Windows 0.9.1.1 fails before any BepInEx patcher runs because platform
detection calls the absent `System.Reflection.Module.GetPEKind`.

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
The [native prototype](../NativePrototype/README.md) can import a sidecar
station as an editable prefab copy.

The v0.9.1.1 game API constructs `FurnitureData` with three arguments.
Map Builder supplies a null prefab name so the game does not spawn an
extra copy before the mod binds the furniture by saved ID.
This API adaptation is independent of managed stripping.
