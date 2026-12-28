# BadVillages

Makes game-ready hamlets, villages and small towns from a recipe and a seed. The same recipe always gives the same village.

![The app](docs/images/app.jpg)

| | |
|---|---|
| ![A medieval town](docs/images/town.jpg) | ![A Nordic market](docs/images/market.jpg) |
| ![Slavic](docs/images/slavic.jpg) | ![Medieval](docs/images/medieval.jpg) |
| ![Slavic street](docs/images/slavic-street.jpg) | ![Medieval yard](docs/images/medieval-yard.jpg) |
| ![Medieval ring](docs/images/ring.jpg) | ![A pond on a long green](docs/images/pond.jpg) |
| ![A watermill](docs/images/watermill.jpg) | ![A stone bridge](docs/images/bridge.jpg) |
| ![Rooms in a medieval house](docs/images/rooms.jpg) | ![A stove in a Slavic cottage](docs/images/indoors.jpg) |
| ![Eight facades, no two alike](docs/images/facades.jpg) | ![A smithy and a taproom](docs/images/trades.jpg) |

## Run it

You need the .NET 10 SDK and a graphics card with OpenGL 3.3.

```powershell
dotnet run -c Release --project src/BadVillages.App
```

Every setting is a slider on the right, **Materials** beside it changes what things are made of, and **Rooms** what is inside them; the lock beside it protects it from "Surprise me". The little maps on the left show what other seeds give.
Ctrl+Z / Ctrl+Y undo and redo, Ctrl+R shuffles the seed, Ctrl+S saves the recipe, Ctrl+E exports.

### Hamlets, villages and towns

- A **hamlet** is a handful of farmsteads scattered along a lane, each turned its own way.
- A **village** lines a street, with farms, gardens and a green.
- A **town** has 70 homes in rows of narrow houses, streets and a market square paved with cobbles, stalls, a ring road and yards behind the houses. Farms stand at its edge.

Switching moves every setting to what is usual there, except those you have changed. All of them combine with any shape, so a town can be a ring and a village can have a market.

### Styles

![Nordic, Highland and Mediterranean](docs/images/styles.jpg)

*Slavic* logs and thatch, *medieval European* timber frames, *Nordic* painted boards under turf, *Highland* stone and slate, and *Mediterranean* plaster with low tiled roofs.

![Log cabins, stone huts, mud huts, and the fire inside one](docs/images/huts.jpg)

Plainer places: *log cabins* with porches, stone chimneys and rail fences among conifers; *stone huts* under thatch and turf behind stone walls; and *mud huts* with smoothed clay walls, a painted foot and wattle fences. More than half of the homes in the two hut styles are round, the rest rectangular. In a town, the rows of houses are always rectangular.

![Viking longhouses, a turf house, and the long fire in the middle of one](docs/images/viking.jpg)

*Viking*: longhouses with ridges that rise in the middle, props leaning against the walls, dragon heads, painted shields, a stave church and a rune stone by the road. *Viking turf houses*: the same life behind walls of stacked sods. Neither has chimneys. The hall has one long fire under a hole in the roof, and the tavern is a mead hall.

![Seven styles from further away, each from its street](docs/images/world.jpg)

Seven more, each with buildings, fields, trees and yards of its own:

- *Medieval English*: hipped thatch over dark timber, dormers, hedges, straw beehives, and a stone church with battlements.
- *Alpine*: wide shingle roofs held down with poles and stones, a balcony full of geraniums over a stone ground floor, and a white church with an onion dome.
- *Feudal Japanese*: verandas, paper windows, thatch with a second roof between the storeys, a pagoda, rice paddies, cherry trees, stone lanterns, and a torii over the street.
- *Vietnamese*: long yellow houses with deep verandas under red tiles, a pavilion with swept eaves, paddies, bamboo and palms, and a village gate.
- *Wild West*: false fronts with painted boards, boardwalks, stovepipes, a wind pump, water towers, hitching rails, cacti, and a ranch gate.
- *African savanna*: round clay houses under tall thatch, granaries on stilts, thorn fences, acacias and baobabs, and a clay mosque studded with beams, as in the Sahel.
- *Arabian oasis*: flat roofs behind parapets, blue doors, awnings in the yards, date palms, an arch over the street, and a mosque with a dome and a minaret.

