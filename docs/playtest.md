# Isolated station playtest

## Start a test

Use **Entry** (**P**) on an interior floor inside exactly one room, or open a sample with an
entry. Resolve any editor validation messages before starting.

Playtest builds a disposable station at the world origin for depth precision, pauses the
campaign world, ship, and ticks, and copies its sun and shadow settings. The player keeps normal
input, camera, and HUD with copied data and credits, a disposable suit, and empty belt and hands.
Writes, mutations, and interaction notifications stay blocked until restoration succeeds.
A failed restore logs the cause and keeps writes blocked until reload. Test objects, including
[Grabbable imports](custom-models.md), use IDs outside the live and saved campaign indexes.
Lookup drops destroyed test objects before falling back to the game.

Furniture edit mode (**B**) affects test furniture only. The console allows local commands
such as `print_state`, `add_money`, `spawn_item`, `god_mode`, `noclip`, and `set_time_scale`.
It blocks and reports campaign commands such as `save`, `load`, `start_sequence`,
`complete_sequence`, `start_event`, `reset_events`, `teleport_ship`, `dock`,
`teleport <space_object>`, `set_creature_reputation`, `set_creature_enabled`,
`add_upgrade_points`, and `set_tick_time`.

## Enter and leave rooms

Vacant rooms linked by gates or served by elevators start culled. On approach, the stock
`EntryDetector` loads both rooms before the gate opens and both indicators turn green. After you
clear the threshold, the gate closes, its indicators turn red, and the vacated room's contents
deactivate. The shell stays active for the EVA seal. Rooms start at 24% oxygen and 22 °C. With
**Disable interiors** off, exiting through an EVA airlock reloads every room, following the stock
station behavior.

