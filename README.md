# Map Builder

Map Builder - a BepInEx 5 plugin, a hybrid of the Unity Editor and Hammer, built for designing space stations at runtime directly inside Isolated Inhale 0.9.0 (Mono).

Feel free to create and share your stations publicly, I'll add them to the official catalog. You can also integrate custom stations into your own mods via the API (requires Map Builder as a dependency).

> **Note:** When you open the **Browse Online**, the mod connects to GitHub to fetch the public prefab catalog and download user-requested station archives (`.json`, `.bbmodel`, `.png`, `.md`).

> ⚠️ **Disclaimer**: The mod does not support modifying existing stations, and saving at custom ones is not
> recommended - things could break if the game updates or you uninstall the mod (which makes sense, considering
> you're somewhere neither you nor your ship is supposed to be).

---

## Features

- **Station editor.** Paint floors on a 1.25 m grid, draw rooms, and link them with doors. Use
  a fly camera, orthographic views, transform tools, and an Inspector to refine the layout.
- **Stock assets and custom models.** Build with stock structures, furnishings, and equipment,
  or import Blockbench `.bbmodel` files. Eight editable samples come with the mod.
- **Isolated Playtest.** Walk your station in first person, try doors, elevators, and equipment,
  and return to the editor without changing your campaign.
- **Prefab sharing.** Package a station with its models, description, and photos, or install
  a prefab from a ZIP or the online gallery.
- **Campaign stations.** Place a station on the flight map, find it with the ship scanner, and
  dock using the normal ship controls. Distribute campaign placements as World Packs.

---

## Installation

Map Builder supports BepInEx on Windows, Linux, and macOS. For Isolated Inhale
0.9.1.1, see the [runtime compatibility notes](docs/windows-0.9.1.1.md) for
choosing Unity libraries for your platform. The
[built-in loader prototype](NativePrototype/README.md) currently targets
Windows and provides a smaller prefab workspace and geometry walkthrough.

You can install the mod via a mod manager (such as Thunderstore Mod Manager or r2modman), which installs `BepInExPack` and `INHL_EntrypointPatcher` automatically, or manually:

1. Extract the matching [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/) archive into the game folder:
   - **Windows x64:** `BepInEx_win_x64_5.4.23.6.zip` beside `Isolated Inhale.exe`;
   - **Linux/macOS:** `BepInEx_linux_x64_5.4.23.6.zip` or `BepInEx_macos_universal_5.4.23.6.zip`, launch the game through `run_bepinex.sh`, setting `executable_name` to the `.x86_64` file or the `.app` folder.
2. Extract the [Map Builder](https://github.com/bytenull1/map-builder-inhl/releases/)
   directly into the same game folder. The DLL embeds the asset catalog and template stations.
3. Launch the game.

> To see the log while playing, set `Enabled = true` under `[Logging.Console]` in `BepInEx/config/BepInEx.cfg`.

### Package layout

```text
<game folder>/
├── BepInEx/
│   ├── patchers/
│   │   └── INHL.EntrypointPatcher.dll  # GitHub archive only
│   └── plugins/
│       └── MapBuilder.dll
├── icon.png
├── manifest.json
└── README.md
```

If you install DLLs manually without the preloader patcher, set `[Preloader.Entrypoint]` in
`BepInEx/config/BepInEx.cfg` before launching:

```ini
[Preloader.Entrypoint]
Assembly = Assembly-CSharp.dll
Type = SceneLoader
Method = Awake
```

## Usage

### Author and playtest

Load a campaign and press **F1**. Choose **New** for a blank draft or **Samples** for an
editable layout. Use **Save As** to keep your own copy.

1. Select **Floor block** in the **Asset library** and drag in **Grid** mode to paint a floor.
2. Press **B** and drag between opposite tile centers to draw a room. Add walls and ceilings.
3. Snap an **Interior door** to the seam between rooms in **Connector** mode, then choose
   **Link nearby rooms** in its Inspector.
4. Press **P** and click a floor inside exactly one room to set the entry. Click **Playtest**
   to walk the draft. Press **F1** to return to the editor.

[Station building guide](docs/station-building-guide.md) · [Playtest](docs/playtest.md)

### Browse stock assets

Search the **Asset library** to preview and place stock pieces. Use **Import Blockbench** to
add a `.bbmodel` under **Custom**. [Stock assets](docs/stock-assets.md) ·
[Custom models](docs/custom-models.md)

### Share a prefab

Use **Package Prefab** (shown as **ZIP** in the compact toolbar) to export a prefab. To install
one, choose **Open → Install ZIP** or **Open → Browse Online**. Use **Save As** to edit a copy
of an installed prefab.
[Prefab sharing](docs/station-prefabs.md#package-and-install-a-prefab-zip)

### Place a station in the campaign

Fit a **Docking airlock** with its local −Z end facing into a room. Use **Test dock approach**
to check the route inside. Save the prefab, choose **Place in campaign**, then save the campaign.
[Campaign stations](docs/campaign-stations.md)

### Viewport and Move tool

Use the axis widget to switch views and turn off **Roofs** to see inside. To move a selected
piece, press **2** and drag a colored axis. **Compare** shows a read-only reference beside
your draft. See [viewport modes](docs/stock-assets.md#scaling-and-viewport-view-modes).

## Controls

| Input | Action |
| --- | --- |
| Right mouse + WASD, Q/E | Look and fly, with Q/E for down/up |
| Alt + left-drag | Orbit the selection or visible draft |
| Middle-drag | Pan the viewport camera |
| Mouse wheel | Dolly in Perspective or zoom toward the pointer in orthographic views |
| Shift+Space | Maximize the viewport / Restore panels |
| Shift / Ctrl while moving camera | Fast (3×) / Slow (0.25×) flight and perspective pan. Also changes scroll speed |
| 1 / 2 / 3 / 4 | Select / Move / Rotate / Place |
| B / P | Draw room / Place playtest entry |
| R / Shift+R | Turn the selection or preview by the current angle step |
| Numpad + / − | Raise / lower the **Floor Y** construction plane by one slab (0.625 m) |
| G / M | Toggle the 15° and 90° angle step / Cycle the snap mode |
| Ctrl-click / left-drag / Ctrl + left-drag | Toggle one piece / Box-select / Add pieces with a selection box |
| F | Frame the selected room or pieces. With no selection, frame the visible draft |
| Delete / Ctrl+D | Delete / Duplicate the selection |
| Ctrl+Z / Ctrl+Y or Ctrl+Shift+Z | Undo / Redo |
| Esc | Cancel the current tool, gesture, or dialog. During Playtest, leave the test when standing |
| F1 (default) | Open or close the editor, or return to it from Playtest |

| Snap mode | Placement |
| --- | --- |
| Free | Follow the cursor on the construction plane. |
| Grid | Round X and Z to 1.25 m tile centers. |
| Surface | Put the piece flush against the hit surface. Furniture, storage, lighting, and props hit on a wall face away from it, and R turns them relative to the wall. Roof pieces align horizontally to the stock roof grid. |
| Connector | Align compatible edges and thresholds, or use Grid when there is no nearby match. The placement preview shows which outcome it uses. |

Click the viewport to leave a text field before using keyboard shortcuts. Use **Help** for the
same controls in-game.

See the [project documentation](docs/README.md) for build and test instructions and detailed
player guides.

---

## Known Issues / Limitations

- Existing stock stations cannot be edited in place; custom stations are placed alongside stock destinations.
- Campaign load time grows linearly with the number and size of placed stations because each station is assembled during scene load.
- Saves with placed stations require Map Builder to stay installed; loading without it drops station snapshots and leaves station rooms missing (see [Load without Map Builder](docs/campaign-stations.md#load-without-map-builder)).
- Campaign quests, NPCs, and buying or selling ship rooms stay on stock stations. Several stock equipment consoles are preview-only in Playtest and scenery in Campaign.

Found a bug? Report it on the [issue tracker](https://github.com/bytenull1/map-builder-inhl/issues) or the
mod's discussion thread. Pull requests are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). Technical docs
are in [docs/](docs/README.md).

---

## Building from Source

<details>
<summary>Show build steps</summary>

The project is an SDK-style class library targeting **.NET Standard 2.1**, so no Visual Studio project system or `.NET Framework` targeting pack is required - the .NET SDK is enough to build it.

1. **Install required tools**
   - [.NET SDK](https://dotnet.microsoft.com/en-us/download) (.NET 10 SDK)
   - Optional: **Visual Studio**, **Rider**, or **Visual Studio Code** with the C# extension.

2. **Clone the repository** (or extract the source archive).

3. **Provide the reference assemblies**
   Use your installed Mono build of Isolated Inhale with BepInEx 5 by setting `GameRoot` as described in
   [CONTRIBUTING.md](CONTRIBUTING.md#build) (two directories above the repository by default), or copy the
   fallback DLLs into `MapBuilder/lib/`. The list and where each one comes from is in
   [`MapBuilder/lib/README.md`](MapBuilder/lib/README.md). They are not redistributed here and are not
   copied into the build output.

4. **Build the project**
   - From the command line, in the repository root: `dotnet build MapBuilder/MapBuilder.slnx -c Release`
   - In Visual Studio / Rider: open `MapBuilder/MapBuilder.slnx` and build `Release`. This builds both
     `MapBuilder.dll` and the `INHL.EntrypointPatcher.dll` preloader patcher.
   - To target a different game directory from the command line, pass `"-p:GameRoot=<game folder>"`.
   - There is no framework/toolset mismatch to worry about - `netstandard2.1` builds the same way on any platform with the .NET SDK installed.

5. **Output files**
   Close the game before building. Successful builds automatically copy `MapBuilder.dll` into
   `BepInEx/plugins/` and `INHL.EntrypointPatcher.dll` into `BepInEx/patchers/` when `GameRoot`
   points at an installation with BepInEx. See [CONTRIBUTING.md](CONTRIBUTING.md#build) for details.

</details>

---

## Photos

![Oxygen Conservatory in the top-down editor](docs/photos/editor-floor-plan.png)

![Oxygen Conservatory in Clay mode](docs/photos/editor-clay.png)

![Oxygen Conservatory in Wireframe mode](docs/photos/editor-wireframe.png)

![Move tool and Inspector in Oxygen Conservatory](docs/photos/editor-move.png)

![Switchyard Freight Depot in the prefab library](docs/photos/prefab-library.png)

![Original Fuel Station in the editor with its docking airlock selected](docs/photos/fuel-station-original.png)
