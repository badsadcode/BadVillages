# Loose things, and how to replace them

Furniture, fires, barrels, carts and so on are exported so that a game can put something better in their place, from any source. Whatever it does not replace keeps the piece that comes with the village.

## Where to find them

- **Indoors:** `<Model>_inside.glb` has one node per piece, such as `Barrel_2`, under the storey it stands on. What it is stands in the node's glTF extras, under `prop`.
- **Outdoors:** `<name>.layout.json` lists every model with all its places. Models that are loose things have the same `prop` there, once per model. The village's own GLB files say nothing about it.

With `--interiors slots` (in the app: *Without furniture, only its places*) the interiors keep these nodes but leave their meshes out, so a game does not load what it replaces anyway. The root then has `"slots": true` in its extras. A game that only has some of the types should take the full interior and remove the mesh from those nodes instead.

## The format

```json
"prop": {
  "type": "forge",
  "size": [1.24, 2.9932, 1.04],
  "mount": "floor",
  "tags": ["stone", "smith", "medieval"],
  "seed": 73363110,
  "use": [{ "kind": "fire", "at": [0, 0.93, 0.052], "facing": [0, 0, 1] }],
  "connect": [{ "kind": "chimney", "at": [0, 2.9932, -0.05], "size": [0.72, 0.72] }]
}
```

The origin is on the floor in the middle, the front is at +Z, the back at -Z, up is +Y. Everything is in metres in the node's own space. Nodes have a position and a turn, never a scale.

| Field | Meaning |
| --- | --- |
| `type` | What it is, in snake_case. Never a style or a model. |
| `size` | Width, height and depth it may fill, along the node's X, Y and Z. Indoors, width and depth are the floor the planner kept free, so anything that stays inside leaves doors and paths open. |
| `mount` | Always `floor` here. The convention also knows `wall`, `ceiling` and `surface`. |
| `tags` | What it is made of or for, then the village's style. Indoors the room follows (`living`, `kitchen`, `hall`...), outdoors `outdoor`. Fires have no room. |
| `seed` | Only indoors. A whole number from 0 to 2147483647 that is the same in every export of a recipe, and different for every piece in a building. All copies of a house share one interior, so mix in which house it is if they should differ. |
| `use` | Only where there is something to do; see below. |
| `connect` | Only for fires under a chimney; see below. |

`use` has these kinds. A replacement may move them: they describe the piece that comes with the village.

| Kind | `at` | `facing` |
| --- | --- | --- |
| `sit` | On the seat, one entry per person | Where the sitter looks |
| `sleep` | On the mattress, in the middle | Where the feet point |
| `open` | At the lid or door of a container | The side people come from |
| `fire` | In the flames. Every fire is a light too | Into the room. Not there for a fire that is open all around |
| `light` | At a candle's flame or a lantern's window | |

Outdoors, objects may stand on a slope or be a little larger or smaller than their model. That is in the last numbers of `at` in the layout, and `size` is before it. What is below the ground does not count towards the height, but the models do reach down there, so that no gap shows on a slope.

## Fires

A `fireplace`, `stove`, `forge` or `fire_pit` is the node `Hearth_1` under `Storey0`. Taking it away leaves no hole: the walls, floor and ceiling behind it are whole.

Those with a chimney say in `connect` where it goes on: `at` is the middle of its lower end, `size` its width and depth. In a house that is at the ceiling, and nothing can be seen of it from below. In a smithy with an open roof the stack hangs in the air there until something reaches it, so a replacement has to end at that height with something at least as wide.

A `wall_fireplace`, in keeps, has no `connect`. Its smoke goes up inside the wall, and its hood just ends below the ceiling.

## What is not a prop

- Stairs, chimneys above the ground floor, inner walls, doors and windows, the hoist of a warehouse.
- Fences, gates over the street, steps, bridges, piers, cranes, the lighthouse and everything of city walls and castles. They are made to measure.
- Trees, bushes and rows of vegetables, boats and ships, the dogs in a port.
- Dishes, jugs, candles, bread and tools that lie on a piece. They are part of its mesh and go with it.

## All types

**Indoors:** `altar`, `anvil`, `bar_counter`, `barrel`, `baskets`, `bed`, `bellows`, `bench`, `bucket`, `candle_stand`, `chest`, `clay_jars`, `cradle`, `crate`, `cupboard`, `cushion`, `drawer_chest`, `floor_mat`, `folding_screen`, `font`, `grain_bin`, `grindstone`, `hay_pile`, `ladder`, `long_table_set`, `loom`, `manger`, `millworks`, `net_pile`, `offering_table`, `pew`, `piano`, `quern`, `rocking_chair`, `sacks`, `shelf`, `smith_rack`, `spinning_wheel`, `stool`, `table`, `table_set`, `throne`, `tool_rack`, `wall_fireplace`, `washstand`, `water_trough`, `weapon_rack`, `workbench`.

**Fires:** `fire_pit`, `fireplace`, `forge`, `stove`.

**Outdoors:** `anchor`, `anvil`, `archery_target`, `awning`, `barrel`, `barrel_stack`, `beehives`, `bench`, `cart`, `clay_jars`, `crate_stack`, `drying_rack`, `fish_crates`, `fish_rack`, `granary`, `grave_marker`, `haystack`, `hitching_rail`, `lobster_pots`, `market_stall`, `mortar`, `net_pile`, `net_rack`, `rubble`, `rune_stone`, `sack_stack`, `shrine`, `stone_lantern`, `table_set`, `timber_stack`, `training_dummy`, `wagon_wheel`, `water_tower`, `water_trough`, `well`, `woodpile`.

Several pieces can have one type, and `tags` say how they differ:

| Type | Tags besides materials |
| --- | --- |
| `bed` | `futon`, `box_bed`, `canopy`, `quilt`, `fur`, `low` (nothing above the mattress), `tall` (about 2 m; it stands clear of windows). A `box_bed` lies along the wall, so its sleeper's feet point along X. |
| `table_set` | `low` for people who sit on the floor or on cushions, `chairs` for chairs in place of benches |
| `bench` | `high_back`, `low` |
| `stool` | `carved`, `low` |
| `chest`, `cupboard` | `painted` |
| `stove` | `plaster` for a tall tiled or plastered one, `clay` and `low` for a range with pots on it, `iron` for a round one with a pipe |

A new piece needs a row in `src/BadVillages.Core/Props.cs`; a test finds the ones without.
