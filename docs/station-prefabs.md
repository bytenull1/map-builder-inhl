# Station prefab library

Saved prefabs group the station file, description, and photos under one library folder.

```text
BepInEx/config/MapBuilder/Prefabs/
└── <Station Name>/
    ├── <Station Name>.station.json
    ├── <Station Name>.description.md    # optional fallback if JSON description is empty
    └── Photos/                          # preview photos shown in Open
        ├── 01 Exterior.png              # auto-captured on Save / Save As
        └── 02 View.png                  # captured with the Photo button or added manually
```

**Open** lists local prefabs (including legacy flat files) and read-only
[mod and API prefabs](modding-api.md). Select an entry to see its author, date, counts, photos,
and description. The description stays readable below the preview and scrolls when it is longer
than the panel. Choose **Full description** to read it in a larger dialog, then **Back to Open
Prefab** to return to the same selection. Double-click or choose **Open** to load. **Samples**
opens an unsaved copy with the same IDs. **New** starts a new station ID. **Save** updates the
file. **Save As** makes a local copy with existing station and instance IDs.

**Save** and **Save As** capture a 1280 × 720 exterior for prefabs with modules. **Open** captures
it for a local prefab missing the photo. A failed refresh leaves the existing cover in place.
After saving, **Photo** adds UI-free shots as
`02 View.png`, `03 View.png`, and so on. Add PNGs/JPEGs manually or use local gallery **Delete**.
The browser also reads images in the station folder and legacy previews named after the file.
It checks up to 12 photo files, starting with `Photos/`. Each preview may be up to 4 MiB,
2048 pixels per side, and 2,073,600 pixels in total. Oversized or invalid images are skipped.
Descriptions prefer embedded text, then `<Station Name>.description.md`, then `description.md`.
Supported Markdown includes headings, bullets, emphasis, and inline code.

Missing modules show as amber markers and retain IDs, pose, ownership, and links. Restore or
replace them before Playtest or a new campaign placement.

- **Entry** places the spawn on a floor inside one room using the viewport heading.
  **Edit entry coordinates** sets the exact pose.
