# How this can grow

None of this is built yet. It says where each thing would attach, so the first slice does not have to be undone.

The generator works in steps: recipe → `Sketch` (roads, tracks, greens, ponds, streams) → `VillagePlan` (land, plots, where things stand) and one `BuildingPlan` per model → meshes at three levels → export. New features should change or read the *plans*, not the triangles.

## Interiors

`BuildingPlan` already knows each hall's size, storeys, door and windows in metres. An interior would be:

1. A `RoomPlan` made from the `BuildingPlan` and its own forked random stream: split each storey into rooms along the wall bays, keep windows clear, put the stove under the chimney (`ChimneyX`) and stairs where there are two storeys. A forked stream means existing exteriors stay the same.
2. An interior mesh: inner wall faces, floors, ceilings. Today's walls are single sheets with doors and windows painted or set on them. **The real work is cutting openings through walls**, in `BuildingMesher`.
3. A separate mesh or file per building, so a game loads it only when someone is near. The outside keeps its cost.
4. Furniture as models in `Catalog`, placed like yard props, with the same reachability test the doors have.

## Decay

One value per building, 0 to 1, stored in the plan:

- Low: tints, more roof sag, missing shutters and fence panels. This only changes numbers and lists that already exist.
- Medium: patches missing from the roof, with rafters below. Needs holes in `RoofMesher` and an inside to look at, so it comes after the inner walls.
- High: a wall cut down to a ragged height, rubble, and no roof. A separate way of meshing the same plan.

Copies share a mesh, so each decay stage of a house is another model and another draw call. Use a few stages, not a sliding scale.

## New shapes

A shape is a method in `Sketcher` that returns a `Sketch`, a name in `VillageShape` and an icon in the app. The planner, the export and the drawing tools need no change. Streams, bridges and the watermill are in `Planner.Streams.cs`; the order of its steps in `Planner.Run` matters and is explained at the top of the file. A moat around a castle is already a stream that ends where it starts.

## New styles

A style is a JSON file in `Styles`: colours, wall and roof kinds, proportions, fence types, trees. A new look built from existing kinds needs no code. A new *kind* of wall or roof needs a pattern in `Atlas` and perhaps a case in the mesher.

## Bigger places

Towns, castles and moats need another planner, not another style: `Planner` lines plots up along roads. Terrain, routes, `Occupancy`, models, export and the app can be reused as they are.
