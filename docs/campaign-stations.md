# Campaign stations

## Place a saved prefab

In a campaign, press **F1** and open a saved prefab with an upright **Docking airlock**.
Fit its −Z end flush to a walkable floor inside one room. Check the hatch route with
**Test dock approach**, select the collar to align with the ship, and save any edits.

1. Choose **Place in campaign**. Enter a case-insensitively unique destination name of 1–48
   letters, digits, hyphens, or underscores.
2. Click the flight map. Blue marks the ship, white stock destinations, purple placed stations,
   red occupied outlines, and amber possible stock spawn areas.
3. Zoom with the wheel or **Zoom in** and pan with right-drag. Set yaw with **◀ / ▶**, the
   slider, **Shift + Left-drag**, **Middle-drag**, or typed degrees. The message below the map
   identifies a blocked location or field.
4. Click **Place station**, exit the editor, and save the campaign. Optionally select
   **Also place in all new campaigns** before confirming to create a global copy.

The map uses X = −world X and Y = −world Z. New placement and named travel align the collar at
world Y = 0, so a raised collar shifts the station origin. Saved placements retain their XYZ.
Placement rereads the prefab and rechecks the collar, room, ship, destinations, and stock spawn
arcs. Arcs use configured angles and distances around world −Z, padded for object triggers.
The placement circle encloses the draft, approach, and discovery radius.

## Docking and boarding

Scan for the station, fly into range, let autopilot stop the ship, then use the normal docking
control. The ship aligns with the selected collar and both hatches open. Board through the
vestibule. Return aboard and undock to close the hatches and leave. Flight requires power and fuel.
While undocked, `teleport_ship <destination>` uses the exact saved name to reach its map position.

For **Door obstruction detected**, step fully aboard, clear the opening, and retry. The room
can change before you clear the hatch sweep. Native contact reopens the hatch, and Map Builder
logs the hatch and touching object.