Square panels get minimum shadow depth bias. A stock threshold between flush floor blocks uses a
temporary mesh without its buried end faces to prevent a shadow across the opening. The visible
floor, collider, and doorway shadows remain. See the [lighting budget](station-building-guide.md#balance-room-and-exterior-lighting).

Use normal interact for [native fixtures](stock-assets.md#gameplay-cloning-rules), including
mounts, locker and closet doors, chest lids, fridges, trash cans, plants, vending and shop
terminals, sales bay scan/sell controls, keypads, EVA transitions, elevator calls, and
standalone buttons and switches. Unequip the suit to use a bed. Use normal cancel to leave a mount or hiding
spot. Task dispensers display print status and produce disposable chips without starting campaign
tasks. Refillers have blank screens and their buttons show **Requires a docked campaign ship.**
[Refill in Campaign](campaign-stations.md#docking-and-boarding). Decryption Terminal, Ship Builder,
and Ship Painter keep their chip, schematic, and paint previews and show
**This terminal is disabled during Playtest.** on interaction.

[Wiring](station-prefabs.md#wire-controls-to-modules) works in both modes. Light commands toggle
one fixture. Door commands request a normal powered opening, subject to locks and obstructions.
The door closes after you leave its detector, or after a short hold if nobody enters.

Playtest starts indoors with normal gravity and clears space mute. Items use their room's gravity
even when the pilot is elsewhere. The EVA airlock updates item room and gravity. Original loose
items start settled at their authored poses, and spawned items also stay within the test.
Opening the editor pauses campaign music through Playtest. Closing it restores playback position
and the campaign music lock. Space mute follows the environment separately.
When a test airlock unloads, Map Builder restores the prior space mute even if stock airlock
teardown throws. The original exception still propagates.

## Stock device previews

The **Wall status display** uses the ship airlock layout. With
[Read hatch state](station-prefabs.md#wire-controls-to-modules) it shows **OPEN**, **MOVING**, or
**CLOSED** and a separate lock state. Kestrel's mated hatches show **OPEN**. An unconfigured
display shows **HATCH UNLINKED**. Pressure, movement, and rotation show **N/A** without a live ship,
including Kestrel and simulated approaches. A native Campaign dock can supply normalized airlock
pressure, motion, and steering from its ship.

| Device | Playtest controls |
| --- | --- |
| **Climate panel**, **O2 console** | Start off at 22 °C and 24%. Use stock power, then adjust in 1 °C or one-percentage-point steps. Climate has a units switch. Power off blanks the screen and pauses the controller. |
| **Breaker panel** | Slide the cover open. Power on the meter and toggle light, door, and system circuits to change battery load. All start off. |
| **Status screen** | Power on and scan for a sample lifeform marker, temperature, and oxygen. Switch between Celsius and Fahrenheit. Mount with −90° local Z roll for an upright screen. |
| **Cell loader** | Insert an Energy, Oxygen, or Fuel canister from the side. Start/stop drains or pauses it. Eject returns its remaining contents with gravity set by the outlet room. |
| **Cryo capsule** | Step fully into the open cabin to light it, show the subject readout, and seal the rigid leaf. The leaf reverses if you cross its path. Exterior vitals appear when sealed and go dark when reopening starts. Reopen with the moving interior fingerprint pad. The cabin stays lit until you exit. |
| **Code lock** | Read the demo PIN under **Info**, enter it on **PIN Code**, then interact with the cyan center button in the left cluster to **Apply**. **Logbook** shows **OPEN** or **FAIL**. Left/right switch tabs, up/down choose **Apply**, **Revert**, or **Reset**. Use a wired [Wall keypad](station-prefabs.md#wire-controls-to-modules) for a door PIN. |
| **Data bench**, **Ship skin changer** | Outside buttons browse sample diagnostics or skins. The center button runs the diagnostic (screen and red/green lamp show the result) or selects the skin on that terminal. |
| **Pilot console** | Power on for scan, docking, mass, and log. Power cycling retains the readouts and log. Modes include deceleration, stabilization, and afterburner. Warning icons start hidden. Wheel and PIN pad are scenery. |
| **Engine control panel** | Afterburner and generation switches update thrust, mode icons, consumption, and generation. |
| **Fuel generator unit** | The power switch starts or stops vibration and positional motor audio. |

**Interactive (fake)** cards use normal equipment titles in Playtest. Their per-device state
resets for each test, and culling pauses scans and transfers. They simulate local displays,
controls, motion, and audio independently of power, doors, atmosphere, vitals, flight, docking,
inventory, credits, resources, quests, and saves. The table's devices are scenery in Campaign.

## Handle loose items

Use stock grab/drop and item interactions for [loose items](stock-assets.md#loose-pickups).
Empty packages stay empty. Desk chip racks accept and eject chips. The Cell loader drains
disposable canisters and reads the remaining contents on reinsertion. A new test resets item
poses, contents, and storage slots.

Removing a campaign station deletes the saved loose items bound to its rooms and authored item
slots. Drop items you want to keep in another room before scheduling a
[campaign station removal](campaign-stations.md#remove-a-placed-station).

The **Desk radio** supports play/pause and volume. Track selection, autoplay, replay, and shuffle
use CustomMusic. Without tracks it uses the stock audio event. Playback ends with the test.

## Mine ore

Interact with the **Mining drill** button to lower and spin the head, drop ore beside the drill,
and retract. Leave space at the outlet. Interact again for another batch. Unloading the room
stops and retracts the drill. The next run starts a fresh batch. Carry the disposable ore to an
**Ore processor furnace**.

## Test a docking approach

Place a **Docking airlock** with −Z flush to a walkable floor inside one room and +Z facing the
ship. Select it and choose **Test dock approach**. Walk from the temporary ship-side floor through
the open hatch and vestibule. This simulates an already latched ship. Use a
[campaign placement](campaign-stations.md) for flight and docking.

## Exit and restore

Press **F1** or cancel while standing. In furniture edit mode, cancel first clears the preview
or exits the mode. Death, leaving the area, editor failure, and scene transitions also end the test.

Teardown closes menus and modes, clears interaction and furniture focus, releases mounts and
elevator parenting, and returns the player
to the main scene with gravity, audio, time scales, flags, HUD, pose, camera, room, atmosphere,
equipment, credits, statistics, and controller state restored. It destroys disposable items
before notifying cash and inventory listeners. Listener and recovery-write failures log and
teardown continues.

Exit restores the editor sun. Closing the editor restores the campaign sun (including an unset
sun while the campaign owns render settings), world, input, cameras, cursor, and time. Draft edits
persist independently. See the [stock YardLibrary doorway](stock-assets.md#yardlibrary-doorway)
for gate events.
