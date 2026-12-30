# Map Builder native prototype

From the repository root, build against the stock v0.9.1.1 managed
assemblies. Set `GameManagedDir` to the directory containing
`Assembly-CSharp.dll`:

```powershell
dotnet build NativePrototype/MapBuilder.NativePrototype.csproj -c Release -t:PackageNative "-p:GameManagedDir=<path to Managed>"
```

1. **Windows:** Extract `dist/MapBuilder-0.2.0-native-prototype.zip` beside
   `Isolated Inhale.exe`. The prototype uses a Windows file operation to
   save prefabs atomically.
2. Enable **Map Builder Native Prototype** in the Mods menu.

For Linux or macOS, use the [BepInEx installation instructions](../README.md#installation).

In a campaign, press F1 to open **Shipyard Workshop** or run
`mapbuilder_open` with a prefab name in the game console. The workspace
pauses the campaign and uses a separate camera. Tab selects furniture,
the arrow keys move it, and R rotates it. Ctrl+S writes an editable schema 1
prefab under `ModConfigs/bytenull1.mapbuilder.nativeprototype/Prefabs`
in the game's save profile. F2 switches to the walkthrough and back.
Walk with WASD, look with the mouse, and press E while pointing at nearby
furniture to try a 15° rotation. Interior doors and boarding hatches
with available stock leaves open on approach and close after you clear
them. Returning to the workspace resets the walkthrough rotations.
F1 or Escape restores the campaign view and controls.

Use `mapbuilder_open_saved <save> <station>` to open a design from a
matched pair of `<save>.json` and `<save>.mapbuilder` files in the game's
`SaveFiles` directory. The workspace imports furniture poses whose saved
room belongs to that station. Ctrl+S exports a separate prefab with
` (imported)` appended to the station name. The campaign files stay intact.

The walkthrough uses stock mesh copies and approximate collision.
The full editor, stock device interactions, campaign station
placement, and `.mapbuilder` campaign persistence are available through
[the BepInEx edition](../docs/compatibility-0.9.1.1.md).