Where nobody mills with the wind, a lookout tower with a bell stands on the hill instead. The gate over the street only comes where a street leaves the map and both its feet find level ground.

A style is a JSON file in `src/BadVillages.Core/Styles`, so a new one that combines existing materials needs no code.

### Shapes of houses

![An L, a T and an annex, a drawn house, and the rooms in the wings](docs/images/houses.jpg)

**Homes** on the left picks what houses look like from above: plain *rectangles*, *mixed*, an *L*, a *T*, a *U*, an *annex* at one end, or *drawn*. Every wing has its own lower roof that meets the main one in a proper valley, and is a room of its own when you go inside. Two wings only fit where the house is wide enough; the others get one. Town houses in a row stay as they are, and so do chapels, barns and taverns.

**Draw houses** opens a sheet of squared paper, a metre to the square, with the street at the bottom. Drag rectangles onto it. The largest part becomes the hall, up to 7.5 metres deep and at least 6 by 4.5, and the others lean against it as wings. Green lines show what will be built, and anything that cannot be is named underneath. A house drawn deeper than it is wide turns its gable to the street. Draw up to eight, and homes take turns between them.

### Flat, detailed, storybook or wonky

![The same two houses flat, detailed and storybook, and six more styles from the storybook](docs/images/detail.jpg)

**Modelling** on the left (`--detail` on the command line) decides how much of a building is geometry and how much is paint:

- **Flat**: smooth walls and roofs, a few hundred triangles each. This is the default.
- **Detailed**: the same buildings with beams that stand out, round logs, battens, corner stones, window frames, rafters under the eaves and roofs in real layers of straw, tiles, slates, shingles or sods. Nothing else in the village moves.
- **Storybook**: detailed, and with the proportions of a picture book: curled eaves, saddle roofs, walls that lean out, crooked chimneys and steeples. Each style has its own set of these.
- **Wonky**: the storybook taken much further. Whole buildings lean, twist and bulge, ridges slope, and chimneys give up. Every model is crooked in its own way, windmills too, and every style has its own temper.

A detailed house has about 4,000 to 11,000 triangles up close, a round hut about 1,300. Past 45 metres it is as simple as a flat one, and the number of draw calls stays the same. A typical village goes from about 90,000 to about 210,000 triangles if everything is drawn at its finest, which no camera does. Windmills never get beams or straw, but wonky ones bend.

![Wonky houses, a chapel, a tavern, a windmill, a taproom and a town](docs/images/wonky.jpg)

Wonky buildings can still be walked into. Rooms, doors and window holes bend with the walls, and furniture stands upright where the bend puts it. The ground floor stays flat, so steps, paths and fences fit as before, and houses in a row lean only to the street or away from it. Bending needs more triangles: a house has about 7,000 to 24,000 up close and up to 2,300 past 45 metres, and that village about 320,000 at its finest.

### City walls

![A palisade, fieldstone, dressed stone and brick](docs/images/walls.jpg)

Pick one on the left, for any settlement and style:

- **Palisade**: sharpened logs with a walk behind them that goes on around bends and up steps on slopes, watchtowers on posts and a timber gate.
- **Fieldstone**: a rough stone wall with round towers under pointed roofs.
- **Dressed stone**: battlements, arrow slits and square towers.
- **Brick**: a roofed walk with loopholes, and one tall tower over each gate.
- **Timber and earth**: boxes of logs filled with earth, a breastwork of stakes, blockhouses and a roofed gatehouse. It comes with the gród below, and works anywhere.

The wall goes around all homes and farms; mills may stay outside. Streets get a gatehouse, tracks a small gate and streams a grated arch. Two sliders set its height and how far apart the towers are. The stone matches the style's foundations, and *City walls* on the Materials page changes it. Where the land is too tight, plots move in a little to make room, which can cost a few homes. If that does not help either, the app says so and leaves the wall out.

You can also draw it: *Edit village* has a **City wall** tool. The wall runs straight from corner to corner and closes by itself, gates appear where roads and streams cross it, and houses keep clear of it, inside or outside. Where it meets a pond, or a road at a slant, it leaves a gap and says so. Your first change in *Edit village* turns the automatic wall into a line you can pull about.

### Fences

![Tall boards, stakes, crossed rails, a hedge, zigzag rails, leaning poles, iron railings and a plastered wall](docs/images/fences.jpg)

