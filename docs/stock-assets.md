# Stock assets

The [catalog](../MapBuilder/Resources/Catalog/StockAssets.json) defines the browsable stock assets
(revision 1). It uses `level1` scene paths (`[0]` selects the first same-named
sibling) and typed Unity Resources lookup. `Resources:Prefabs/…` identifies assembled rigs
that can include scripts, colliders, effects, and children. `Resources:Models/…` typically
identifies geometry and materials. The catalog selects what to copy and when to clone native
assemblies. Isolated Inhale 0.9.1 precombines many station meshes in static batches.
When Map Builder captures stock stations, it restores each renderer's submeshes in object-local
coordinates and keeps the source materials and colliders. Thumbnails, placement bounds, and
station assembly then use the same per-piece geometry. GPU buffer readback is required for
batches whose meshes have no CPU copy.

`PivotOffset` and `YawOffset` align the source to floor and +Z. `PlacementYaw` sets initial
placement and thumbnail rotation. Saved poses persist. Thumbnails use studio lighting,
category views, and optional `PreviewDirection` and Z-axis `PreviewRoll`. Grid and large
previews use the same angles. Cards use downsampled 128-pixel textures. A single 512-pixel
render target supplies the selected preview so enlarging it preserves detail.
Wall status and Status screen text faces the camera upright.
Pilot console shows controls looking toward its display. Visible or selected cards regenerate
lost targets within budget, and editor close frees them.

**Oxygen station robot** keeps OxygenMain's limbs, eye, and light as one decorative assembly.
Mirrored original pieces preserve scene collision setup. Unity can warn about negative box
scale and force positive effective sizes. Verify the affected piece in-game for collision or
picking defects.

## Asset catalog and properties

