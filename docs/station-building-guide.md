# Station building guide

See the [player controls](../README.md) for editor tools and [stock assets](stock-assets.md)
for dimensions and snapping.

## Avoid surface flickering (z-fighting)

Coplanar mesh faces flicker. Use one exterior hull layer where partitions already have finished
outer faces. For multi-floor elevator shafts, recess or stack liners between the lower ceiling
and upper floor without sharing either face. Stack exterior wall panels on the same wall line.
Use the specified [threshold ceiling heights](stock-assets.md#docking-airlock) to seal lowered
roofs without coplanar faces.

## Finish exterior hull edges

Show the slabs above and below typical walls and windows. Use **Hull fascia** at selected
sloped edges, or run it around the perimeter for a continuous blue band.
[Window placement](stock-assets.md#window-placement)

## Pair windows and keep sightlines clear

Pair standard and mirrored windows so the mullions meet symmetrically. Face glazing toward
open space with no nearby wings, walls, or docking sleeves. Leave a solid wall run for
wall-backed furnaces, dispensers, lockers, and other tall equipment.

## Respect open-back and single-sided models

Mount open-backed wall props, lamps, and switches flush against solid walls. Face desks,
lockers, beds, vending machines, terminals, and furnaces into the room. Leave standing space
in front of controls and clearance for seats and cabinet doors.

## Seal EVA airlocks cleanly

Use the [sealed one-tile threshold](stock-assets.md#docking-airlock). Start catwalks beyond its
outer edge to keep the chamber floor clear.

## Frame docking vestibules and bays

Center the collar at vestibule floor height with the ship hatch facing out and the inner
opening aligned with the hall. Seat the rear gantry beams into the sleeve's exterior sides
and keep their ends clear of the corridor. Extend the ribs and rails to fit the longest ship.

## Keep doorways and walkways unobstructed

Keep fixtures, storage, and seats off both doorway tiles and their approaches. Small pieces
can snag players or clip moving gates. Walk every doorway, elevator, and airlock in
[Playtest](playtest.md) before campaign placement.

## Align self-anchored swing gates

Safety gates pivot on their own hinge posts. Place paired leaves coplanar on the railing line,
with hinges at opposite ends so they meet in the center. Test both leaves for aligned closure
and smooth swing in the same direction, preferably inside the pad and clear of walkways.

## Balance room and exterior lighting

Space ceiling panels evenly, skipping shaft openings. Use wall strips for dim pockets and
assign interior fixtures to the room whose switch controls them. Use the space sun outdoors
and add fixtures where the layout needs them.

Square panels use a minimum range of 7.2 m, or 8 m in rooms spanning at least 10 m.
Minimum intensity is 4.8 below 60 m² and 5.5 from 60 m². Strips use minimum range 5.5 m
and intensity 1.8.

Fixtures in active rooms and exterior areas emit light even when their shadows are disabled.
To fit the shadow atlas, room lighting keeps up to one shadowed punctual fixture below 60 m²
and up to two from 60 m², with preference for square ceiling panels. Exterior lighting
allows up to one shadowed lamp post. Airlock and exterior strip lights are unshadowed.
Punctual shadows are briefly suppressed during room initialization. Check closed cabinets
and adjoining rooms for light bleeding through solid faces.