There are fifteen kinds: pickets, wattle, rails, stone walls, tall boards, stakes, crossed rails, zigzag rails, leaning poles, hedges, iron railings, plastered walls, bamboo, heaped thorn bushes and dry stone walls. Left to the style, neighbours differ: each style has a few kinds that suit it, and **Fence variety** says how often a plot uses one of those instead of the usual fence. In a town, that adds about 6 to 8 draw calls. Or pick one kind for yards, for farms or for the chapel (`--yardfence hedge --farmfence stakes --chapelfence iron`). **Fences** still sets how many plots have one at all.

![An English farm behind a dry stone wall](docs/images/drystone.jpg)

**Dry stone walls**, as in Scotland and northern England, are stacked without mortar: wide at the foot, with long stones that go right through and a row of stones on edge along the top. Highland, stone hut, English and Viking turf villages have them around yards and farms. Their chapels keep the plain stone wall, and `--yardfence stonewall` brings it back elsewhere. Every other style can have dry stone too: `--farmfence drystone`.

### Smithy, tavern and facades

A village has a **smithy** and a **tavern** unless you untick them. The tavern stands near the middle, with tables in front, and has a bar, a kitchen and guest beds. The smithy has a wide door, a forge, an anvil and bellows. Each hangs out a sign and takes the place of one of the homes you asked for. Where fewer than three homes would be left, the village does without them.

The **Facades** slider says how much houses may differ: colours of walls, roofs and shutters, dormers and flower boxes, and per style timber patterns and stone ground floors, or carved window crowns and crossed boards on the ridge. It never changes a house's size, doors or where its windows are. Only the house *models* differ, so for more variety raise **House models** too, at one draw call each.

Recipes saved by earlier versions keep their village exactly as it was: no trades, plain facades, simple textures, only the style's usual fences, no dry stone walls, and the same furniture everywhere.

### Rich textures

![Simple on the left, rich on the right](docs/images/textures.jpg)

On unless you untick it (`--look simple`). Every material is painted by code as a colour and a height, which gives a normal map, darker joints and lighter edges, so stones, tiles, logs and thatch look carved. It adds no draw calls and no triangles. The atlas is 2048 px instead of 1024 and comes with a normal map of the same size; `--textures 1024` halves both.

The ground gets worn edges, clover and flowers, and up close blades of grass and pebbles. An engine needs a small shader for that last part: [docs/ground.md](docs/ground.md) has one for Godot.

### Your own materials

![The same village in its own logs, in brick and slate, and a town in ochre plaster on flagstones](docs/images/materials.jpg)

The **Materials** page on the right changes what covers walls, boards, stonework, both kinds of roof, timber, grass, earth, paving and city walls. Each keeps the style's look until you give it one of these:

- **A picture from your disk**: PNG, JPG, BMP or TGA, up to 8192 px. Set how many metres it covers, and tint it if you like. If it does not repeat, its edges are blended so that no seam shows. Its normal map comes from its brightness, which suits stone and wood better than printed patterns.
- **A generated pattern**: 18 of them, from bricks and flagstones to clapboards, slates and turf, each with its colours, size, depth, wear and a seed.

![The patterns](docs/images/patterns.jpg)

Nothing moves when materials change, and they add no draw calls. Log houses lose their crossed log ends once their walls are something else. A house of the style's bare stone or boards takes the wall material too; barns and chapels keep theirs, so change *Boards* and *Stone* for those.

The recipe names pictures relative to itself, so keep them together. An export copies them to `<name>_textures`. If a picture is missing, the style's look returns and the app says so.

From the command line, `texture` makes a pattern for use anywhere, as a colour picture and a normal map (green up):

```powershell
dotnet run -c Release --project src/BadVillages.Cli -- export --wall "bricks,color=#a05040,wear=0.7" --roof "D:\pictures\roof.jpg,metres=3" --out out
dotnet run -c Release --project src/BadVillages.Cli -- texture --material "fieldstone,size=1.5" --textures 2048 --out out
```

### Shapes, and drawing your own

![Drawing on the land](docs/images/draw.jpg)

