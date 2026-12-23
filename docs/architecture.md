# Architecture

| Location | Responsibility |
| --- | --- |
| `MapBuilder/Editor/` | Workspace entry point, editor scene lifetime, and playtest handoff. |
| `MapBuilder/Editor/Viewport/` | Input dispatch, navigation, placement and editing gestures, guides, stock comparison, and rendering. |
| `MapBuilder/Editor/Draft/` | Draft edit commands, scene projection, draft replacement, and recovery timing. |
| `MapBuilder/Editor/Panels/` | Toolbar, inspector, hierarchy, asset browser, layout, styles, and deferred GUI actions. |
| `MapBuilder/Editor/Library/` | Prefab library actions and dialogs. |
| `MapBuilder/Editor/Campaign/` | Campaign placement dialog and editor-side campaign state. |
| `MapBuilder/Prefabs/` | `StationDraft` holds station-local records and undo/redo. `StationFile` validates schema 1 and writes files atomically. `StationLibrary` manages bundled samples, save state, local deletion, and recovery. |
| `MapBuilder/Data/` | `StationPack` parses pack manifests. `WorldPacks` discovers manifests and writes global placements. `CampaignPlacement` applies flight-map clearance rules. |
| `MapBuilder/Api/` | Public registration, version, and campaign event contracts for dependent mods. |
| `MapBuilder/Game/` | Native game hooks and reflection bindings in `GameInternals*.cs`. |
| `MapBuilder/Game/Campaign/` | Campaign station placement, flight-map display, docking, assembly, save records, and imported items. |
| `MapBuilder/Game/Stations/` | Shared station assembly, bounds, doors, lighting, traversal, and systems. |
| `MapBuilder/Game/Lod/` | Station shells, distant silhouettes, batched meshes, and original station visuals. |
| `MapBuilder/Game/Stock/` | Stock catalog, geometry, defaults, and scene sources. |
| `MapBuilder/Game/Blockbench/` | Custom model parsing and asset loading. |
| `MapBuilder/Playtest/` | `PlaytestStationAssembly` builds the inert station layout. `StationPlaytest` owns activation and teardown. `PlaytestObjects` owns temporary object IDs, `PlaytestOccupancy` owns room transitions, and the native player bindings own the controller, equipment, and campaign snapshots. |
| `MapBuilder/Resources/Catalog/` | Embedded stock kit with scene and Resources locators. |
| `MapBuilder/Resources/Prefabs/` | Embedded original and custom stations. |
| `tools/StationChecks/` | xUnit checks grouped under `Draft`, `Prefabs`, `Campaign`, `Packs`, `Playtest`, and `Stock`, including prefab deletion and station removal round trips. `Support` holds shared helpers, `Fixtures` holds JSON fixtures, and `Subject` builds source-linked production code for tests and Stryker. |
| `tools/GameCompat/` | Metadata preflight for game assembly references and hook targets. |

The editor uses Unity application focus on all platforms. On Windows it also checks
foreground window ownership before accepting editor input. Native Win32 imports are initialized
only when that check runs on Windows. Scene transitions and game hooks use managed APIs.

The BepInEx plugin owns its HarmonyX hooks from startup through destruction. Disabling the
component closes the workspace and leaves the hooks active so loaded campaign stations can
still be saved and the editor can reopen when re-enabled. Failed startup removes the hooks it
installed. Playtest and campaign placement use separate Harmony IDs so a failed hook can disable
its feature independently. HarmonyX runs later prefixes after a veto, so prefixes that replace
results or change gameplay state check whether the original is still scheduled to run.

The workspace applies one queued GUI action first. If a playtest is active, it updates the playtest
and returns. Otherwise it refreshes the draft projection and viewport before routing input. This lets
queued actions change the active dialog or tool before the same frame handles mouse and keyboard input.

The editor projects [schema 1 drafts](station-prefabs.md#schema-1) into its own scene. Compare
projects bundled originals and saved prefabs or uses captured stock scenes. Playtest and
Campaign assemble from the same draft records. Campaign keeps its own placement snapshots.

## Milestones

1. Plugin startup, stock asset resolution and collision, and recovery of camera, cursor, and controls.
2. Two-room authoring, connector and surface placement, room ownership, and editing history.
3. Prefab persistence across restart, missing and invalid assets, failed writes, and recovery.
4. Isolated station playtest, optimizing doorway lifecycle, teardown, and campaign save/load with
   and without sibling mods.
5. Stock-size samples, read-only comparisons, native interactions, and persistent placement through the flight map.
