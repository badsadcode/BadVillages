# BadVillages

Makes small, game-ready villages from a recipe and a seed. The same recipe always gives the same village.

![The app](docs/images/app.jpg)

| | |
|---|---|
| ![Slavic](docs/images/slavic.jpg) | ![Medieval](docs/images/medieval.jpg) |
| ![Slavic street](docs/images/slavic-street.jpg) | ![Medieval yard](docs/images/medieval-yard.jpg) |
| ![Medieval ring](docs/images/ring.jpg) | ![A pond on a long green](docs/images/pond.jpg) |

## Run it

You need the .NET 10 SDK and a graphics card with OpenGL 3.3.

```powershell
dotnet run -c Release --project src/BadVillages.App
```

Every setting is a slider on the right; the lock beside it protects it from "Surprise me". The little maps on the left show what other seeds give.
Ctrl+Z / Ctrl+Y undo and redo, Ctrl+R shuffles the seed, Ctrl+S saves the recipe, Ctrl+E exports.

### Shapes, and drawing your own

![Drawing on the land](docs/images/draw.jpg)

A village is a *street*, a *crossroads*, a *ring* around a green, or a *long green* with a pond, picked on the left. **Draw on the land** puts the shape's lines on the ground, ready to change. The first change turns it into a *drawn* village; undo goes back.

- **Move**: drag a point to move it, a line to bend it, or a green or pond by its middle to move all of it. Del deletes.
- **Road, Track, Green, Pond**: click point by point and press Enter, or hold the button and draw in one stroke. Roads and tracks snap to each other, so junctions meet.
- Right-drag and scroll still move the camera, and you can draw from any angle.

Houses line up along roads, starting near the largest green or the junction. Tracks stay empty. A chapel moves onto a green if there is room, and a road drawn through a pond crosses it on a dam. The drawing is saved in the recipe.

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

A 200 m square of hilly land with roads that follow it, fenced plots, houses, barns, a chapel, a windmill on a hill, a well, gardens, fields and clutter, in a Slavic or a medieval European style.

An export writes, in metres and with +Y up:

- `<name>_LOD0.glb` to `_LOD2.glb`: the whole village at three levels of detail.
- `<name>.layout.json`: where every object stands, plus the roads, tracks, greens and ponds, and each building's door, the spot in front of it and its outline.
- `<name>.village.json`: the recipe, to open again later.
- Optional single models, `<Model>_LOD0.glb` and so on. They share one `<style>_atlas.png`; **keep it beside them**.

There are two layouts. *Instanced* gives one node per object, with copies sharing a mesh. It is easy to edit and cheap where the engine batches copies (Godot's Forward+ does). *Merged* bakes everything into 50 m chunks: few draw calls anywhere, but nothing can move, not even the mill sails.

GLB has no standard way to say "swap this for that at 60 m", so setting up LOD switching is up to the engine.
In Godot, turn on mipmaps for the shared atlas if single models shimmer in the distance.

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

Seed 767765, default settings, one atlas material and one ground material (ponds add a third, and one draw call):

| | Slavic | Medieval |
|---|---|---|
| Triangles, LOD0 / 1 / 2 | 74,294 / 42,479 / 16,539 | 69,566 / 35,531 / 12,945 |
| Draw calls, copies batched | 39 | 37 |
| Draw calls, merged layout | 17 | 17 |
| Draw calls with neither | 1,471 | 1,470 |

Shadows add their own draw calls. A house is about 320 to 900 triangles at LOD0. A village takes about 0.3 s to generate once warm.

## Known limits

- Trees are simple stand-ins, meant to be replaced.
- The whole ground shares one 2048 px picture, so it is blurry at your feet.
- Ponds are still water only; there are no streams or bridges yet.
- On steep or crowded land not every home fits; the app says how many did.
- Buildings are closed shells, with no interiors yet. No collision shapes are exported.

## Where things are

- `src/BadVillages.Core`: the generator and the exporter. Start at `Village.cs`; `Sketch.cs` is a village's shape and `Sketcher.cs` draws the ready-made ones; `Planner.cs` builds a village on it, `BuildingMesher.cs` builds the houses. Styles are data in `Styles/*.json`.
- `src/BadVillages.Rendering`: the OpenGL renderer shared by the app and the command line.
- `src/BadVillages.App`, `src/BadVillages.Cli`: the two front ends.
- [docs/growing.md](docs/growing.md): how interiors, decay and new styles would fit.