A village is a *street*, a *crossroads*, a *ring* around a green, a *long green* with a pond, a *market* where streets meet at a square, a *shore*, a *gród*, a *port*, a *castle*, or a *fortress*, picked on the left. Tick **Stream** to run one past it, or **Sea** to put a coast beside it. **Edit village**, the yellow button above the view, lets you change any of them by hand:

- **Place** a house, barn, tavern, chapel, mill and so on: pick it and click where it goes. It looks at the nearest road by itself.
- **Select** a building to drag it, pull its round handle to turn it (or press R), copy it (C), see another look (N) or delete it (Del). A farmhouse takes its yard and barn along; a barn dragged on its own leaves them.
- **Draw** roads, paths, water, walls and castles, and drag their points.

With the first change everything is written down where it stands, so nothing moves unless you move it, and a new road brings no houses. **Add homes** puts up to eight more along the roads. **Empty land** clears the lot. **Automatic** hands the houses back to the app. Undo works for all of it. Castles, garrisons and rows of town houses belong to their drawn area and move with it.

Unsaved work is copied to `%LOCALAPPDATA%\BadVillages` a second after each change. If the app ever crashes, the next start brings it back.

- **Move**: drag a point to move it, a line to bend it, or a green or pond by its middle to move all of it. Del deletes.
- **Road, Track, Green, Pond, Stream, Square**: click point by point and press Enter, or hold the button and draw in one stroke. Roads and tracks snap to each other, so junctions meet, and streams snap to streams.
- **Coast**: a line from one side of the land to another. The sea fills the smaller part, and closing the line makes an island. There is one coast at a time, so a new one replaces the old.
- **Castle**: a courtyard with straight walls. The land rises under it, and a street comes up to its gate. There is one at a time.
- **Garrison**: an area for soldiers, with barracks, an armoury and a drill yard. Lead a road into it, and put a **City wall** around it.
- **Rows**: an area that fills with equal houses, wall to wall, on log-paved streets of its own. Lead a road up to it. Homes go there first, so raise *Homes* if the rest of the village empties.
- Right-drag and scroll still move the camera, and you can draw from any angle.

Houses line up along roads, starting near the largest green or the junction. Tracks stay empty. A chapel moves onto a green if there is room, and a road drawn through a pond crosses it on a dam. The drawing is saved in the recipe.

A stream flows from its higher end to its lower one and digs its own valley, so it can cross a hill. It can run into a pond or another stream, and one that ends where it starts is a moat. Roads get a bridge wherever they cross: timber in the Slavic style and for tracks, a stone arch for medieval streets. Where a bridge cannot work, for example where a road runs along the water, the road crosses on solid ground and the app says so. With a stream the mill is a watermill; if no bank suits it, you get the windmill.

### Houses of your own

![A house drawn room by room, under the view of it](docs/images/own-house.jpg)

Under **Edit village**, double-click a house to draw its rooms, or place an **Own house** to start a new one. A plan opens under the view:

- **Drag on empty paper** to draw a room. Drag a room or a wall to move it, and the front door to any outer wall. Rooms snap to each other.
- **Divide room** cuts one in two, **Add doorway** opens a wall between two, and the list says what a room is for.
- **Upper floor** goes on the largest part of the house if a stair fits there. **Next look** changes windows, chimney and details, and **Furniture** opens the Rooms page.

Walls, windows and roofs follow the drawing. Rooms that make a rectangle together share one roof; the rest become wings. If a drawing cannot be built, the page says why in red and the village keeps the last house that worked.

Only that one house changes. Copies share a plan until you change one of them. Rooms are rectangles, up to 16 of them, in a house up to 24 metres long. Only homes can be drawn so far, without verandas, and they never fall into ruin.

### By the sea

![A Viking, a Mediterranean and a Nordic fishing village, and an island](docs/images/sea.jpg)

The **Shore** shape is a fishing village: a street along a bay, a road inland, and between the street and the water a beach with piers, fishing huts, boats, nets hung up to dry, racks of split fish, crates and creels. Any other shape gets the same with **Sea** ticked, a town included. Sliders set how much land the sea takes, how wide the beach is, and how many piers, huts and boats there are.

The hills come down to the beach by themselves. Roads end where the sand begins, and a pier goes on from there if one runs straight to the water; otherwise it gets a track of its own. Streams flow into the sea. A city wall closes around the harbour side if there is room, with gates to the piers, and has gaps there if there is not; the app says so. Fishing huts can be entered like any other building. Look out for the dog.

