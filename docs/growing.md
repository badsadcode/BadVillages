# How this can grow

Where new things attach, so that nothing has to be undone. Unless it says otherwise, none of this is built yet.

The generator works in steps: recipe → `Sketch` (roads, tracks, greens, ponds, streams) → `VillagePlan` (land, plots, where things stand) and one `BuildingPlan` per model → meshes at three levels → export. New features should change or read the *plans*, not the triangles.

## Interiors (built)

`InteriorPlanner` turns a `BuildingPlan` into an `InteriorPlan` with its own random stream: rooms, partitions, hearth, stair and furniture. `InteriorMesher` cuts the openings and builds the parts, and `Interior.Build` does both. The closed models are not involved, so nothing here can change an exported village.

- A new piece of furniture is an entry in `Furniture.All` with its footprint and a method that builds it. Name it in the planner's list for a room to see it used.
- A style's furniture is the `indoors` block of its JSON: `instead` names what stands in for a common piece (dice pick one of several), `also` what a kind of room gets on top, `hearth` what people cook on. The planner's lists only name common pieces, and `Against` swaps them. A piece for one style goes in `Furniture.Styles.cs` with the common piece it is *for*, so that a futon still counts as a bed.
- A new room is a `RoomUse` and a furniture list. `Put` keeps a piece only if every door, stair, room and other piece can still be reached.

Rooms made by hand are an `InteriorDesign` in the recipe, one per building model. It holds only what a person decided: walls, what rooms are for, doorways, the stair and furniture. `InteriorReading.Of` fits it to the building and gives an ordinary `InteriorPlan` plus a list of problems, so the mesher and the exporter do not know the difference.

- A wall is a cut through one room, from side to side, in the order of the list. That keeps every room a rectangle. A wall that cuts no room is kept in the design but not built.
- `InteriorDesign.Of(plan)` turns a planned interior into a design, and reading it back must give the same rooms. A test holds every building of every style to that, so a planner that learns something new has to teach it to the design too.
- Edits are methods in `InteriorEditing` that take a reading and return a new design. The app's `RoomEditor` only picks, drags and draws.
- `Seed` in a design is the village seed its building came from; `VillageRecipe.SeedFor` makes the catalog use it. That is what keeps the building the same when the village is shuffled.

## Trades and facades (built)

A trade is a `BuildingKind` with a method in `BuildingPlan`, a flag in `Trades`, a `PlotKind`, a sign in `FacadeMesher.Sign` and a case in `InteriorPlanner`. Its model is only made when the recipe asks for it, and after all others, so recipes without it export the same bytes. A bakery, a potter or a market hall would go the same way.

What a facade can have is listed per style in the `facade` block of its JSON: tints, paints, timber patterns and chances. `Facade.Dress` rolls them from a random stream of its own, in a fixed order, so a new feature has to be rolled *last*.

## Decay

`BuildingPlan.Decay` has three stages, not a sliding scale: copies share a mesh, so each stage of a house is another model and another draw call.

- `Planner.Ruins.cs` runs last. It picks what falls, with dice of its own, and only swaps, adds and removes instances, so ruins never move anything. `Catalog.Ruin` makes the model of a stage when it is first needed.
- `Collapse` says how high the walls still stand at any place of a building. `RuinWall` cuts one wall down to that: upright strips with a height each, so holes, broken edges and ends are all the same thing. `Crumble` is how a material breaks, and `Skin` is what covers a face. `RuinWall.Dress` then adds what `Stonework` makes: blocks along the broken top, stones around arches (a `Hole` with a `Point`), and hanging ivy. Blocks take their colour from `Stonework.Match`, so they follow the style and any material somebody picked.
- `RuinMesher` builds what is left from the same plan as `BuildingMesher`. A new kind of building works by itself if it is a `HallPlan`; anything else needs a branch in `Build`, or has to be left out in `Fits`.
- City walls are in `RampartRuins.cs`. Each end of a panel stands at one of three heights, and `Planner.Fallen` gives the same answer to both panels that meet there.

Ancient places have no sound version. Add one to `Ancient` and to `AncientMesher`: `Half` is the ground it covers, and its foundation has to reach 2.2 m down for slopes.

