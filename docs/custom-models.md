# Custom models

Save a `.bbmodel` with embedded PNG or JPEG textures. In **Asset library → Import Blockbench**,
paste its full path and optionally name it (defaults to project name or filename). Choose
**Static** for a fixture or **Grabbable** for a loose item, then **Import model**. Find it under
**Custom** and adjust scale in the Inspector after placement.

Visible cubes and triangle/quad meshes import as one prop using group transforms, UVs, and
textures. Scale is 100 units per metre with a bottom-centre pivot and a box collider fitted
to bounds and authored XYZ scale. Import uses the static pose and skips animation and
format-specific effects.

| Project option | Effect |
| --- | --- |
| `mapBuilderTranslucent: true` | Blend texture alpha. Keep opaque and translucent surfaces in separate projects. |
| `mapBuilderMeshCollision: true` | Use surface collision on a static model with an opening. |
| `mapBuilderTextureScrollY` | Scroll a translucent model's UVs at −1 to 1 texture repeats per second. Use a seamless vertical texture and a separate model for fixed trim. Geometry and collision stay fixed. |
| `mapBuilderCullHiddenFaces: true` | Skip rendering faces flagged with `"mapBuilderHidden": true` in each cube/mesh `faces` object. Keep at least one visible face per rendered part and mark only faces covered in every pose. Bounds, normals, and collision persist. Verify the fields after saving in Blockbench. |

Both types follow [stock floor contact](stock-assets.md#placement-and-connectors), including
raised tiles near **Floor Y**, and retain their saved poses. Editor previews are inert.
**Grabbable** uses stock grab/release in Playtest and Campaign. Assigned items start with room
gravity, while unassigned items start outside without gravity. Each campaign placement gets a
[saved item ID](campaign-stations.md#save-and-restore).

## Texture authoring

1. In a **Generic Model** project, size the model at 100 units per metre. Map each face with
   UVs that fit its proportions. Create a texture template in **Paint** or import a PNG.
   [Blockbench UV and painting tools](https://blockbench.net/wiki/guides/blockbench-overview-tips/)
2. Match nearby stock texel density. The flat `BlockWall00` hull faces in 0.9.0.5 use
   **32 texels per metre**, or **40 × 100 px** for a 1.25 m × 3.125 m face. At 64 texels per
   metre, a 0.5 m × 1 m detail needs 32 × 64 px. Compute each axis separately.
3. Match nearby stock colors under the same lighting. Align UV islands to whole texels and
   pad each island by at least two pixels of matching edge color to limit atlas bleed. Use
   nearest-neighbor resampling for pixel artwork.
4. Embed the PNG. For pixel UVs, match the atlas dimensions in the texture's `uv_width` and
   `uv_height` or, if absent, in project `resolution`. Embedded PNG `source` values start with
   `data:image/png;base64,`. [Blockbench project format](https://blockbench.net/wiki/docs/bbmodel/)
5. Set top-level `"mapBuilderPointFilter": true` in the saved project for point filtering.
   The default is bilinear. Recheck the field after saving in Blockbench.
6. Compare the import beside stock geometry at its intended scale, both at walking distance and
   up close. Doubling scale halves texel density. Reimport for source edits to take effect.

## Hinged storage

Use a static hollow body with a solid floor and open front. Set `mapBuilderCabinet.handle`
to the latch position and add 1–4 entries under `leaves`. Each takes a unique, non-overlapping,
case-sensitive element-name `prefix`, a `hinge`, and signed `openYaw` (−180° to 180° about Unity
Y, excluding zero). Coordinates use Blockbench units before pivot adjustment. Import reflects Z.
For a door facing Blockbench −Z, negative yaw on a left hinge or positive yaw on a right hinge
opens toward Unity +Z.

Import the [one-door supply cabinet](examples/hinged-storage.bbmodel) as **Static** to try it.
The untextured 0.70 m cabinet groups `Door/Panel` and `Door/Handle` under prefix `Door/`.
Hinge `[-29, 6, -27]` and yaw `-95` swing outward. The interaction target `[22, 28.5, -36]`
sits in front of its handle. Recheck `mapBuilderCabinet` after Blockbench saves and restore it
from the example if necessary.

The editor shows the closed model at authored size. In either runtime mode, doors start closed.
Use **Interact** on the latch or leaf and normal grab/release to store items. Leaves use the
stock Furniture layer and carry solid collision as they swing.

## Share a custom asset

Imports store compact copies with unique IDs under `BepInEx/config/MapBuilder/Assets/`. Copies
record their import mode and older copies keep their IDs as **Static**. Identical embedded
textures share memory when filter and wrap settings match. Source edits and moves leave stored
copies intact.

Use [Package Prefab](station-prefabs.md#package-and-install-a-prefab-zip) to gather the models
for a station automatically. For manual sharing, identify the referenced files as follows.

For each distinct `modules[].assetId` starting with `custom.blockbench.` in the station JSON,
send the stored `<id>.bbmodel`. The `<id>` is everything after that prefix. This PowerShell
command lists the filenames for a saved or exported station.

```powershell
$station = Get-Content -Raw -LiteralPath './My Station.station.json' | ConvertFrom-Json
$station.modules.assetId |
    Where-Object { $_ -like 'custom.blockbench.*' } |
    Sort-Object -Unique |
    ForEach-Object { ($_ -replace '^custom\.blockbench\.', '') + '.bbmodel' }
```

To identify a model by name, open its `.bbmodel` in Blockbench or read the top-level `name`
in that file. Copy it into the receiver's Assets folder under the same filename before
starting the game. Reimport creates a new ID. Restore missing assets under their saved name
and restart. [Prefabs preserve missing placements](station-prefabs.md).

## Manage prefab models

In the asset library, **My Models** shows personal imports and legacy files placed in `Assets/`.
**Prefab Models** shows models installed from ZIPs into `PackageAssets/`. A package can reuse a
personal model with the same ID and contents. It keeps its original ownership.

**Open → Prefab Models** shows model names and where those models are used. Uninstalling a
package removes its library entry while keeping models available for other stations. Archive
an unused packaged model to move it to `RemovedPrefabs/Models/`, or use **Restore** to move it back.
Map Builder checks the current draft, recovery, local and installed prefabs, World Packs,
exports, and the active profile's campaign saves and items. Cleanup is unavailable while usage
cannot be checked or the current draft has undo or redo history. Personal imports stay in
`Assets/`.