### A port

![Quays of a medieval, a Mediterranean and a Viking port, and a port town from above](docs/images/port.jpg)

The **Port** shape is a harbour for trade: a stone quay along the water with cobbles behind it, cargo ships and smaller boats alongside, timber jetties, a crane with a treadwheel, the market right at the water, the tavern and warehouses along the front, and a stone mole that shelters it all, with a lighthouse at its end. Styles that build in timber get a fire on a wooden tower instead. Beside the quay the beach goes on, with its fishing huts. Sliders set the number of warehouses and cranes; **Lighthouse** switches the light and its mole off. Warehouses can be entered, upper floors included.

With **Edit village**, the **Quay** tool puts one along any coast, an island's too. It runs straight from corner to corner and takes the coast's place there. Warehouses need a road along it.

### A castle

![A Mediterranean castle, a castle town behind its wall, castles of brick, logs and fieldstone, and a great hall](docs/images/castle.jpg)

The **Castle** shape is a market town at the foot of a castle. The castle stands on a hill of its own: curtain walls with a tower at every corner and a gatehouse with the street running through it, and in the courtyard the keep, the house of the guards, a stable and a well. **Castle walls** builds all of it from fieldstone, dressed stone, brick, logs, or timber and earth; with the last two it is a stronghold from before there were stone ones. Sliders set the height of the hill and of the walls, and how many buttresses lean against them. Walls of logs get slanted props instead. With a **City wall** as well, the wall takes the castle in and ends at its towers. If both are of stone, the castle uses the town's.

The keep has three or four storeys: stores, a great hall with a long table and a high seat, chambers, and stairs all the way up to the battlements. Its rooms can be changed like those of any building.

With **Edit village**, the **Castle** tool puts one anywhere: straight walls from corner to corner. A street finds its way to the gate, unless you lead a road through the walls yourself. A stream that ends where it starts makes a moat.

### A fortress

![A fortress with its moat, the drill yard in front of the barracks, a citadel of brick, the gate, a barracks room and the armoury](docs/images/fortress.jpg)

The **Fortress** shape is a place for soldiers. A citadel with its keep stands inside a second, eight-sided wall with a moat around it, and one road leads over the bridge and through both gates. Between the walls are barracks, as many as the **Barracks** slider says, an armoury, a stable, a storehouse, the smithy, and a yard with straw men and archery targets. A few people live outside, along the road. As a hamlet it is a small fort, as a town a large one with a town beside it. Untick **Moat** for a dry one.

Barracks have two rows of beds, a fire to sit at and a rack for weapons. The armoury has spears and shields along its walls. Both can be entered and rearranged like any building.

**Machicolations** are battlements that stand out from the wall on brackets, open to the ground in between, with small turrets hanging on the walls. A fortress has them, and any castle or city wall of dressed stone or brick can.

### Ruins

![A ruined castle in the Highlands, what is left of a chapel, an ancient temple and a stepped pyramid](docs/images/ruins.jpg)

Any village, castle or city wall can fall into ruin, in every style. **Ruins** is the share of buildings and walls that nobody looks after, and **Decay** is how far gone they are: first holes in the roof with the rafters showing, then no roof and walls that have begun to fall, and last a few low walls, a chimney, and a tree in what was the best room. Every wall falls the way it was built: stone by stone, log by log, or washed out by the rain. Masonry breaks into single blocks along its edges, in the colour of its own wall, and ivy hangs from the top. In ruined churches of stone, doors and windows end in arches: pointed ones in the English, Highland and medieval styles, round ones in the others. Fences go, fields turn back to grass, and people take their carts and market stalls with them. **Ruins in** (`--ruinsin castle`) picks which part it is, so a ruined castle can look down on a living village.

Ruins only swap models. Plots, streets and ground stay those of the sound village, so the same seed gives the place before and after. Ruins are open and hollow: walk in through the door or over the wall. They have no separate interior.

**Ancient ruins** are something else: places much older than the village, on free land around it. There are a temple with half its columns standing, a round one with an altar, a circle of standing stones, a stepped pyramid with a shrine on top, and the abbey below. Tick the ones that may stand under **Ancient places** (`--ancientkinds abbey,temple`). The layout file lists where they are, under `ancients`.

    badvillages export --shape castle --ruins 0.75 --decay 0.55 --ruinsin castle --ancient 2 --style highland --seed 4 --out ruins