The abbey is put together in `AbbeyKit.cs` from the same calls that make its single pieces, so a new piece is one line in `Pieces`. `Stonework` lays the stones: `Wall` takes a function that says how high the wall still stands, and the arches in it. Courses are moved so that one begins where an arch does, and blocks are cut straight behind the stones of the arch, which cover the difference.

## New shapes

A shape is a method in `Sketcher` that returns a `Sketch`, a name in `VillageShape` and an icon in the app. The planner, the export and the drawing tools need no change. Streams, bridges and the watermill are in `Planner.Streams.cs`; the order of its steps in `Planner.Run` matters and is explained at the top of the file. A moat around a castle is already a stream that ends where it starts.

A sea is one line in the sketch, `SketchKind.Coast`. `Sea` turns it into an area and a map of distances to the coast, negative in the water, and everything that has to stay dry asks that map. `Planner.Coast.cs` has the rest in the order it happens: shape the land, place piers and huts before the plots, meet the planks with the ground, and last the boats and gear. A lakeside place needs nothing new: a coast across the land is a lake as well as a sea.

A quay is another line, `SketchKind.Quay`, and `Sea` splices it into the coast. `Quay` knows its stones, corners and mole, and answers how far a place is from the edge; `Planner.Port.cs` shapes the ground, places jetties, mole, cranes and cargo, and finds the street along the quay for the warehouses; `PortMesher` has the models. Stones lie in straight runs, so every bend is covered by a round corner piece. Whatever is built from straight pieces needs something like it: the walk behind a palisade has `WallLanding` at bends and `WallStep` where panels differ in height, put there by `JoinWalk`.

A castle is an area in the sketch, `SketchKind.Castle`. `Planner.Castle.cs` raises the hill under it, leads a street to it, and finds places along its walls for what stands in the courtyard; each building there has a plot of `PlotKind.Castle`. Its walls are a second `Rampart`, built by the same code and models as a city wall, under names that start with "Castle". Whatever cares about any wall loops over `VillagePlan.Ramparts`. A keep is a `HallPlan` with `Thickness`, no roof pitch and up to four storeys, dressed by `KeepMesher`; `InteriorPlan.Flights` are its stairs.

A garrison is an area too, `SketchKind.Garrison`. `Planner.Garrison.cs` levels it together with the banks of a moat, finds places for its buildings with the same `StandAlong` that fills a castle's courtyard, and lays out the drill yard. Those buildings have plots of `PlotKind.Garrison`, and `TryPlot` keeps everybody else out. `Sketcher.Fortress` is only a wall, a castle, a garrison, a closed stream and three roads, so a presidio or a border fort needs a sketch, not a planner. Machicolations are `_jut` in `RampartMesher`: the parapet stands at `Out` instead of `_half`, so a new piece of wall with a parapet has to use `Out` and `Hem`.

A quarter of equal houses is an area in the sketch, `SketchKind.Rows`. `RowQuarter.Lay` divides it into a street around, lanes and plots; `Planner.Rows.cs` adds those streets to the plan, levels the ground, places the houses before all others and paves with logs. `Sketcher.Grod` is only a coast, two roads, a track, a wall and one such area, so barracks in a fort or terraces in a mining town need a sketch and perhaps another house, not a new planner. A shape with settings of its own has them in `VillageRecipe.Usual(settlement, shape)`, and has to be picked with `Shaped`.

## New styles

A style is a JSON file in `Styles`: colours, wall and roof kinds, proportions, fence types, trees. A new look built from existing kinds needs no code. A new *kind* of wall or roof needs a pattern in `Atlas` and one in `RichAtlas` and perhaps a case in the mesher; `WallKind.Clay` is an example.

What only some styles have is also switched on in the JSON:

- In a building's block: `flat` and `dome`, `veranda` (depth) with `verandaChance`, `skirt` (a roof between the storeys), `balcony` and `falseFront` (chances), `roofStones`, `shutters`, `flue`, `flare`, and `plasteredTower` for a chapel. `BuildingPlan.Finish` decides which house gets what, with dice of its own, and `FrontMesher` builds it for closed and enterable models alike. A veranda stands on the foundation, so it moves the hall back inside its footprint.
- For the whole style: `steeple` and `mill` (`LandmarkMesher`), `trees` (`TreeMesher`), `paper`, `paddies`, `streetGate`, and `clutter`, a list of names from `Clutter.All`. `Planner.Flourish` places the last two after everything else. A style that lists none keeps its villages exactly as they were.
- `SteepleKind` also says whose place of worship it is: no crosses, pews or altar outside of churches.