| Category (count) | Placement and behavior |
| --- | --- |
| **Floor** (27), **Ceiling** (8) | Standard variants reuse Shipyard tile geometry and box collision and alone support the standard tile brush and connectors. Slopes, chamfers, ramps, stairs, corridor decks/canopies, and skylights keep authored meshes and pivots. |
| **Wall** (8), **Window** (5) | Partitions and hull walls, corners, and airlock shells. Windows copy open frames and solid glass. |
| **Doorway** (8) | Wide frames have open centers. Split and armored hatches have static solid leaves. Use **Interior door** for a working room gate with synchronized stock red/green indicators. |
| **Room** (1), **Dock** (2) | **Multi-floor elevator** copies the native car, calls, shaft doors, and floor culling (6.25 m travel). **Docking airlock** includes fuel and O2 terminals, visible in the editor. It and **EVA outer airlock** use native doors and detectors in both runtime modes. |
| **Furniture** (43) | Seats, beds, tables, desks, benches, consoles, fridge, vending, shop, sales bays, decoding, solar control, ore processing, canister dispensers, refillers, and task chips. Native devices retain mounts, audio, and UI. Blueprint desk and plain benches are geometry. See [equipment](#stock-ship-controllers-and-equipment). |
| **Storage** (12) | Working suit locker, utility closet (doors, shelves, hiding), and chest (moving lid). Pickups include cardboard carton (`Grabbable` + `LootBox`), marked cargo box (`Grabbable`), utility basket (`Grabbable` + `Crate`), Reinforced cargo crate, and Sealed metal crate. Steel cases clone native `Furniture` for interior mode; corner shelves are scenery. |
| **Lighting** (9) | Lamps, posts, square/strip fixtures, switches, beacons, and string lights. Native fixtures and switches retain lights and audio. Decorative lights use pick bounds. |
| **Trim** (24) | Resizable static railings, hull trim, fascia, bumpers, piles, plates, feet, braces, columns, Solar mounts/panels, and trusses. **Safety railing gate** uses native `Door`. |
| **Ships** (45) | Static, resizable stock hulls, floors, walls, ceilings, rooms, engine, airlock, and docker. The two soffits, angled header/corner, and bulkhead retain their `stock.trim.*` IDs and geometry after moving from Structure. See [ship parts](#ship-parts). |
| **Props** (174) | Browser sections group cards by use. Their stock category still governs placement and rendering. |

### Props sections

| Section | Examples |
| --- | --- |
| **Equipment** | Pipes, ducts, wires, generators, tanks, mining drill, air pump, displays, and wall keypad |
| **Plants** | Potted plants, hydroponics, seed packs, and harvested plants |
| **Robots** | Miner, Oxygen, Maintenance, and Shipyard robots |
| **Posters and decals** | Posters, scrubbable dirt and footprints, decorative marks, and alternate decal finishes |
| **Loose items** | Tools, food, toys, kits, ore samples, suits, and tablets |
| **Decorations** | Festive scenery, litter, the corpse, and the green screen |
| **Exterior scenery** | Asteroids, planetoids, and the alien pyramid |

**Exterior lamp post** copies the Fuel Station assembly. **Sliding door panel** copies the
stock leaf collider. Use **Interior door** for linked gates. Resource model cards use visible
meshes. Static cards can override a root material or copy one from a prefab renderer, as with
the crushed can and open granola wrapper.

Decal cards can use fixed finishes from `PosterMayhem` poster swaps or `Cleanable` dirt levels
(including `VentilationBlood`). Fixed finishes use flat picking bounds. Scrubbable decals keep
native cleaning.

### Station scenery and loose props

- Fuel and Shipyard planetoids keep scene scale. Tiny, Small, and Medium asteroids use
  Resources prefabs. The corpse and blood decal reproduce Fuel scenery.
- For a Solar column, stack and flip **Solar column mount** and **Solar column side panel**.
  Use **Safety railing** for the cage, **Metal mesh fence** for backing, and **Yellow-striped
  fuel tank** inside. Solar wings use **Work desk** and **Corner desk** trim. The old
  **Solar caged column** ID still resolves.
- Fuel and Oxygen share **Exterior tank** (`HugeFuelTank`). Oxygen mounts it horizontally.
  Older Oxygen tank IDs resolve to it. **Yellow-striped fuel tank** uses SolarL's
  `SolarLContent/FuelTank` and `LiquidTankMetal`, shared by SolarR. **Rusty fuel tank** uses
  its own Resources prefab and finish. Both fuel tank variants are static.
- **Wall keypad** uses `PinCodeTemp`. Use **Cleaning brush** on scrubbable dirt, dust, and
  footprints. Fit **Wall power transformer** flush to the wall (open back at local Z = 0).
  Posters and decals use thin pick boxes. Rotate posters 90° on X to hang them.

#### Loose pickups

**Props → Loose items** cards and pickups listed elsewhere are **Interactive** in Playtest
and at docked Campaign stations.
Fixed pipework, decorative sprinkler, and furniture-sized cases are **Static**.

| Pickups | Stock behavior |
| --- | --- |
| Food and drink, empty packages | Stock servings and consumption. The crushed can and five open packages start empty and can go directly into a trash bin. |
| Tablets and manuals | Forms, notepad, manuals, and stash tablet keep handheld UI. Broken tablet is a pickup and stash tablet has no campaign target. |
| Desk rack and chips | Empty rack accepts and ejects chips. Catalog chips have no campaign sequence. |
| Radio and hats | Radio uses native buttons and pickup geometry with Playtest playback. Festive and Pirate hats are model pickups. |
| Seeds and crops | Green, Lime, and Pink seeds plant in empty pots or hydroponics. Harvested crops are native pickups. |
| Other loose items | Canisters, ore, supplies, wearables, cargo, lamps, pipe joints, toys, trophies, scrap, and clutter use native pickups. Bomb and cure potion have no activation. |

See [Playtest item state](playtest.md#handle-loose-items) and
[Campaign item saves](campaign-stations.md#save-and-restore).

<a id="static-ship-controller-props"></a>

### Stock ship controllers and equipment

See [Playtest devices](playtest.md#stock-device-previews) for preview controls and live readouts.
`Resources:Prefabs/` prefixes the sources below. The display and drill are **Interactive**.
Other rows are **Interactive (fake)**.

| Asset | ID | Source | Native purpose |
| --- | --- | --- | --- |
| Wall status display | `stock.prop.airlock-display` | `Terminals/AirlockDisplay` | Airlock pressure and interlocks. Authored displays read an Inspector hatch link. Find under **Props → Equipment** or search the ID. |
| Mining drill | `stock.prop.mining-drill` | `Terminals/Drill` | Animated, audible ore production in Playtest. Scenery in Campaign. |
| Climate panel | `stock.prop.climate-panel` | `Controllers/ClimateController` | Ship temperature. |
| O2 console | `stock.prop.oxygen-panel` | `Controllers/OxygenController` | Ship oxygen and tank draw. |
| Status screen | `stock.prop.lifecare-panel` | `Controllers/LifecareController` | Ship schematic, lifeform scan, temperature, and oxygen. |
| Breaker panel | `stock.prop.breaker-panel` | `Controllers/Breaker` | Charge/draw and circuit switches for lights, gates, and consumers. |
| Fuel generator unit | `stock.prop.fuel-generator` | `Controllers/FuelGenerator` | Generates charge from ship fuel. |
| Engine control panel | `stock.prop.engine-panel` | `Controllers/EngineController` | Afterburner and generation controls. |
| Cell loader | `stock.prop.cell-loader` | `Controllers/ResourceLoader` | Transfer from a canister. Playtest uses a disposable load without ship tanks. |
| Pilot console | `stock.prop.pilot-panel` | `Controllers/PilotPanel` | Flight input, steering, stabilization, and docking selection. |

- **Campaign only:** Fuel and oxygen refillers under Furniture serve the attached ship.
- **Interactive:** Solar controller sets angle/output for station energy canister production.
  Furnace processes ore at its inlet. Dispensers and vending make disposable items in Playtest.
  The Fuel refinery furnace's manufacturer starts unprocessed (0 cells, 0 progress) like a new
  stock station; oxygen starts empty too. Crew station chair works as a seat and can route
  steering input in a stock ship.
- **Interactive (fake):** Data bench diagnostics use a red/green lamp and a scenery chip slot.
  Skin changer, Code lock (`PinCodeChanger`), and cryo capsule use local equipment previews.
- **Static:** Holo status monitor is a stock cryo/ship image assembly. Fuel gauge uses the
  readout housing on the Fuel Refinery furnace. Emergency panel is scenery from `EmergencyController` (stock alarm and
  unseal controls). Heavy battery and Solar panel tile depict stock charge/generation parts
  without use controls. Blueprint desk needs a ship for native editing. Cryo shell and door
  are separate building pieces. Wall AC climate unit (Shipyard workshop housing), Open climate
  unit, Display box, and Wide display are model geometry. Use **Climate panel** for temperature.

**Ship skin changer** and legacy `stock.furniture.suit-terminal` use
`Resources:Prefabs/Terminals/SkinChanger`, shared stock Playtest colliders and scenery housing,
and their own orientation settings. Native Ship Painter samples apply paint in Campaign with
a docked ship. Skin changer, emergency panel, and intact tablets/manuals face front in thumbnails
and start new placements at 180°. Saved poses persist.

### Ship parts

**Ships** cards copy inert meshes, materials, and stock collision for stationary ships in both
runtime modes. Ship scripts, moving doors, lights, and particles are excluded. **All** search
includes these cards.

| Cards | Source | Collision |
| --- | --- | --- |
| **Ship cockpit hull**, **Ship floor plate**, **Ship corner floor plate**, **Ship corner post**, and the four ship ceilings | `Resources:prefabs/shipparts/` | Stock collider. The cockpit uses its non-convex hull shell. |
| Fourteen walls and the corridor front | `Resources:prefabs/shipwalls/` | Stock colliders. Window walls add a solid `Glass` pane. |
| **Ship engine** | `Resources:prefabs/parts/engine` | Stock collider on `EngineModel`. |
| Fourteen ship rooms | `Resources:prefabs/shiprooms/` | Stock colliders on the listed floors, walls, ceilings, and posts. |
| **Ship airlock** and **Ship docker** | `Resources:prefabs/parts/airlock`, `Resources:prefabs/parts/docker` | Stock non-convex shell collider. |

Stock `RoomWall` children provide variant meshes. Walls select one variant, omitting gate,
button, and keypad. Doorway variants are open frames. The engine centers on its pivot at
base height, without thrust particles. **Ship airlock** and **Ship docker** use the same
root shell and collider, without gates, keypads, or lights.

Ship rooms copy structural meshes and exterior variants. Use **Ship walls (local sides)** to
swap mesh and collision together. Choices depend on the prefab and include **Open**,
**Doorway**, solid, window, and exterior. Open both facing sides and align passages to
connect rooms. Windows stay solid, doorway frames stay open, and fixed cabin/engine sections
remain. The cards omit ship systems and furniture.

Room cards retain the stock frame without pivot offset. One cell covers 2.875 × 3.75 m.
Bridge and cabin extend toward −Z, long corridors run 3.125 m each side, and planting room
extends toward −X and −Z. **Entry** and Playtest accept upward-facing ship floor surfaces
inside authored rooms. The table shows stock walls before edits.

| Card | Stock prefab | What it shows |
| --- | --- | --- |
| **Ship airlock room** | `airlock1x1_0` | A shell 2.625 × 2.5 m and one short exterior wall. The shell provides the floor and walls and reaches 0.625 m below the pivot. |
| **Ship battery storage** | `batterystorage1x1_0` | Corner floor plate, long exterior wall, corner wall, short window wall, raised panel ceiling, and six posts. |
| **Ship fuel room** | `fuelroom1x1_0` | The battery storage hull with three posts. |
| **Ship bedroom**, **Ship kitchen** | `bedroom1x1_0`, `kitchenroom1x1_0` | Corner floor plate, long exterior wall, corner wall, short window wall, sloped ceilings, and three posts. |
| **Ship bridge** | `bridge3x1_0` | Three cells: two solid walls, two corridor floor slabs, a corridor floor plate, four ceilings, and four raised ceiling steps. |
| **Ship cabin** | `cabin2x1_0` | Cockpit hull with its floor, a cabin side wall on each side, one short exterior wall, the bow glass, and two solar panel covers. |
| **Ship corridor** | `corridor1x1_0` | Corridor floor plate, two solid walls, two short window walls, and four ceilings. |
| **Ship long corridor** | `corridor3x1_0` | Two cells: corridor floor plate, two solid walls, a glass front at each end, four ceilings, and one solar panel cover. |
| **Ship glass corridor** | `corridor3x1_1` | The same run with two glass fronts at each end and no solar panel cover. |
| **Ship engine room** | `engineroom2x1_1` | One cell without a floor plate: long exterior wall with four bumpers, two ceiling tiers, and the engine pipe. |
| **Ship locker room** | `lockerroom1x1_0` | Floor plate, two long exterior walls, two short exterior walls, one ceiling, and four posts. |
| **Ship planting room** | `plantingroom4x4_0` | Four cells (5.75 × 7.5 m): four floor plates, four long exterior walls, four short window walls, glass and sloped ceilings, and twelve posts. |
| **Ship storage room** | `storageroom1x1_0` | Floor plate, two long exterior walls, two short window walls, four bumpers, raised panel ceiling, four posts, and one solar panel cover. |

Four similar prefabs are omitted: `breakerroom1x1_0` (locker hull), `corridor1x1_1` (corridor),
`storageroom1x1_1` (mirrored storage), and `engineroom2x1_0` (0.1 m engine room offset).

Ship airlock, docker, and airlock room reuse the **Blueprint console** shell. Its unreadable
collider cannot be recooked for stretching. Keep uniform scale. Wireframe uses bounds.

Hull modules, walls, and ceilings stack at the 2.875 × 3.75 m cell's center at floor height.

- Floor and corner floor plate tops meet the pivot. The corner floor cuts one corner.
- Long and corridor walls sit on −X, cabin side outboard, short walls on −Z. Rotate 180° for
  opposite sides. Corner post is at +X/+Z and corner wall wraps −X/−Z.
- Ceilings cover one quarter and start at pivot height. Raise 1.8125 m to rest on walls, or
  2.3125 m for **Stepped bulkhead**. Rotate in 90° steps for the other quarters.
- Cockpit extends 7.125 m from the +Z cell edge toward −Z. Corridor front attaches to the −Z
  edge. Bows face −Z.

| Ceiling card | Quarter | Thickness |
| --- | --- | --- |
| Ship ceiling plate, Angled ceiling header, Stepped bulkhead | +X, −Z | 0.5 m, 0.5 m, 1 m |
| Ship ceiling panel, Ship front ceiling | +X, +Z | 0.625 m, 0.5 m |
| Beveled ceiling soffit, Wired ceiling soffit, Ship corner ceiling | −X, +Z | 0.5 m |
| Angled ceiling corner | −X, −Z | 0.5 m |

The painter's `SkinChanger` retextures shared `Ship` material on hulls, walls, corridor front,
and room floors/walls/ceilings. Airlock shells use `Airlock`. LOD with roofs shown hides ship
cards with other trim and props.

### Scaling and viewport view modes

- Native interactive rigs (`Native = true`), doorways, docks, and room shells use stock scale
  for aligned motion, collision, and triggers. Saved `[1, 1, 1]` selects non-unit stock rig
  scale where applicable. Standalone buttons, Flush switch, Dining table, and steel cases
  keep saved scale. Other pieces
  allow positive, finite XYZ scale within collider limits. Use **Uniform** and **Apply
  transform**, or drag **Size** for proportional resizing. Release commits one undo step.
  Esc cancels. LOD shows detail during drag. Scale persists in draft, gameplay, and LOD.
- **Normal** uses textures, **Clay** untextured category colors, and **LOD** merged forms with
  [stock materials](campaign-stations.md#distance-optimization-and-lod). Preview and selection
  outlines follow visible meshes, can be occluded, and turn green for a matched preview
  connector. Invisible or merged geometry, Wireframe, and room volumes use bounds.
- The axis widget offers six orthographic views. Top has +Z up, Front looks along +Z, and
  Right along −X. Use Top for construction-plane placement and room drawing and side views
  for height and transforms. Right-click restores Perspective. Alt-left-drag orbits selection
  or the visible draft.
- **Wireframe** draws transparent unlit category edges without coplanar edges and keeps GUI,
  gizmos, selection, room bounds, grid, and thumbnails. Mode changes, Playtest, and editor close
  restore renderers and clear `GL.wireframe`.
- **Originals:** LOD rebuilds cuboids as edits change. Hulls follow room bounds and omit
  contents. Braces merge into slabs, rods keep bounds, antennas become masts, pipes and
  stairs form boxes, tanks use `BarrelsLOD`, and each joined solar array becomes one slab. Edited
  pieces outside assemblies get their own proxy. Touching sleeves merge with their glass.
  LOD and Wireframe omit original terrain and retain picking shapes. Wireframe draws fixture
  and furniture edges but filters fine wiring and debris decals.
- **Roofs** off hides ceilings and downward indoor panels. Fixtures keep saved rotation.
  Wall/upward lights remain placeable and beacons ignore height. Original roof cutaways hide
  wires reaching the room ceiling band, roof antennas and braces, and Solar's two upper arrays.
  Normal keeps floor wiring, exterior bay lines, side arrays, the inverted Solar antenna, and
  integral dock covers. Hidden pieces allow picking through. LOD cutaway follows the same rules,
  retains visible room detail, and still simplifies supported exterior assemblies.
- **Compare** applies view modes, roofs, and guides to library prefabs and
  [bundled originals](station-prefabs.md#original-station-samples). Wireframe colors match by
  category and the reference entry uses an arrow. Originals without a bundled sample and
  references without LOD use textured geometry. Draft controls remain available. Opening a draft
  repositions the reference to its right and frames both.

### Gameplay cloning rules

- Catalogs select sub-pieces. Editor previews are inert. Gameplay clones native scripts,
  mounts, leaves, colliders, triggers, audio, and lights. Mirrored native `Door` leaves (the
  Fuel fence gates) keep the mirror on the leaf transform, so both leaves swing to the same
  side as in stock; their pivot carries only position and rotation. It seeds temporary `SaveObject`
  `id = 0` and synthetic `Data` (`GrabbableData`, loot `StateData`, consumable/cleanable
  `ByteData`, `FoodData`, `ManufacturerData`, and `ChipDispenserData`), resets nested `Gate` anchors, staggers
  WorldSpace `Canvas` panels along −Z, clears pre-spawned shop items before `Shop.Start`, and
  assigns authored rooms to avoid stock IDs and power connections.
- **Hanging bay wire** (`stock.prop.hanging-bay-wire`) draws the source line at
  `StaticObjects/ShipyardStationParts/Bay/Wire[0]` with an editor pick box and no solid collider.
  Originals retain all eight paths and their points, widths, and materials. Wall conduit wire,
  Thin wall wire, and Wired ceiling soffit use meshes. CryoPodsMonitor keeps holographic canvases.
- Unreadable convex meshes get pick boxes. Open shells such as collars use stock triangle
  collision for picking interior panels. Native gameplay keeps solid colliders and triggers.
- **Room light switch** controls its room or the room selected under **Controls lights in**.
  The override (`controlsRoomId`) clears when that room is deleted. Switches and fixtures use
  authored 3D FMOD positions, compensating for stock `Switch.SwitchState` and `LightSource`.
  Sales bays refresh scan audio position before each scan.
- Push button, Small button, Flush button, and Flush switch retain animation, positional
  audio, and a hit box sized to the cap or switch travel. They act locally until
  [wired](station-prefabs.md#wire-controls-to-modules).
- Grid, tooltip, preview caption, and Inspector label scenery **Static**, native controls,
  pickups, and live readouts **Interactive**, and simulated devices **Interactive (fake)**.
  The footer shows the label separately.
- **Wall keypad** (`stock.prop.keypad`, `PinCodeTemp`) defaults to standalone PIN validation.
  **Unlocks door** and **PIN code** link a doorway and save its 1–8 digit PIN (default `1234`)
  as `controlsDoorId` and `pinCode`. Linked doors start locked and open on a match. Keyboard
  entry submits at PIN length, and the on-screen keyboard uses **Done**. A wrong PIN sounds
  the stock error and clears entry. Door deletion clears the link.
- **Plant** sets mature Pink, Lime, or Green independently of pot color. Empty permits planting.
  Pots and racks retain native planting/harvest. **Hanging suit** stocks a Pilot or EVA suit
  in the native holder. Open the locker and interact to take it. Assign a room for campaign
  saves. Child `Mountable` seats, beds, lockers, and closets suppress contact with their own
  solid colliders while the player is mounted.

### Wall and hull layering

Use 1.25 m `BlockWall` (`shipyard.wall.block`) for partitions and 0.625 m `BlockWallOutside`
(`stock.wall.hull`) or paired `BlockWallOutsideWindow` panels at exterior edges. Custom samples
check a six-tile sightline before glazing. See the [building guide](station-building-guide.md)
for window planning and avoiding coplanar faces.

### Stock features out of scope

Quest and NPC triggers (`GameEventManager`, `DialogMenu`, `AssistanceBot`, `Breathless`) depend
on story progression and singleton NPCs in `level1` and stay with stock stations.

## Module measurements

Dimensions and pivots are Unity units in asset-local X, Y, Z. The workspace places the authored
pivot at the grid origin with identity rotation and source scale. `Stock yaw` is the source's local
yaw in Shipyard. Relative paths are under `StaticObjects/ShipyardStationParts/`; full paths start
with `StaticObjects/`.

| Asset ID | Source path | Dimensions (X × Y × Z) | Pivot | Stock yaw | Stock collision |
| --- | --- | --- | --- | --- | --- |
| `shipyard.floor.block` | `Floor/BlockFloor[0]` | 1.25 × 0.625 × 1.25 | Walkable top center, Y = 0 | 90° | Solid box, center (0, −0.3125, 0) |
| `shipyard.wall.block` | `Walls/BlockWall[0]` | 1.25 × 3.125 × 1.25 | Base center, Y = 0 | 0° | Solid box, center (0, 1.5625, 0) |
| `shipyard.door.frame` | `Doors/DoorFrame[0]` | 1.25 × 3.125 × 0.25 | Threshold center, Y = 0; depth on Z | 270° | Solid non-convex mesh; clear opening below lintel |
| `shipyard.door.gate` | `Doors/DoorFrame[0]` | Same as `shipyard.door.frame` | Threshold center, Y = 0 | 270° | Stock frame + separate moving gate leaf in playtest |
| `shipyard.ceiling.block` | `Ceil/BlockCeil[0]` | 1.25 × 0.625 × 1.25 | Underside center, Y = 0 | 90° | Solid box, center (0, 0.3125, 0) |
| `shipyard.prop.corner-shelf` | `IndoorEnvironment/YardStorage/YardStorageContent/ShelfCorner[0]` | 0.5 × 0.09375 × 0.5 | Corner (0, 0, 0); +X, −Z, Y ∈ [−0.03125, 0.0625] | 0° | Solid convex mesh |
| `shipyard.prop.trash-can` | `IndoorEnvironment/YardHallway/YardHallwayContent/TrashCan` | 0.375 × 0.625 × 0.25 | Base center, Y = 0 | 180° | Solid convex mesh |
| `shipyard.dock.airlock` | `Airlocks/Docker` | 2.625 × 3.125 × 2.5 | Passage floor center; station Z = −1.25, hatch +Z | 180° | Solid non-convex shell + sliding gate in playtest |
| `fuelstation.prop.dining-table` | `StaticObjects/FuelStationParts/IndoorEnvironment/FuelKitchen/FuelKitchenContent/Table (1)` | 1 × 0.5625 × 1 | Floor-level center | — | Solid non-convex mesh |
| Exterior tank | `StaticObjects/FuelStationParts/Structures/HugeFuelTank` | 3.125 × 5.3125 × 3.125 | Base center | — | Solid convex mesh |
| Station solar array | `StaticObjects/SolarStationParts/SolarPanels/SolarPanel[0]` | Solar plate group + mounting base | Base pivot | — | Box and convex shapes |

In `Doors/DoorFrame[0]`, `Door02/Door` has a separate convex solid collider that moves with the
gate, `AntiCrasher` and `PlayerDetector` use trigger colliders, and `PlaceRestrictionArea` is a
construction marker. The catalog's frame mesh serves as an inert passage preview.

## Window placement

- **Hull window** is 1.25 × 3.125 × 0.625 m and extends along local +Z. Point its +Z into
  the room. **Hull side wall** extends 0.625 m along local −Z. Point its +Z into space.
  Both pivots sit 0.625 m beyond the floor edge. This aligns both wall faces with the white
  trim facing the room. Use **Free** mode or the Inspector for edges between grid centers.
- Pair **Hull window (mirrored)** and **Hull window** 1.25 m apart at the same height and yaw.
  On a run ordered along the exterior-facing wall's local +X, place the mirrored panel first.
  Use **Panoramic corner window** for wrapped corners.
- Finish ordinary hull runs with the exposed sides of the floor and ceiling blocks, as on stock
  Solar, Oxygen, and Fuel stations. **Hull fascia** (`stock.hull.base`, `BlockFloorOutsideSlope`)
  is an optional sloped piece used on selected Shipyard edges. For that stock assembly, align
  its pivot with the wall pivot in plan, face its local +Z toward the room, and place it at
  ceiling height (`Y = 3.125`). Roll the lower piece 180° at floor height (`Y = 0`).
- **Deck railing** (`stock.trim.railing`): occupies local `X ∈ [-0.625, -0.5625]`,
  `Z ∈ [-0.625, +0.625]`. Place on tile centers at 0°/90°/180°/270° to run flush along pad edges.

## Placement and connectors

- **Grid & elevation:** X/Z snaps to 1.25 m. The visible grid covers the draft with build margin
  and follows camera pan/zoom in five-tile steps. Elevation uses 0.625 m increments or typed
  height. Grid props, furniture, and storage use the highest upward floor hit at snapped X/Z
  up to half a slab above **Floor Y**, including pickable raised floors and overlays. Mesh or
  solid collider protrusions lift the pivot as needed. Free mode and plane fallbacks use
  **Floor Y**. Preview and placement share the corrected pose. Saved poses persist.
- **Surface & ceiling:** Buttons, switches, and Wall status display face vertical or sloped
  normals and rotate around the normal. Other furniture, storage, lights, and props face +Z
  out of vertical walls. Strip/panel lights, posters, and decals align their flat face.
  Surface mode offsets along the normal using rotated/scaled mesh bounds (corner shelf +0.03125
  above level floor). Ceilings use active room top when its floor matches **Floor Y**, or
  **Floor Y** + 3.125 m. Surface ceilings snap to wall tops or adjacent ceilings on the grid.
- **Picking & overlap:** Blocks use root boxes, frames non-convex root mesh, shelves convex root
  mesh. Doors and airlocks preview closed except the mated collar. Runtime uses native gates
  and detectors. Overlap is allowed in most tools. The brush skips same-asset occupied cells.
- **Rooms & doorways:** New pieces target the selected room. Door **Back** is −Z and **Front**
  +Z. **Link nearby rooms** samples both sides, marks the door shared, and draws both links.
  The gate remains active when the vacated room hides.

Connector poses use local +Y as up; each face position and facing sign match the same asset side.

| Connector | Local position | Local facing | Compatible connectors |
| --- | --- | --- | --- |
| Floor edge | (±0.625, 0, 0), (0, 0, ±0.625) | ±X, ±Z | Floor edge or threshold |
| Frame threshold | (0, 0, 0) on both sides | −Z and +Z | Floor edge |
| Airlock threshold | (0, 0, −1.25) | −Z | Floor edge |
| Frame jamb | (±0.625, 0, 0) | ±X | Wall face |
| Wall face | (±0.625, 0, 0), (0, 0, ±0.625) | ±X, ±Z | Frame jamb |
| Ceiling edge | (±0.625, 0, 0), (0, 0, ±0.625) | ±X, ±Z | Ceiling edge |

The solver pairs compatible connector origins with opposite facings, prefers a pivot within 0.4
units of the cursor, and breaks distance ties by smaller rotation change. A door frame straddles
adjoining floor edges at threshold height with jambs meeting wall sides; its 0.25 m depth sits
centered in a 1.25 m wall, leaving a 0.5 m recess on each side.

## Station patterns

**Compare** shows a read-only original Shipyard, Fuel, Oxygen, or Solar station or a saved
prefab beside the draft. Fuel and Shipyard include their planetoids. Normal viewport controls
apply to both. Detection boxes are measured independently of floor tiles.

| Stock station | Example detection volume (X × Y × Z) | Modules and approach |
| --- | --- | --- |
| Shipyard | YardWorkshop 6 × 3.5 × 6; YardLibrary 5 × 3.5 × 5 | Block floors, ceilings, five DoorFrame groups; dock opens into a narrow entry before the main hall. |
| Fuel | FuelMain 6.5 × 3.5 × 7.25; FuelKitchen 7.5 × 3.5 × 5 | Industrial tanks, pipes, furnished galley; dock sits on the side of the complex. |
| Oxygen | Conservatory wings 10 × 3.5 × 7.5 | Repeated glazed rooms, plants, connecting halls; vestibule links to the main room. |
| Solar | SolarMain 7.5 × 3.5 × 7.5; SolarConnectorL 5 × 3 × 4.75 | Central equipment room, paired wings, six exterior solar arrays; dock feeds main room via vestibule. |

## Docking airlock

Shipyard's `Docker` collar meets the ship floor at local Z = +1.25. Its opening is
1.125 × 1.4375 m. Campaign aligns the ship facing into the collar at +1.875 m from the pivot.
The roof is 2.5 m high, 0.625 m below a standard room. Place **Airlock hull trim** 1.875 m
inside the collar pivot so its 1.25 m depth meets the shell. Add straight/glazed sleeves on
1.25 m centers for deck, cover, and sides.

For a sealed junction between a dock vestibule or **EVA outer airlock** (`Airlocks/Airlock`,
2.625 × 2.5 m) and a 3.125 m room:

- Flank the 1.25 m threshold with full 1.25 × 3.125 × 1.25 **Wall blocks** to avoid gaps and
  wall-cheek z-fighting.
- Set **Floor block** to Y = 0 and the lower **Ceiling block** to Y = 2.5 m (spans 2.5–3.125 m
  against the roof). Add 0.1 mm when a dock threshold shares a `DoorFrame` cell, as at stock
  Oxygen. Cap the threshold and cheeks continuously at Y = 3.125 m (spans 3.125–3.75 m) to
  block sunlight at roof seams, as at stock Fuel and Shipyard.
- Mount the EVA airlock flush to the outer threshold face, 1.875 m from tile center along
  the outward normal. Omit exterior hull panels behind the three-tile block bulkhead.

Use piles, plates, feet, and asteroids for supports and optional fascia/bumpers on edges.
See [campaign docking](campaign-stations.md#docking-and-boarding) and
[test a docking approach](playtest.md#test-a-docking-approach).

### Docking boarding hatch

Use **Docked hatch (open)** for a ship and station already mated in one prefab. Both leaves stay
open without a player trigger. Use the same room across the permanent opening.

Use **Docking boarding hatch** for a passage controlled by player proximity. It
uses the Shipyard collar and its two moving leaves. Link the two rooms across the leaves
using **Link nearby rooms** or assign the local −Z and +Z rooms in the Inspector. It opens
on approach from either side. Use **Docking airlock** for a campaign docking point.

## YardLibrary doorway

`Doors/DoorFrame[0]` contains `Door02` (`Gate`) and `PlayerDetector` (`EntryDetector`) referencing
two rooms under `IndoorEnvironment/`:

| Side | Room | Content root relative to `IndoorEnvironment/` |
| --- | --- | --- |
| Inner | `YardLibrary` | `YardLibrary/YardLibraryContent` |
| Outer | `YardHallway` | `YardHallway/YardHallwayContent` |

`EntryDetector.Awake` binds `Load` to `Gate.OnOpened` at opening start, enabling both rooms.
`Gate.OnClosed` fires after closure and runs `ClaimContents`. Both room detectors assign
loose items, furniture, and the player's room. With optimization and player tracking active,
only the current room stays enabled. Map Builder syncs both native `DoorFrame` indicators
(mirroring one if needed) on open, close, and lock. Open is green and closed red.
The detector retains the player after trigger exit.

`Room.SetContentEnabled` sets root activity, records `RoomData.contentEnabled`, and emits
the content event. Gate and trigger live under `Doors/` outside both content roots, so they
can reopen hidden rooms.