### A ruined abbey, and its pieces

![A ruined abbey, and five of the pieces it is made of](docs/images/abbey.jpg)

The abbey has lost its roof but not its great window. An arcade runs along one side, a broken bell tower stands on the other, and there are pillars, an altar and what is left of the floor in between. Every stone is modelled, with worn edges, and the ivy hangs from the top of the walls in single leaves. You can walk in under the arches.

The same stonework comes as 24 single pieces, to build ruins of your own in a game engine: arches, doorways, the window, walls, piers, columns, steps, paving, rubble and loose stones. Wall pieces are 4 m wide and 0.8 m thick (the window is 8 m by 0.95 m), and stand on y = 0 with their middle at the origin. They share the texture of the village they were exported with. In the app, tick **Pieces to build ruins with** in the export menu, or:

    badvillages kit --style highland --out ruin-kit

### A gród

![A gród from above, a street of logs between its rows of houses, the gate, and the landing on the lake](docs/images/grod.jpg)

The **Gród** shape is a stronghold in a lake, after Biskupin: rows of equal houses under long shared roofs, streets paved with logs, a street all around them, and a rampart of timber and earth with a gate to the land, a small one to the boats and slanted stakes against the waves. Farms, the chapel and the trades stay on the shore. A hamlet has 12 homes, a village 38 and a town 76.

Picking it moves the settings to what suits it, apart from those you have changed, and picking another shape moves them back. Any style, wall and modelling works. Its lines can be edited like those of any other shape.

**Paving** covers the streets of any village with earth, cobbles or logs (`--streets logs`). As usual, a town gets cobbles, rows of houses get logs and everything else earth.

### Going inside

Pick a house, barn, chapel, smithy, tavern, fishing hut, watermill or keep in the list above the view, then *Open*, *Ground floor*, *Upper floor* or *Indoors*. Rooms are planned per building: a hearth under its chimney or an open fire in the middle of a round hut, chambers and a pantry behind real partitions, a stair in two-storey houses, beds, tables, pews, millstones, kegs or an anvil. Every room and every piece of furniture can be reached on foot. Indoors, drag to look around and use WASD to walk; nothing stops you at the walls there.

![Hearths and furniture in Japan, the Wild West, a Slavic village and an oasis](docs/images/furniture.jpg)

**Every style furnishes its own way.** Futons, low tables and folding screens in Japan, box beds that close like a cupboard in the Highlands and the north, furs and a standing loom with the Vikings, cupboards and chests painted with flowers in Alpine and Slavic farms, rope beds, carved stools and a shared bowl on a mat in the savanna, brass trays and cushioned ledges in the oasis, four-posters in medieval houses, and iron beds, rocking chairs and, if there is a wall for it, a piano in the saloon. People cook on low clay ranges in Asia, the oasis and mud-brick houses, and on round iron stoves in the Wild West. Where a style's own piece does not fit, an ordinary one stands. Castles, workshops and chapels mostly have the same things everywhere.

Untick **Furniture of the style** (`--stylefurniture no`) and every style has the same common set. Rooms made by hand keep the pieces that are in them, and can use pieces of any style.

### Rooms by hand

![The floor plan of a tavern under the view of it](docs/images/floorplan.jpg)

The **Rooms** page puts a floor plan under the view. Start from the rooms the building planned by itself and change what you like:

- **Furniture**: pick a room, then click a piece to add it. Drag it, and it settles against walls. R turns, C copies, Del deletes, arrows nudge it by 5 cm.
- **Walls**: *Wall front to back* and *Wall side to side* cut a room in two. Drag the wall or its doorway, add more doorways, or delete it to join the rooms again. Doorways into wings and the stair can be dragged too.
- **Rooms**: say what each is for. *Furnish* fills it to match, differently every time; *Empty* clears it.

Rooms are always rectangles, a round hut is one room, and the hearth stays under its chimney. In a house you drew yourself, change the ground floor's walls in its own plan instead. Nothing stops you from putting a bed in front of the door: it is built that way and the page says what is in the way, or which room nobody can get into. Only what fits nowhere is left out.