Still European everywhere: castles and their keeps, boats, and market stalls. A Japanese castle needs a keep of its own next to `KeepMesher`.

Longhouses are ordinary halls with extras from `LonghouseMesher`. In a style's `house` block, `openFire` swaps the chimney for a long fire (`InteriorPlanner.Longhouse`), `props` adds the leaning posts, and a `sag` below 0 raises the middle of the ridge. `dragons` and `shields` are in the `facade` block.

Detail is geometry on top of the flat building, only at LOD0. `Catalog` puts a `Detailing` on each `BuildingPlan`, the mesher hands it on as `MeshBuilder.Detail`, and shared parts such as `FlatBeam` and `RoofShape.Build` check for it, so closed and enterable models get the same. Roof layers are in `RoofDetail.cs`, everything on walls in `WallDetail.cs`. The storybook changes a style before anything is planned (`BuildingStyle.AsStorybook`), with numbers from the style's own `storybook` block; `LeanOut` tilts only the outer faces of walls, so rooms and furniture stay as they were.

Wonky is a `Warp` on the `BuildingPlan`: one function from the straight building to the crooked one, applied to finished meshes. Anything else that belongs to a building has to go through it as well, as doors, furniture, room markers and `SailHub` do. The bend is worked out at the corners of a grid and blended between them, and faces are sliced along that grid first; without this, windows leave their walls and thin strips turn over. How far each style goes is in its `wonky` block.

A house that is not a rectangle is a `HallPlan` with `Wings`, each a one-storey hall that leans against one side. `HouseShapes` rolls them or reads them out of a drawing, `Wing.Roof` runs a wing's roof on until it meets the main one, and `BuildingPlan.Blocks` is the ground they cover. The model stays centred on its footprint, so the hall moves by `BuildingPlan.Shift`. Wings on wings and two-storey wings are not there yet; both need a valley against a roof that is itself cut.

Round huts (`round` in a style's `house` block is the chance of one) are a `HallPlan` with `Round` set. `HutMesher` builds them from twelve flat sides, so doors and windows are the same as anywhere else, and `MeshBuilder.Round` shades them smoothly. Inside, `InteriorPlan.Inside` is the square that fits in the circle, and the planner works in that. A round tower for a city wall could start from the same sides.

## Bigger places

Settlements are one planner with other numbers: `VillageRecipe.Usual` holds what is usual for a hamlet, a village and a town, and `Planner.DividePlots` lines rows of town houses up wall to wall. 

## Fences (built)

`Planner.PickFence` decides per plot, with dice of its own. A new kind is a value at the end of `FenceKind`, a panel, post and gate in `FenceMesher` (or a file of its own, like `DryStoneMesher`), a name in the app's `FenceNames`, and an entry in `otherFences` of the styles it suits. Models are only made for kinds that a village uses. Do not add a kind to `otherFences` of a style that is already out there: it changes the draw for every saved recipe. `dryStone` shows the way around that: it swaps kinds after the draw, and recipes from before it leave it off.

## City walls (built)

`Planner.RaiseWall` runs after the houses are placed. `Outline` draws a line around everything that has to be inside, `Fit` turns it into a `Rampart` (runs, gates, towers, joints) or says where it does not work, and then that spot is taken inside and the line drawn again. If no line works, `Planner.Walled` plans once more with plots further from the end of the land. `RampartMesher` builds the pieces.

- A new kind of wall is a value in `CityWall`, its measures in `Rampart`, its cases in `RampartMesher` and a material in `Atlas.MasonryOf`. The planner needs no change.
- Stone and brick have a tile of their own in the atlas, only painted when a recipe has such a wall, so other atlases stay as they were.
- A shape that comes with the line of its wall, like the gród and the fortress, must be named in `Planner.Walled`, or a drawn copy of it differs from the original.
- A drawn wall is `SketchKind.Wall`. `BuildDrawnWall` sends it through the same `Fit` before the plots are divided, and `Fit` then leaves gaps instead of giving up.
- A star fort would need low, thick walls and arrowhead bastions instead of towers: a kind of wall with a joint of its own.