The station lives under `GameManager.WorldObjects` and moves with that parent as the game
translates it and turns `WorldAnchor` around the centered ship. Its sphere trigger exposes the
`SpaceStation` and `Docker` to autopilot. The ship faces into the collar at the
[alignment point](stock-assets.md#docking-airlock), including at nonzero yaw. Linked interior
gates load both rooms before opening on approach, close after you clear the threshold, and show
synced stock indicators on both faces. Crossing updates the pilot's room and atmosphere.

[Native fixtures](stock-assets.md#gameplay-cloning-rules) retain their stock controls and 3D audio.
Placed-station rooms resolve no owner, like stock station rooms, so interior-mode furniture can move
between the station and the docked ship, and moved station furniture persists across save and reload
with Map Builder installed.
Original Shipyard cryo and paint terminals work
on placed stations, and the construction terminal shows the docked ship schematic. Use the stock
Shipyard to build or sell ship rooms. Campaign quest and NPC triggers stay on stock stations.

Built-in and standalone refillers serve the shuttle docked at the selected collar. Select an
amount and buy it at the stock price. The display shows its tank level and clears the amount
on undock. Oxygen capacity is zero for a shuttle without oxygen tanks.

## Distance optimization and LOD

| Native `SpaceObject` level | Active station geometry |
| --- | --- |
| **Loaded** (`contentParent`) | Full station shell with room contents loaded as needed. |
| **Optimized** (`optimizedParent`) | Merged exterior meshes and coarse room colliders. Batches renderers only when all materials can merge, disabling their originals. Glass and other fallback renderers keep their meshes and sorting. |
| **LOD** (`LODParent`) | Batched silhouette with discovery and scanner behavior and no solid colliders. Preserves structural and terrain scale and custom terrain facets. Omits railings, fences, and safety gates, as do the stock silhouettes. |

LOD uses `WallsOutsideLOD` for hulls and merged decks or shafts, `AirlockLOD` for dock sleeves,
collars, airlocks, and solar supports, `PilesLOD` for bay slabs and supports, `SolarPanelLOD`
for 0.20 m solar slabs, and `BarrelsLOD` for tanks.

Original stations use the same three levels as stock stations. The optimized shell holds only
static exterior geometry: original native fixtures (the Fuel fence gates) and lights stay with
the loaded `Content` instead of appearing as unowned props. Both in-game LOD and the editor's LOD
preview build the same simplified cuboid silhouette and omit room contents; original terrain meshes
render in-game and stay hidden in the editor preview.

On undock, the hatch closes before content deactivates. Approach, docking, boarding, departure,
return, and reload use stock `SpaceObject.SetOptimizationLevel`. Map Builder owns generated
meshes from allocation and releases them on build failure or station destruction. The editor
releases preview meshes on rebuild, failure, or close. Stock meshes and materials stay shared.

Map Builder follows the stock **Disable interiors** setting (`cullInteriors`) where the stock
station does. When it is off, exiting through an EVA airlock re-enables every room, as
`SpaceStation.OnStationExit` does, and loading a docked save with the player outside the station
keeps every room loaded. Stock has no window test: all rooms, windowed or not, are enabled for
that outside view. Docking and reloading while aboard still stage rooms like stock docking: keep
the collar room, occupied rooms, and rooms without a transition trigger loaded. Vacant rooms
served by linked gates, elevators, or an EVA airlock's inside room unload until approached through
those transitions, regardless of the setting. EVA airlocks lead to the unpressurised exterior
space room, and Fuel's asteroid yard content is enabled on exit and hidden again on entry. Closing
a linked gate still runs the stock detector that unloads the room you left.

## Save and restore

Each save writes a `<save>.mapbuilder` sidecar beside `<save>.json` storing each placement's prefab
snapshot, name, pose, selected collar, and stable station, room, and atmosphere IDs, including EVA
exterior IDs. Older saves with inline `MapBuilderStations` still load and migrate to the sidecar on
the next save. Sidecars are written atomically and deleted when their save is deleted or cleared.
Library edits affect future placements. Keep Map Builder installed to restore existing placements.

After scene objects awaken, Map Builder builds stations and registers rooms before the ship,
pilot, and loose items finish loading. The native `DockedStation` name restores the latch and
saved IDs restore room and atmosphere. Native loose-item records, including vending purchases,
restore room-local pose or inventory/hand slots. A failed room build logs the item and missing
room IDs. Assign a stocked suit locker to a room so its initial suit saves as a native item.
Taken suits leave an empty locker on reload. Suits left in it return to the holder.

[Catalog pickups](stock-assets.md#loose-pickups) and [Grabbable Blockbench imports](custom-models.md)
map their module IDs to per-placement native item IDs. Catalog pickups on older placed stations
start at their authored poses when the station next loads. The game restores room, pose, equipped
hand, and item state such as remaining servings after rooms register. A physics grab reloads as
a loose item at the saved pose. A deleted item record leaves the placement empty.

Missing assets log the asset ID and leave pose, ownership, links, and native Grabbable records
in the snapshot. Restore a missing import before loading a save with it equipped, since the
game clears unresolved hand slots. A missing selected collar skips that station and preserves
its snapshot. One failed station build leaves the others available.

All saved placements restore during scene load before the player starts. During restore,
Map Builder indexes existing scene object IDs once, caches newly registered station and room
objects in the native ID lookup table, shares resolved stock asset geometry across stations,
and reads placement data from `<save>.mapbuilder` (or streams legacy `MapBuilderStations` from
older saves) without reparsing the rest of the save JSON. Menu save previews skip sidecar loading.
Each station logs one `[campaign] Restored '<name>' ...` line; per-shell renderer counts and
optimization-level state changes are debug-only to keep the normal console quiet. `MapBuilderApi`
restore listeners run after all stations are built.

**Known limitation:** loading time still grows linearly with the number and size of saved station
placements because each station's rooms, modules, wiring, and visual shells are assembled
synchronously during the single scene-load screen so gameplay does not inherit station-build
stalls.

## Remove a placed station

Board the ship and undock. In **Campaign stations**, choose **Remove** and confirm
**Schedule removal**. Exit the editor, save, reload, then save the resulting world.
**Cancel removal** is available before reload. The confirmation states how many saved loose
item records will be deleted with the station.

Removal runs once while an actual game load reads the save, before saved items spawn in
`GameManager.Awake` and before the map and native objects initialize. Reading saves for menu
previews or other non-load paths never applies removals. Removing a station deletes every saved loose-item record bound to its rooms or authored item slots,
including attachments and references from equipment and inventories, and clears `FurnitureData`
records bound to its rooms so ship furniture left on the station resets to its ship room. Bring
items you want to keep into another room and drop them there before scheduling removal.

Removal keeps the station and logs a reason if the saved ship is docked there, a saved player
still uses its rooms or atmosphere (including EVA), or an older save has ambiguous legacy EVA
references. A kept removal remains scheduled and retries on the next load; the kept warning is
followed by the normal restored-station log. Clear the blocker, save, and reload to retry.

Older shared EVA IDs migrate when they have one possible station owner. Ambiguous references
block removal of every possible owner until cleared. If a player or item cannot be recovered,
load a backup from before the EVA exit.

Removing a pack station suppresses its entry in this campaign. The pack and other saves retain
their placements. Recover a removal from a save made before scheduling it.

### Load without Map Builder

Map Builder writes a vanilla-safe `<save>.json` alongside `<save>.mapbuilder` on every save:

- If docked at a custom station, `<save>.json` clears `DockedStation` and writes the ship's outer
  airlock door closed so the airlock loads pressurized, unlocked, and able to dock at stock stations.
- If a player is in a custom station room or atmosphere, `<save>.json` writes a ship-room fallback
  pose so the player spawns aboard the ship.
- Loose items in custom station rooms (such as locker suits) and furniture bound to custom station
  rooms are stored in `<save>.mapbuilder` instead of `<save>.json`, preventing parentless-item
  warnings and floating objects. Ship furniture moved onto a custom station resets to its home room
  on the ship.
- Stock loose items carried by the player, stored in ship containers, or dropped in ship rooms stay
  in `<save>.json`. Map Builder rebuilds station-origin furniture from its saved station module and
  applies the saved furniture state by ID. These records leave `PrefabName` unset to prevent the
  game from spawning a second copy. Older records without that field load the same way.

Map Builder updates or removes the sidecar after the base JSON write
succeeds. If the base write fails, the previous sidecar stays in place.

If you uninstall Map Builder, play and save in vanilla, and later reinstall Map Builder, the
sidecar's vanilla fingerprint detects the divergence and restores placed stations and their
station-bound items while keeping the newer vanilla ship, dock, furniture, and player state. When
copying saves by hand, copy both `<save>.json` and `<save>.mapbuilder`.

## World Packs

Global placements write a manifest and prefab snapshot under
`BepInEx/config/MapBuilder/GlobalStations/`. The current placement shares that pack identity.
On load, saved stations restore first. Enabled pack entries import into new or existing saves
when their pack ID and station key are absent from both placements and suppressions. Save to
persist the resulting poses, names, IDs, and layouts. Editing or removing a pack affects future
imports. Use [Remove a placed station](#remove-a-placed-station) for existing copies. Manual
placement is independent unless the global option is selected.

New entries run in pack ID and station key order. Blocked poses search nearby using pack ID,
station key, seed, and flight-map clearance rules. The BepInEx `[world packs]` log gives the
final name and coordinates and the original request if relocated.

With the game closed, edit `BepInEx/config/com.bytenull1.mapbuilder.cfg` for folder packs, global
placements, and API registrations:

```ini
[Campaign]
EnableWorldPacks = true
DisabledPacks = com.example.disabled-pack, another.pack
```

`EnableWorldPacks` defaults to true. False stops new imports. `DisabledPacks` defaults to empty
and matches comma-separated pack IDs case-insensitively. Saved stations still restore, and
Playtest uses the open draft. See [pack authoring](modding-api.md) for fields and installation.