All copies of a building share their rooms. A building with rooms made by hand also keeps its shape when you shuffle the village, so the rooms still fit; *Back to automatic* lets go of both. Another style or another kind of home can still change the building, and then the page lists what no longer fits. It is all saved in the recipe and goes into `<Model>_inside.glb`.

The command line does the same without a window:

```powershell
dotnet run -c Release --project src/BadVillages.Cli -- export --style medieval --shape ring --seed 7 --out out
dotnet run -c Release --project src/BadVillages.Cli -- help
```

Tests:

```powershell
dotnet test -c Release
```

## What you get

A 200 m square of hilly land (160 m for a hamlet, 240 m for a town) with roads that follow it, fenced plots, houses, barns, a smithy, a tavern, a chapel, a windmill on a hill or a watermill on a stream, a well, gardens, fields and clutter. Towns add a market square and paved streets.

An export writes, in metres and with +Y up:

- `<name>_LOD0.glb` to `_LOD2.glb`: the whole village at three levels of detail.
- With rich textures, `<name>_ground_earth.png`, `ground_grass_detail.png` and `ground_earth_detail.png`, for a ground that is sharp up close, and two more pictures where something is paved. See [docs/ground.md](docs/ground.md).
- `<name>.layout.json`: where every object stands, plus the roads, tracks, greens, squares, ponds, streams (points run downstream, with the height of the water) and bridges, the coast with the height of the sea, the piers, the city wall and the castle with their gates, towers and buttresses, the garrison, and each building's door, the spot in front of it and its outline.
- `<name>.village.json`: the recipe, to open again later.
- Optional single models, `<Model>_LOD0.glb` and so on. They share `<style>_atlas.png`, and with rich textures `<style>_atlas_normal.png`; **keep both beside them**. With materials of your own they are called `<name>_atlas.png` instead.
- Optional buildings to walk into, `<Model>_inside.glb` (`--interiors yes`), with the same atlas. See below. `--interiors slots` leaves the furniture out and keeps only its places.

