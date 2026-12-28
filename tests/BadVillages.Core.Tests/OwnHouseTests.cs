using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

/// <summary>Houses that somebody designed room by room.</summary>
public class OwnHouseTests
{
    private static OwnRoom Room(float x0, float z0, float x1, float z1, RoomUse use = RoomUse.Chamber) => OwnRoom.Of(new Rect(x0, z0, x1, z1), use);

    /// <summary>What people would draw: some easy, some not.</summary>
    public static readonly (string Name, OwnRoom[] Rooms, int Blocks)[] Drawings =
    [
        ("one room", [Room(-3, -2.5f, 3, 2.5f, RoomUse.Living)], 1),
        ("tiny", [Room(0, 0, 2, 1.5f, RoomUse.Living)], 1),
        ("two rooms", [Room(-4, -2.5f, 1, 2.5f, RoomUse.Living), Room(1, -2.5f, 4, 2.5f)], 1),
        ("four in one", [Room(-5, -3, 0, 1, RoomUse.Living), Room(0, -3, 5, 0), Room(0, 0, 5, 3, RoomUse.Kitchen), Room(-5, 1, 0, 3, RoomUse.Pantry)], 1),
        ("L", [Room(-4, -2.5f, 4, 2.5f, RoomUse.Living), Room(-4, -6, 0, -2.5f)], 2),
        ("past the corner", [Room(-4, -2.5f, 4, 2.5f, RoomUse.Living), Room(4, -4, 7, 1, RoomUse.Kitchen)], 2),
        ("wider in front", [Room(-3, -2, 3, 2, RoomUse.Living), Room(-4, 2, 1, 5, RoomUse.Entrance)], 2),
        ("a chain", [Room(0, 0, 4, 4, RoomUse.Living), Room(4, 1, 8, 5, RoomUse.Kitchen), Room(8, 2, 11, 6), Room(9, 6, 11, 9, RoomUse.Pantry)], 4),
        ("pinwheel", [Room(0, 0, 4, 2, RoomUse.Living), Room(4, 0, 6, 4), Room(2, 4, 6, 6), Room(0, 2, 2, 6), Room(2, 2, 4, 4, RoomUse.Pantry)], 5),
        ("courtyard", [Room(-7, -7, 7, -3, RoomUse.Living), Room(-7, -3, -3, 3), Room(3, -3, 7, 3), Room(-7, 3, 7, 7, RoomUse.Hall)], 4),
        ("two side by side behind", [Room(-5, 0, 5, 5, RoomUse.Living), Room(-5, -3, -1, 0), Room(-1, -2, 3, 0, RoomUse.Pantry)], 3),
    ];

