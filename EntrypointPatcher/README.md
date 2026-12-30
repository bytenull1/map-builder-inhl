# INHL Entrypoint Patcher

A lightweight BepInEx 5 preloader patcher for *Isolated Inhale* that automatically configures `[Preloader.Entrypoint]` to `Assembly-CSharp.dll` / `SceneLoader.Awake` on startup so mods load reliably.

## Why is this needed?

By default, generic BepInEx 5 installations (including Thunderstore's `BepInExPack`) hook `UnityEngine.CoreModule.dll` / `Application..cctor`, which does not initialize plugins properly in *Isolated Inhale* (Mono). Switching the entrypoint to `Assembly-CSharp.dll` / `SceneLoader.Awake` resolves this.

## How it works

Before BepInEx selects its entrypoint assembly, `INHL.EntrypointPatcher.dll` inspects `BepInEx/config/BepInEx.cfg`:

- If `[Preloader.Entrypoint]` is still at the default Unity entrypoint (`UnityEngine.CoreModule.dll` or `UnityEngine.dll` / `Application`), it updates it to `Assembly-CSharp.dll` / `SceneLoader.Awake` and saves `BepInEx.cfg`.
- If `[Preloader.Entrypoint]` is already configured to `SceneLoader.Awake`, it leaves the configuration alone.
- If you manually set a different custom entrypoint, it preserves your setting without overwriting it.

With `SceneLoader.Awake` selected, the patcher adds the location of
`Assembly-CSharp.dll` and BepInEx's DLL search paths to Cecil's assembly
resolver. This lets Cecil resolve game dependencies such as `FMODUnity`
when BepInEx writes the patched assembly to memory.

This patcher runs after BepInEx platform detection. See the
[Windows 0.9.1.1 compatibility notes](../docs/windows-0.9.1.1.md)
for the stock runtime startup failure.

## Installation

### Mod Manager

Install via Thunderstore Mod Manager or r2modman - this package is automatically installed as a dependency of *Isolated Inhale* mods that require it (`Map_Builder`, `NPC_Core`, `YourBuddy`, `Russian_Translation`).

### Manual

1. Install **BepInEx 5** (`5.4.23.x` Mono) into your *Isolated Inhale* game folder.
2. Copy `INHL.EntrypointPatcher.dll` into `BepInEx/patchers/`.
3. Launch the game.