There are two layouts. *Instanced* gives one node per object, with copies sharing a mesh. It is easy to edit and cheap where the engine batches copies (Godot's Forward+ does). *Merged* bakes everything into 50 m chunks: few draw calls anywhere, but nothing can move, not even the mill sails.

GLB has no standard way to say "swap this for that at 60 m", so setting up LOD switching is up to the engine.
In Godot, turn on mipmaps for the shared atlas if single models shimmer in the distance. The files hold no collision shapes. For ruins, a trimesh shape made from LOD 0 works: a person 1.7 m tall who can step up 50 cm gets through their doors and up the pyramid.

### Using the interiors

`HouseA_inside.glb` stands exactly where `HouseA` stands and looks the same from outside, but has real doors, windows and rooms. Keep the closed model in the distance and swap this one in when a player comes near: all copies of a house share one interior.

- `Storey0`, `Storey1` and `Roof` are separate nodes. Hide the upper ones to look in from above.
- Each door is a node with its origin on the hinge. Turn it around Y; `openBy` in its extras is how far it is open now.
- Furniture is separate too, and so is the fireplace, stove or forge, so it can be moved, replaced or picked up. `rooms` in the root's extras says what each room is and where.
- Every piece says in its extras what it is, how much room it has and where people sit or sleep, so a game can swap it for one of its own. Loose things outdoors have the same in the layout file: [docs/props.md](docs/props.md).
- One interior has about 1,500 to 6,000 triangles and 12 to 24 draw calls, a two-storey tavern up to about 8,500 and 35, a keep of four storeys about 14,000 and 23, all with one material.

## In your own world

![A village on the BadVeggies island](docs/images/island.jpg)

A village can be built on ground that already exists. From the command line:

```powershell
src/BadVillages.Cli/bin/Release/net10.0/badvillages.exe export --land hill.r32 --size 240 --models all --ground no --out exports/hill
```

`hill.r32` is a square of 32-bit float heights in metres, row by row from -Z to +Z, covering `--size` metres. Back come, besides the usual files:

- `<name>.heights.r32`: the same grid with streets and plots graded in. The borders are unchanged, so it drops back into place, and everything in the layout stands on exactly this ground.
- `<name>_ground.png`: roads, yards and fields to lay over your own grass; alpha says how much of it is gone.
- `<name>_clearing.png`: white where nothing wild should grow.

The [BadVeggies demo](https://github.com/badsadcode/BadVeggies/tree/main/demo) does this in Godot. The app itself still makes its own hills.

## What it costs

Seed 767765, default settings, one atlas material and one ground material (water adds a third, and one draw call):

| | Slavic | Medieval |
|---|---|---|
| Triangles, LOD0 / 1 / 2 | 71,447 / 39,422 / 15,113 | 68,504 / 34,500 / 12,105 |
| Draw calls, copies batched | 42 | 43 |
| Draw calls, merged layout | 17 | 17 |
| Draw calls with neither | 1,260 | 1,264 |

Shadows add their own draw calls. A house is about 320 to 1,400 triangles at LOD0, depending on its facade, a round hut about 290, and a tavern up to 1,750. A ruin is open on both sides, so it has more: usually 1,200 to 4,800, and up to 6,600 for a large tavern. A ruined church or keep of stone takes up to 10,000, and ruins of wonky houses up to 12,000. From 45 m it is about half of that, and from 120 m about a fifth. The pyramid has 12,000 and the temple 10,000. The abbey is the most expensive model of all, with 30,000 triangles up close, 9,000 from 55 m and 4,000 from 150 m. Its pieces have 26 to 2,300, and the window 6,000. A stream adds about 8,500 triangles at LOD0, mostly ground, since its banks need finer ground. A city wall adds about 12,000 to 40,000 around a town, and 5 or more draw calls. A sea with its harbour adds about 15,000, and about 20 draw calls. A port village is about 210,000 triangles and a port town 250,000, both in under 90 draw calls. A gród of 38 homes is about 150,000 triangles in 65 to 70 draw calls, and takes about 3 s to generate from a cold start where a village takes 1.7 s. A village takes about 0.3 to 0.4 s to generate once warm.

## Known limits

- Trees are simple stand-ins, meant to be replaced.
- The whole ground shares one 2048 px picture. The app sharpens it up close; in a game it is blurry at your feet until you add the shader from [docs/ground.md](docs/ground.md).
- Everything is equally rough: windows and iron do not shine.
- On ground of your own (`--land`), the ground picture has no close-up detail.
- Water only moves in the app. The exported water is a plain material. To make streams flow in a game, give it a moving texture or shader: V runs downstream, one unit every 4 m, and streams have U above 50 while ponds stay below. Turn `WaterWheel` and `WindmillSails` around their Z axis.
- A stream keeps one width all the way, and has no rapids or waterfalls.
- The sea ends at the border of the land; carry it on in your game with a plane at the `sea` level from the layout file. It has no waves or tide, and there is no coast on ground of your own (`--land`).
- By the sea there is less room beside the streets, so usually one to three of twelve homes do not fit.
- A gród lies on a headland, not on an island with a long bridge: there is only one coast at a time.
- On steep or crowded land not every home fits; the app says how many did.
- Ruins are not furnished, and rooms made by hand do not show in them. Wind pumps, lookouts, boats and quays do not decay, and neither does a gate over water.
- Windmills have no interior, lofts are closed off, and interiors have one level of detail. Fires and candles are models without light.
- No collision shapes are exported.

## Where things are

- `src/BadVillages.Core`: the generator and the exporter. Start at `Village.cs`; `Atlas.cs` and `RichAtlas.cs` paint the styles' materials, `Materials.cs`, `Patterns.cs` and `Picture.cs` are the ones people choose, `GroundPainter.cs` and `GroundDetail.cs` the ground; `Facade.cs` decides how houses differ and `FacadeMesher.cs` builds it; `Sketch.cs` is a village's shape and `Sketcher.cs` draws the ready-made ones; `Planner.cs` builds a village on it, `BuildingMesher.cs` builds the houses, and `InteriorPlanner.cs` and `InteriorMesher.cs` their insides; `InteriorDesign.cs`, `InteriorReading.cs` and `InteriorEditing.cs` are for rooms made by hand. Styles are data in `Styles/*.json`.
- `src/BadVillages.Rendering`: the OpenGL renderer shared by the app and the command line.
- `src/BadVillages.App`, `src/BadVillages.Cli`: the two front ends.
- [docs/props.md](docs/props.md): what the export says about furniture and other loose things, and how to replace them.
- [docs/growing.md](docs/growing.md): how interiors work, and how decay and new styles would fit.