    public static TheoryData<string, string, bool> Everywhere()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (var style in BuildingStyle.All) foreach (var (name, _, _) in Drawings) foreach (bool upper in (bool[])[false, true]) data.Add(style.Id, name, upper);
        return data;
    }

    private static OwnHouse Drawn(string name, bool upper = false, string from = "HouseB") => new() { Name = "Own1", From = from, Rooms = Drawings.First(d => d.Name == name).Rooms, Upper = upper };
    private static VillageRecipe Village(OwnHouse house, string style = "alpine") => new()
    {
        Seed = 5, Style = style, Shape = VillageShape.Drawn, Sketch = new Sketch([new(SketchKind.Road, [new(-95, 0), new(95, 0)])]), HomeModels = 1, Trades = Trades.None, OwnHouses = new([house]),
        Placed = new([new Placement(0, PlotKind.Home, 0, -20, 0, 26, 26, [new YardBuilding("Own1", 0, 0, 0)])]),
    };

    [Fact]
    public void RoomsShareAsFewRoofsAsPossible()
    {
        foreach (var (name, rooms, blocks) in Drawings)
        {
            var layout = OwnLayout.Read(Drawn(name));
            Assert.True(layout.Problems.Count == 0, $"{name}: {string.Join(", ", layout.Problems)}");
            Assert.True(blocks == layout.Blocks.Count, $"{name}: {layout.Blocks.Count} blocks");
            Assert.Equal(Enumerable.Range(0, rooms.Length), layout.Blocks.SelectMany(b => b.Rooms).Order());
        }
    }

    [Theory]
    [MemberData(nameof(Everywhere))]
    public void EveryRoomIsThereAndCanBeReached(string style, string drawing, bool upper)
    {
        var house = Drawn(drawing, upper);
        var village = Planner.Plan(Village(house, style));
        var model = village.Catalog.Models[village.Buildings.Single().Model];
        var plan = model.Plan!;
        var layout = plan.Own!.Layout;
        foreach (var lod in model.Lods) Sound(lod.Mesh);
        // The meshes stand on the foundation, and eaves do not reach further than it says.
        var bounds = model.Lods[0].Mesh.Bounds;
        Assert.InRange(bounds.Max.X, plan.Half.X - 0.2f, plan.Half.X + 1.8f);
        Assert.InRange(bounds.Max.Z, plan.Half.Y - 0.2f, plan.Half.Y + 1.8f);

        var interior = Interior.Build(plan, village.Style, 7);
        foreach (var part in interior.Parts) Sound(part.Mesh);
        var door = Assert.Single(interior.Doors);
        // The front door looks towards +Z, and the leaf hangs in it.
        Assert.True(MathF.Abs(MathF.IEEERemainder(door.Yaw, MathF.Tau)) < 1e-3f);
        if (plan.Warp is null) Assert.True(Vector2.Distance(new(door.Hinge.X, door.Hinge.Z), new(plan.DoorX, plan.DoorZ - BuildingPlan.PlinthMargin)) < 0.7f, $"{door.Hinge} {plan.DoorX} {plan.DoorZ}");

        var rooms = interior.Plan.Rooms.Where(r => r.Storey == 0).ToList();
        Assert.Equal(house.Rooms.Count, rooms.Count);
        for (int i = 0; i < house.Rooms.Count; i++)
        {
            var c = Vector3.Transform(new Vector3(rooms[i].Area.Center.X, 0, rooms[i].Area.Center.Y), interior.ToBuilding);
            var drawn = layout.ToBuilding.Back(new(c.X, c.Z));
            var match = house.Rooms.Single(r => r.Area.Contains(drawn));
            Assert.Equal(match.Use, rooms[i].Use);
        }
        var reading = InteriorReading.Of(plan, OwnBuilder.Rooms(plan, 7, null), 7);
        Assert.True(reading.Problems.Count == 0, string.Join("; ", reading.Problems.Select(p => p.Text)));
        // Windows are where there is nothing in front of them.
        var boxes = BlockMesher.Boxes(plan.Hall);
        for (int k = 0; k < boxes.Count; k++)
            foreach (var o in boxes[k].Hall.Openings.Where(o => o.Storey == 0))
            {
                var at = Vector3.Transform(BuildingMesher.WallOf(o.Face, boxes[k].Hall.Width, boxes[k].Hall.Depth, 0).At(o.Along, 0, 0.3f), boxes[k].ToMain);
                Assert.DoesNotContain(boxes, b => b.Area.Contains(new Vector2(at.X, at.Z)));
            }
    }

    private static void Sound(MeshData mesh)
    {
        Assert.True(mesh.TriangleCount > 0);
        Assert.All(mesh.Vertices, v => Assert.True(float.IsFinite(v.Position.LengthSquared()) && MathF.Abs(v.Normal.Length() - 1) < 0.01f));
    }

    [Fact]
    public void WhatCannotBeBuiltSaysWhy()
    {
        string Why(params OwnRoom[] rooms) => string.Join(' ', OwnLayout.Read(new() { Name = "Own1", Rooms = rooms }).Problems.Select(p => $"{p.Text} [{p.Room}]"));
        Assert.Contains("no rooms", Why());
        Assert.Contains("narrower", Why(Room(0, 0, 1, 5)));
        Assert.Contains("span", Why(Room(0, 0, 9, 9)));
        Assert.Contains("on top of each other", Why(Room(0, 0, 4, 4), Room(3, 0, 6, 4)));
        Assert.Contains("does not touch the rest of the house: move it against another room [1]", Why(Room(0, 0, 4, 4), Room(6, 0, 9, 4)));
        Assert.Contains("at least 1.5", Why(Room(0, 0, 4, 4), Room(4, 3.5f, 7, 7)));
        var broken = Village(Drawn("L") with { Rooms = [Room(0, 0, 1, 1)] });
        Assert.Throws<FormatException>(() => VillageRecipe.FromJson(broken.ToJson()));
        Assert.Throws<FormatException>(() => VillageRecipe.FromJson((Village(Drawn("L")) with { OwnHouses = default }).ToJson()));
    }

    [Fact]
    public void TheDoorGoesIntoAnyOuterWall()
    {
        foreach (var (spot, out_) in ((OwnSpot, Vector2)[])[(new(-2, 2.5f), new(0, 1)), (new(-4, 0), new(-1, 0)), (new(-2, -6), new(0, -1)), (new(4, 1), new(1, 0)), (new(0, -4), new(1, 0))])
        {
            var house = Drawn("L") with { Door = spot };
            var layout = OwnLayout.Read(house);
            Assert.Equal(out_, layout.DoorOut);
            Assert.True(Vector2.Distance(layout.Door, spot.At) < 0.6f);
            var village = Planner.Plan(Village(house));
            var b = village.Buildings.Single();
            // Outside, in front of the door, is where the house says it is.
            var outside = b.Plan.Own!.Layout.ToBuilding.At(layout.Door + layout.DoorOut * BuildingPlan.PlinthMargin);
            Assert.True(Vector2.Distance(outside, new(b.Plan.DoorX, b.Plan.DoorZ)) < 0.01f);
        }
    }

    [Fact]
    public void DoorwaysAreWhereSomebodyWantsThem()
    {
        var house = Drawn("four in one");
        Assert.All(OwnLayout.Read(house).Doorways, d => Assert.False(d.Chosen));
        Assert.Equal(3, OwnLayout.Read(house).Doorways.Count);
        var asked = OwnLayout.Read(house with { Doorways = [new(0, -1), new(2, 0)] }).Doorways;
        Assert.Equal(2, asked.Count(d => d.Chosen));
        Assert.Equal(3, asked.Count);
        Assert.Contains(asked, d => Vector2.Distance(d.At, new(0, -1)) < 0.01f);
    }

    [Fact]
    public void AHouseStaysInItsPlaceWhenItsPlanChanges()
    {
        var house = Drawn("L");
        var before = OwnLayout.Read(house);
        var yard = new YardBuilding("Own1", 2, -3, 30);
        Vector2 OnLand(YardBuilding b, OwnLayout l, Vector2 drawn) => new Obb(new(b.X, b.Z), Vector2.One, b.Turn * MathF.PI / 180) is var o && l.ToBuilding.At(drawn) is var p ? o.ToWorld(p.X, p.Y) : default;
        foreach (var changed in (OwnHouse[])[house with { Door = new(-4, 0) }, house with { Rooms = [.. house.Rooms, Room(4, 0, 7, 2)] }, house with { Door = new(-2, -6), Rooms = [.. house.Rooms, Room(4, 0, 7, 2)] }])
        {
            var after = OwnLayout.Read(changed);
            var moved = OwnLayout.Moved(yard, before.ToBuilding, after, "Own1");
            foreach (var p in (Vector2[])[new(0, 0), new(4, 2.5f), new(-4, -6)]) Assert.True(Vector2.Distance(OnLand(yard, before, p), OnLand(moved, after, p)) < 0.01f);
        }
    }

    [Fact]
    public void HomesCanBeTurnedIntoDrawings()
    {
        foreach (var style in BuildingStyle.All)
        {
            var recipe = new VillageRecipe { Seed = 3, Style = style.Id, HomeModels = 8, Settlement = Settlement.Village };
            var catalog = Planner.Plan(recipe).Catalog;
            foreach (var name in Enumerable.Range(0, 8).SelectMany(i => new[] { "House" + (char)('A' + i), "Townhouse" + (char)('A' + i) }))
            {
                var plan = catalog.Blueprint(name);
                var inside = InteriorPlanner.Plan(plan, 9);
                var house = OwnHouse.Of(inside, "Own1", name);
                var layout = OwnLayout.Read(house);
                Assert.True(layout.Problems.Count == 0, $"{style.Id} {name}: {string.Join(", ", layout.Problems)}");
                Assert.True(house.Rooms.Count >= inside.Rooms.Count(r => r.Storey == 0) - 1, $"{style.Id} {name} lost rooms");
                Assert.Equal(new Vector2(0, 1), layout.DoorOut);
                // Own houses have no veranda, and their walls are on the grid.
                Assert.True(Vector2.Distance(layout.Half, plan.Half - new Vector2(0, plan.Hall.Veranda / 2)) < 0.7f, $"{style.Id} {name}: {plan.Half} became {layout.Half}");
                var own = catalog.Own(house);
                Assert.True(own.Hall.Storeys == plan.Hall.Storeys || plan.Hall.Storeys > 1, name);
            }
        }
    }

    [Fact]
    public void RoomsKeepTheirFurnitureWhenTheHouseGrows()
    {
        var house = Drawn("L");
        var recipe = Village(house);
        var catalog = Planner.Plan(recipe).Catalog;
        BuildingPlan before = catalog.Own(house), after = catalog.Own(house with { Door = new(-4, 0), Rooms = [.. house.Rooms, Room(4, -1, 7, 2.5f, RoomUse.Kitchen)] });
        var mine = OwnBuilder.Rooms(before, 3, null);
        var fitted = OwnBuilder.Refit(mine, before, after, 3, null);
        Vector2 Drawn_(BuildingPlan p, PieceDesign f) => p.Own!.Layout.ToBuilding.Back(new Pose(p.HallTurn, p.Shift).At(new Vector2(f.X, f.Z)));
        int same = mine.Furniture.Count(f => fitted.Furniture.Any(g => g.Model == f.Model && Vector2.Distance(Drawn_(before, f), Drawn_(after, g)) < 0.01f));
        Assert.True(same >= mine.Furniture.Count * 0.6f, $"{same} of {mine.Furniture.Count}");
        var reading = InteriorReading.Of(after, fitted, 3);
        Assert.DoesNotContain(reading.Problems, p => p.Text.StartsWith("No way") || p.Text.StartsWith("Nobody gets past"));
        Assert.Contains(reading.Pieces, p => p is not null && reading.Plan.Rooms.Single(r => r.Use == RoomUse.Kitchen).Area.Contains(p.At));
    }

    [Fact]
    public void RecipesKeepOwnHouses()
    {
        var recipe = Village(Drawn("a chain") with { Door = new(2, 4), Doorways = [new(4, 3)], Upper = true });
        Assert.Equal(recipe, VillageRecipe.FromJson(recipe.ToJson()));
        Assert.DoesNotContain("ownHouses", new VillageRecipe().ToJson());
        Assert.Equal("Own2", recipe.OwnHouses.NextName());
    }

    [Fact]
    public void AnyHomeOfAVillageCanGetItsOwnRooms()
    {
        var recipe = new VillageRecipe { Seed = 4, Settlement = Settlement.Hamlet };
        var village = BadVillages.Core.Village.Generate(recipe);
        var yards = Placements.Of(village.Plan);
        int done = 0;
        foreach (var yard in yards.All.Where(y => y.Kind is PlotKind.Home or PlotKind.Farm))
        {
            var drawing = village.Drawing(recipe, yard.Buildings[0].Model)!;
            // Another room behind the house.
            var larger = drawing with { Rooms = [.. drawing.Rooms, Room(drawing.Rooms[0].Area.MinX, drawing.Rooms[0].Area.MinZ - 3, drawing.Rooms[0].Area.MinX + 3, drawing.Rooms[0].Area.MinZ)] };
            var (changed, problem) = village.WithOwn(recipe, yard.Id, 0, larger);
            if (changed is null) { Assert.NotNull(problem); continue; }
            done++;
            Assert.Equal(changed, VillageRecipe.FromJson(changed.ToJson()));
            var name = Assert.Single(changed.OwnHouses.All).Name;
            var place = changed.Placed!.Of(yard.Id)!;
            Assert.Equal(name, place.Buildings[0].Model);
            // Nobody else has moved, and the house is where it was unless something was in its way.
            Assert.All(yards.All.Where(y => y.Id != yard.Id), y => Assert.Equal(y, changed.Placed.Of(y.Id)));
            Assert.True(Vector2.Distance(place.Anchor, yard.Anchor) < 12);
            var after = Planner.Plan(changed);
            Assert.Contains(after.Buildings, b => b.Plan.Name == name && b.Plot == yard.Id);
            Assert.Empty(after.Notes.Except(village.Plan.Notes));
        }
        Assert.True(done >= 2);
    }

    [Fact]
    public void ChangingOneCopyLeavesTheOtherAlone()
    {
        var first = Village(Drawn("two rooms"));
        var recipe = first with { Placed = first.Placed!.With(new Placement(1, PlotKind.Home, 40, -20, 0, 26, 26, [new YardBuilding("Own1", 0, 0, 0)])) };
        var village = BadVillages.Core.Village.Generate(recipe);
        var (changed, _) = village.WithOwn(recipe, 1, 0, recipe.OwnHouses.All[0] with { Rooms = [Room(-4, -2.5f, 1, 2.5f, RoomUse.Living)] });
        Assert.Equal(["Own1", "Own2"], changed!.OwnHouses.All.Select(h => h.Name));
        Assert.Equal(("Own1", "Own2"), (changed.Placed!.Of(0)!.Buildings[0].Model, changed.Placed.Of(1)!.Buildings[0].Model));
        Assert.Equal(2, changed.OwnHouses.Of("Own1")!.Rooms.Count);
        // Without the copy, its plan goes too as soon as somebody changes the other.
        var (alone, _) = village.WithOwn(changed with { Placed = changed.Placed.Without(1) }, 0, 0, OwnEditing.NextLook(changed.OwnHouses.Of("Own1")!));
        Assert.Equal("HouseC", Assert.Single(alone!.OwnHouses.All).From);
        var (none, why) = village.WithOwn(recipe, 1, 0, recipe.OwnHouses.All[0] with { Rooms = [] });
        Assert.Null(none);
        Assert.Contains("no rooms", why);
    }
}