- **Draw room** assigns unassigned modules with pivots inside the bounds. Undo restores both
  assignments and rooms. See [room bounds](#room-bounds-and-ownership).
- One drag or group edit is one undo step. Brush undo/redo restores IDs and ownership.
  Group transforms retain room ownership and doorway sides. Copies retain settings and ownership,
  retarget a keypad copied with its door, and require room links for copied doorways.
- Piece visibility and picking affect the editor only. The asterisk tracks changes since save,
  including undo and redo. New, Open, Samples, and Import Prefab confirm before replacing a
  dirty draft.

A dirty draft attempts to update `BepInEx/config/MapBuilder/Recovery.station.json` every five
seconds, on exit, and before discard. **Open → Recover last unsaved draft** opens the snapshot
unsaved. Save it under a library name to keep it. Discarded drafts remain recoverable until
replaced by another snapshot. Saving clears that draft's snapshot.

## Share a standalone prefab

**Export Prefab** writes the current draft (including unsaved edits) as `*.station.json` to
`BepInEx/config/MapBuilder/Exports/` by default. It preserves the active file, dirty state, and
history. **Import Prefab → Import and open** takes a full path and optional library filename,
validates schema 1, and opens an editable copy preserving name, IDs, and additive fields.
Both require an unused destination. Library filenames follow Windows rules on every platform.
Match file case on case-sensitive volumes.

Include referenced [custom models](custom-models.md#share-a-custom-asset). Import adds a library
entry. Use [Place in campaign](campaign-stations.md#place-a-saved-prefab) to install in a campaign,
or select **Also place in all new campaigns** to create a global placement.

## Package and install a prefab ZIP

**Package Prefab** lists the current draft's custom model names and flags missing files.
Export the ZIP to an unused path. It includes the draft, its referenced models, description,
and available gallery photos. The current draft can include unsaved edits.

Use **Open → Install ZIP** on Windows, Linux, or macOS. Paste the full path to a Map Builder
prefab ZIP. Installed stations appear in **Open** as read-only entries. Use **Save As** to edit a
copy. **Browse Online** shows compatible previews and lets you install from the
[public catalog](../prefab-gallery/README.md). Both install routes use the same format.
A package with the same station ID requires uninstalling the old version first. Conflicting
contents for an existing model ID are rejected. ZIPs are limited to 128 MiB, including expanded data.

From **Open**, select an installed entry and choose **Uninstall** to move its library folder to
`BepInEx/config/MapBuilder/RemovedPrefabs/`. A placed campaign station or a saved editable copy
can still use its models. See [model ownership and cleanup](custom-models.md#manage-prefab-models).

Select a local saved prefab and choose **Delete prefab** to remove it after confirmation.
Deletion removes the station file, its description fallback, linked preview photos, and a
recovery snapshot with the same station ID and name. The open draft stays in memory and becomes
an unsaved draft. Custom models stay installed until archived from **Prefab Models** because
other prefabs and saves can share them. The active campaign blocks deletion with the names of
placements that still use the prefab; other saves keep their embedded prefab snapshots.
Installed ZIP entries use **Uninstall** instead, and mod or API entries are read-only.

## Starter layouts

| Original station | Custom counterpart | Custom layout |
| --- | --- | --- |
| Shipyard | Shipyard Workshop | Docking gantry, transfer hall, workshop, quarters, stores, sales bay, and dispatch office. |
| Fuel | Fuel Service Depot | Cargo and tool stores, galley, refinery, and exterior pad with six tanks. |
| Oxygen | Oxygen Conservatory | Atmosphere control, garden, glazed greenhouses, nursery, and lounge. |
| Solar | Solar Operations | Power and maintenance rooms, transfer halls, observation and equipment wings, and six arrays. |

Use **Samples** to open any of the eight. The custom layouts share a 10 m docking vestibule,
sealed one-tile partitions, uncluttered paths, and native fixtures. Patterned floors mark routes.
See the [station building guide](station-building-guide.md) for hull seams, windows, and lighting.

### Original station samples

The build 0.9.0.5 samples capture docking-aligned layouts before campaign state. They retain room
names, ambience, ownership, doorway sides, and all detection boxes. Fuel's backyard has none.
Entries face inward from clear floors. Move an older sample's dock-origin entry inside with **Entry**.

- Static parts keep native meshes or line renderers, materials, and colliders. Straight and
  corner windows and glazed frames include their solid glass at source transforms as one module.
  Reopen **Samples** to get these assemblies. Older copies can have separate panes.
- Fuel fence gates keep both native swinging leaves, moving colliders, and existing IDs, poses,
  and scales. The backyard gate opens toward the asteroid and the other toward the station.
  Fuel and Shipyard keep attached planetoids. Mirrored/skewed pieces keep their transform chains.
  Visual-only and unreadable collider meshes get pick boxes.
  [Viewport modes](stock-assets.md#scaling-and-viewport-view-modes) use resolved draft sources.
- Catalog rigs replace collars, most EVA airlocks, ordinary gates, and standalone refillers.
  Fuel keeps its two native EVA airlocks and exit gravity. Shipyard's PIN frame keeps both pads
  and its gate. Enter the stock PIN and interact again to open it.
- Native assemblies keep instance meshes, lights, controls, internal inactive parts, and local
  links. Culled rooms contribute their contents. Cryo capsule 2 starts open, the equipment
  monitor fades on trigger, Solar dirt can be cleaned, Fuel drills drop ore, and Oxygen
  dispensers use the planted-crop calculation.
- Food and drink retain starting servings. Zero servings show the open, empty mesh. Lockers
  retain stock without duplicate suits, pots start empty and editable, and disabled items and
  alternate event variants are omitted. Canisters retain asset IDs and pose, with contents in
  [native campaign item saves](campaign-stations.md#save-and-restore), like other loose items
  and suits.
- Ship Painter uses the docked ship or a disposable preview. Ship Builder shows the schematic.
  Buy, sell, and install rooms at the stock Shipyard. Dispensers use unlocked sequences in
  Campaign and disposable chips in Playtest. Quests and NPCs stay at stock stations.
- New placements use **Ship skin changer**. Both `stock.furniture.skin-changer` and hidden
  `stock.furniture.suit-terminal` resolve with saved transforms and their stock orientations.

References resolve against the installed game. Missing scene sources show as missing modules,
and some loose items have stock fallbacks. Updating bundled samples leaves existing prefabs and
campaign snapshots intact.

## Room bounds and ownership

Drag once to draw a room or click for one tile. Bounds snap to 1.25 units and include both
endpoint tiles. The start uses the walkable floor hit or **Floor Y**. **Show → Guides** reveals
bounds, purple doorway links, and the amber spawn pose. Guides default to hidden, while active
tool previews stay visible.

Hierarchy search matches rooms, piece names, and asset IDs. Viewport picks expand and scroll
to the piece, clearing a search that hid it. The active room has its own marker.
**Isolate room** shows owned pieces and linked doorways and excludes other pieces from picking
and snapping, including unrelated Shared pieces. Roof visibility still applies. Isolation
switches LOD to Normal. Use **Show all**, select outside the room, or choose **LOD** to exit.
Saving and both runtime modes use the full station.

To expand a room, select it in **Hierarchy**. In the Inspector, set **Center** X/Z to the
footprint midpoint and **Size** X/Z to its dimensions (5 × 3.75 for 4 × 3 tiles). For a standard
room use Size Y = 3.125 and Center Y = floor + 1.5625. **Apply room bounds** preserves the ID and
links. For multiple detection boxes it edits their enclosing bounds and moves or resizes them
together. Use **Assign to active room** for newly covered pieces. Entry must stay inside
exactly one room.

## Wire controls to modules

Select a control or **Wall status display** and choose an action under **Wiring** in the
Inspector. Click a compatible target in the viewport. Press Esc to cancel the pick. A device
can have one explicit connection. Use **Clear connection** to remove it.

| Action | Source | Target |
| --- | --- | --- |
| **Toggle light** | Push button, Small button, Flush button, Flush switch, or Room light switch | One square or strip fixture, standing lamp, or exterior lamp post |
| **Request door open** | Push button, Small button, or Flush button | Interior door or Docking boarding hatch |
| **Read hatch state** | Wall status display | Interior door, Docking boarding hatch, Docked hatch (open), or Docking airlock |

Pick an outlined fixture or gate opening, including retracted openings, or choose a named
target by position in the Inspector. **Docked hatch (open)** is display-only for door commands
and selectable for hatch readouts. To monitor a Kestrel collar, use **Read hatch state · Pick
target** and choose its opening or listed position. Displays can run unconnected and
**Interactive (fake)** equipment uses local values. See [device behavior](playtest.md#stock-device-previews).

Selecting either endpoint draws its visible link and highlights the pieces. Click the named
connection to select and frame the other end. **Show wiring** draws all visible connections.
A wired Room light switch toggles its fixture. Clearing the link restores room control.
Deleting a target clears incoming links in the same undo step. Copying both endpoints links the
copies. Copying the source alone retains the original target.

## Schema 1

The station record stores a UUID, source build, catalog revision, horizontal/vertical grid
steps, placement mode, angle step, and construction elevation. Module and entry poses use
station-local XYZ positions and XYZW unit quaternions. Docking points derive from the saved
collar pose. Room records store a UUID, name, and center/size bounds. Optional `detectionBoxes`
stores individual boxes (an empty array means no volume). `originalAmbience` can store a scene
locator. Optional `description`, `author`, and `updatedAt` supply the library summary.
Save/Save As refresh `updatedAt` as `YYYY-MM-DD`. Author and date fall back to **Unknown** and
file modification time.

Module UUIDs identify instances. Asset IDs identify stock, scene, or imported sources and round
trip verbatim. Use current catalog IDs for new modules. `roomId` is null for shared or unassigned
modules. Other optional module fields:

| Field | Values and behavior |
| --- | --- |
| `controlsRoomId` | Room targeted by a light switch. |
| `controlsDoorId`, `pinCode` | Door targeted by a wall keypad and its PIN. |
| `plant`, `lockerSuit` | Plants use `none`, `pink`, `lime`, `green`. Suits use `pilot` or `eva`. Older files default to a mature pink plant and empty locker. |
| `robotLight` | Boolean override of the stock eye light for `stock.prop.shipyard-bot`, `stock.prop.oxygen-bot`, or `stock.prop.maintenance-bot`. |
| `shipWalls` | Wall slot path to `open`, `doorway`, `solid`, `window`, or `exterior`. Unsupported or unset slots use the catalog wall. See [ship parts](stock-assets.md#ship-parts). |
| `wiring` | Source-side object with `action` (`ToggleLight`, `OpenDoor`, or `ReadHatch`) and `targetId` (target UUID). |

Doorway links name a shared Interior door, Door frame, or Docking boarding hatch and the rooms
on local −Z and +Z. Static hatches retain solid leaves as ordinary modules. See
[scale constraints](stock-assets.md#scaling-and-viewport-view-modes) and
[spawn and room lifecycle](playtest.md).

Schema and catalog versions are independent. Schema 1 reads any positive catalog revision
(starting at 1), validates known fields and references, rejects duplicate properties at any
depth, and ignores unknown additive fields on load. Readable JSON can be indented. Save and
Export write compact JSON with known fields and the current catalog revision. Library writes
commit a complete temporary file by move or replacement in the destination directory. Invalid
or unsupported files leave the active draft and history intact. Existing campaign snapshots can
[restore with missing modules](campaign-stations.md#save-and-restore).
