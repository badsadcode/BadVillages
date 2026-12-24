using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public class InteriorDesignTests
{
    public static IEnumerable<object[]> Looks() => from style in BuildingStyle.All from scale in new[] { 0.8f, 1, 1.25f } select new object[] { style.Id, scale };

    private static IEnumerable<(BuildingPlan Plan, ulong Seed)> Buildings(string style, float scale, int seeds)
    {
        for (ulong seed = 1; seed <= (ulong)seeds; seed++)
        {
            var recipe = new VillageRecipe { Style = style, Seed = seed, BuildingScale = scale, HomeModels = 8, Settlement = seed % 3 == 0 ? Settlement.Town : Settlement.Village };
            foreach (var m in new Catalog(recipe, BuildingStyle.Find(style)).Models) if (m.Plan is { } p && InteriorPlan.Fits(p)) yield return (p, seed);
        }
    }

    private static InteriorReading Read(BuildingPlan plan, ulong seed) => InteriorReading.Of(plan, InteriorDesign.Of(InteriorPlanner.Plan(plan, seed)), seed);

    private static InteriorReading House(Func<BuildingPlan, bool>? which = null)
    {
        var (plan, seed) = Buildings("slavic", 1, 12).First(b => b.Plan.Kind == BuildingKind.House && (which ?? (p => p.Hall.Storeys == 1 && p.Hall.Wings.Count == 0))(b.Plan));
        return Read(plan, seed);
    }

    /// <summary>Somebody who starts to change a room by hand must not see it change before they do anything.</summary>
    [Theory, MemberData(nameof(Looks))]
    public void AnAutomaticRoomStaysTheSameAsADesign(string style, float scale)
    {
        foreach (var (building, seed) in Buildings(style, scale, 9))
        {
            var plan = InteriorPlanner.Plan(building, seed);
            var read = InteriorReading.Of(building, InteriorDesign.Of(plan), seed);
            string name = $"{building.Name}, seed {seed}";
            Assert.True(read.Problems.Count == 0, $"{name}: {string.Join("; ", read.Problems.Select(p => p.Text))}");
            Assert.Equal(plan.Door, read.Plan.Door);
            Assert.Equal(plan.Hearth, read.Plan.Hearth);
            Assert.Equal(plan.Passages, read.Plan.Passages);
            Assert.True(plan.Stair is null == read.Plan.Stair is null, name);
            if (plan.Stair is { } s) Assert.True(Same(s.Area, read.Plan.Stair!.Area) && s.Up == read.Plan.Stair.Up, $"{name}: the stair moved");
            Assert.Equal(plan.Rooms.Count, read.Plan.Rooms.Count);
            foreach (var room in plan.Rooms) Assert.Contains(read.Plan.Rooms, r => r.Use == room.Use && r.Storey == room.Storey && Same(r.Area, room.Area));
            Assert.Equal(plan.Partitions.Count, read.Plan.Partitions.Count);
            foreach (var (a, b) in plan.Partitions.Zip(read.Plan.Partitions)) { Assert.Equal((a.At, a.AlongZ, a.Storey), (b.At, b.AlongZ, b.Storey)); Assert.Equal(a.Doorways, b.Doorways); }
            Assert.Equal(plan.Furnishings.Select(f => (f.Model, f.Storey, f.At, f.Yaw)), read.Plan.Furnishings.Select(f => (f.Model, f.Storey, f.At, f.Yaw)));
        }
    }

    private static bool Same(Rect a, Rect b) => a.Grow(0.002f).Contains(b) && b.Grow(0.002f).Contains(a);

    /// <summary>A thousand careless clicks. Whatever comes out has to be a building.</summary>
    [Theory, MemberData(nameof(Looks))]
    public void NothingSomebodyDoesBreaksARoom(string style, float scale)
    {
        var rng = new Rng(Rng.Key(77, (int)(scale * 100)));
        foreach (var (building, seed) in Buildings(style, scale, 2))
        {
            var r = Read(building, seed);
            for (int step = 0; step < 15; step++)
            {
                var room = r.Plan.Rooms[rng.Index(r.Plan.Rooms.Count)];
                int piece = rng.Index(Math.Max(1, r.Design.Furniture.Count)), wall = rng.Index(Math.Max(1, r.Design.Walls.Count));
                bool pieces = r.Design.Furniture.Count > 0, walls = r.Design.Walls.Count > 0;
                Vector2 anywhere = new(rng.Signed() * 9, rng.Signed() * 7);
                var next = rng.Index(13) switch
                {
                    0 or 1 when pieces => r.MovePiece(piece, anywhere),
                    2 when pieces => r.TurnPiece(piece),
                    3 when pieces => r.DeletePiece(piece),
                    4 => r.AddPiece(room, Furniture.All[rng.Index(Furniture.All.Count)].Name),
                    5 or 6 => r.AddWall(room, rng.Chance(0.5f)),
                    7 when walls => r.MoveWall(wall, anywhere.X),
                    8 when walls => r.DeleteWall(wall),
                    9 when walls => r.AddDoorway(wall),
                    10 when walls && r.Design.Walls[wall].Doorways.Count > 0 => rng.Chance(0.5f) ? r.MoveDoorway(wall, 0, anywhere.Y) : r.DeleteDoorway(wall, 0),
                    11 => rng.Chance(0.5f) ? r.MoveStair(anywhere.X) : r.TurnStair(),
                    12 => r.Furnish(room, (ulong)step),
                    _ => null,
                };
                if (next is null) continue;
                r = r.With(next);
                Assert.All(r.Walls, Assert.NotNull);
                foreach (var f in r.Plan.Furnishings) Assert.Contains(r.Plan.Rooms, x => x.Storey == f.Storey && x.Area.Grow(0.002f).Contains(f.Area));
                foreach (var a in r.Plan.Rooms)
                {
                    Assert.True(a.Area.Width >= InteriorReading.LeastRoom - 0.01f && a.Area.Depth >= InteriorReading.LeastRoom - 0.01f, $"{building.Name}: a sliver of a room");
                    Assert.DoesNotContain(r.Plan.Rooms, b => a != b && a.Storey == b.Storey && a.Area.Overlaps(b.Area));
                }
                // Reading it again changes nothing.
                Assert.Equal(r.Plan.Furnishings, InteriorReading.Of(building, r.Design, 5).Plan.Furnishings);
            }
            var built = Interior.Build(building, BuildingStyle.Find(style), seed, r.Design);
            Assert.All(built.Parts, p => Assert.All(p.Mesh.Vertices, v => Assert.True(float.IsFinite(v.Position.LengthSquared()))));
        }
    }

    [Fact]
    public void FurnitureCanBeMovedTurnedAndRemoved()
    {
        var r = House();
        var room = r.Plan.Rooms[0];
        r = r.With(r.Empty(room));
        Assert.DoesNotContain(r.Plan.Furnishings, f => room.Area.Contains(f.At));
        r = r.With(r.AddPiece(room, "Chest"));
        int chest = r.Pieces.Count - 1;
        Assert.Empty(r.Problems);

        // Pushed far out through the back wall it stands against it, and stays there when it turns.
        r = r.With(r.MovePiece(chest, new(room.Area.Center.X, room.Area.MinZ - 1)));
        Assert.Equal(room.Area.MinZ + 0.03f, r.Pieces[chest]!.Area.MinZ, 3);
        float width = r.Pieces[chest]!.Area.Width;
        r = r.With(r.TurnPiece(chest));
        Assert.True(room.Area.Contains(r.Pieces[chest]!.Area));
        Assert.Equal(1.56f, width + r.Pieces[chest]!.Area.Width, 2);
        Assert.Equal(room.Area.MinZ + 0.03f, r.Pieces[chest]!.Area.MinZ, 3);

        r = r.With(r.MovePiece(chest, r.Plan.Door));
        Assert.Contains(r.Problems, p => p.Piece == chest && p.Text.Contains("front door"));
        r = r.With(r.DeletePiece(chest));
        Assert.Empty(r.Problems);
    }

    [Fact]
    public void AWallCutsARoomInTwoAndGoesAgain()
    {
        var r = House();
        for (int i = r.Design.Walls.Count; i-- > 0;) r = r.With(r.DeleteWall(i));
        var hall = Assert.Single(r.Plan.Rooms);
        r = r.With(r.Empty(hall));
        r = r.With(r.AddWall(hall, true)!);
        Assert.Equal(2, r.Plan.Rooms.Count);
        Assert.Single(r.Walls[0]!.Doorways);
        Assert.Empty(r.Problems);
        Assert.True(r.Plan.Rooms.Count(x => x.Use == RoomUse.Living) == 1, string.Join("; ", r.Plan.Rooms) + " from " + hall);

        // A wall in one of the two stays there while the first one is pushed about.
        var chamber = r.Plan.Rooms.Single(x => x.Use == RoomUse.Chamber);
        bool left = chamber.Area.Center.X < r.Walls[0]!.At;
        r = r.With(r.AddWall(chamber, false)!);
        foreach (float to in new[] { -20f, 20, 0 })
        {
            r = r.With(r.MoveWall(0, to));
            Assert.Equal(3, r.Plan.Rooms.Count);
            Assert.Equal(left, r.Walls[1]!.To < r.Walls[0]!.At);
            Assert.Equal(RoomUse.Living, r.Plan.Rooms.Single(x => x.Area.Center.X > r.Walls[0]!.At == left).Use);
        }
        r = r.With(r.DeleteDoorway(0, 0));
        Assert.Contains(r.Problems, p => p.Text.StartsWith("No way into"));
        r = r.With(r.DeleteWall(1));
        r = r.With(r.DeleteWall(0));
        Assert.Single(r.Plan.Rooms);
    }

    [Fact]
    public void AFireplaceLeansAgainstTheWallBehindIt()
    {
        var r = House(p => p.Hall is { Storeys: 1, Wings.Count: 0, ChimneyX: not null });
        for (int i = r.Design.Walls.Count; i-- > 0;) r = r.With(r.DeleteWall(i));
        float chimney = r.Plan.Hall.ChimneyX!.Value;
        r = r.With(r.Design with { Walls = [new(0, true, chimney - 0.6f, 0, [])] });
        Assert.Equal(chimney - 0.54f, r.Plan.Hearth!.Area.MinX, 3);
        r = r.With(r.MoveWall(0, chimney - 0.1f));
        Assert.Contains(r.Problems, p => p.Text.Contains("chimney"));
    }

    [Fact]
    public void DesignsTravelInTheRecipeAndChangeNothingOutside()
    {
        var recipe = new VillageRecipe { Seed = 4, Homes = 4, Size = 160 };
        var village = Village.Generate(recipe, 64);
        int model = village.Models.ToList().FindIndex(m => m.Name == "HouseA");
        var r = village.RoomsOf(model)!;
        var design = r.With(r.AddPiece(r.Plan.Rooms[0], "SpinningWheel")).Design;
        var changed = (recipe with { Interiors = default(InteriorDesigns).With(design) }).Checked();
        Assert.DoesNotContain("interiors", recipe.ToJson());
        Assert.Equal(changed, VillageRecipe.FromJson(changed.ToJson()));
        Assert.NotEqual(changed, recipe);

        Assert.True(village.SameOutside(changed));
        Assert.False(village.SameOutside(changed with { Seed = 5 }));
        var quick = village.WithRooms(changed);
        var fresh = Village.Generate(changed, 64);
        Assert.Equal(design.Furniture.Count, quick.InteriorOf(model)!.Plan.Furnishings.Count);
        Assert.Equal(fresh.InteriorOf(model)!.Plan.Furnishings, quick.InteriorOf(model)!.Plan.Furnishings);
        Assert.Equal(village.Instances, fresh.Instances);
        Assert.Equal(village.Models[model].Lods[0].Mesh.Vertices, fresh.Models[model].Lods[0].Mesh.Vertices);
        Assert.Equal(design, quick.RoomsOf(model)!.Design);
    }

    [Fact]
    public void ABuildingWithRoomsMadeByHandStaysWhenTheVillageIsShuffled()
    {
        var recipe = new VillageRecipe { Seed = 4, Homes = 4, Size = 160 };
        var village = Village.Generate(recipe, 64);
        int Named(Village v, string name) => v.Models.ToList().FindIndex(m => m.Name == name);
        var design = village.RoomsOf(Named(village, "HouseA"))!.Design;
        var byHand = recipe with { Interiors = default(InteriorDesigns).With(design) };
        var shuffled = Village.Generate(byHand with { Seed = 5 }, 64);
        MeshData Outside(Village v, string name) => v.Models[Named(v, name)].Lods[0].Mesh;
        Assert.Equal(Outside(village, "HouseA").Vertices, Outside(shuffled, "HouseA").Vertices);
        Assert.NotEqual(Outside(village, "HouseB").Vertices, Outside(shuffled, "HouseB").Vertices);
        Assert.Equal(village.InteriorOf(Named(village, "HouseA"))!.Plan.Furnishings, shuffled.InteriorOf(Named(shuffled, "HouseA"))!.Plan.Furnishings);
        Assert.Empty(shuffled.RoomsOf(Named(shuffled, "HouseA"))!.Problems);
        // Taking the rooms away changes the house itself, so the village has to be made again.
        Assert.False(shuffled.SameOutside(byHand with { Seed = 5, Interiors = default }));
    }

    [Fact]
    public void WhatDoesNotFitAnyMoreIsReported()
    {
        var r = House();
        var far = r.Design with { Walls = [.. r.Design.Walls, new(0, true, 40, 0, [])], Furniture = [.. r.Design.Furniture, new("Bed", 0, 40, 0, 0), new("Bed", 1, 0, 0, 0)] };
        var read = r.With(far);
        Assert.Null(read.Walls[^1]);
        Assert.Null(read.Pieces[^1]);
        Assert.Null(read.Pieces[^2]);
        Assert.Equal(3, read.Problems.Count);
        var village = Village.Generate(new VillageRecipe { Homes = 4, Size = 160, Interiors = new([new InteriorDesign { Building = "HouseA", Furniture = [new("Bed", 0, 40, 0, 0)] }, new InteriorDesign { Building = "Castle" }]) }, 64);
        Assert.Contains(village.Notes, n => n.StartsWith("Inside HouseA: no room here for the bed"));
        Assert.Contains(village.Notes, n => n.Contains("no Castle"));
    }

    [Fact]
    public void NonsenseIsRejected()
    {
        void Rejects(params InteriorDesign[] all) => Assert.Throws<FormatException>(() => new VillageRecipe { Interiors = new(all) }.Checked());
        Rejects(new InteriorDesign { Building = "HouseA", Furniture = [new("Throne", 0, 0, 0, 0)] });
        Rejects(new InteriorDesign { Building = "HouseA", Furniture = [new(null!, 0, 0, 0, 0)] });
        Rejects(new InteriorDesign { Building = "HouseA", Furniture = [new("Bed", 0, float.NaN, 0, 0)] });
        Rejects(new InteriorDesign { Building = "HouseA", Walls = [new(0, true, 0, 0, null!)] });
        Rejects(new InteriorDesign { Building = "HouseA" }, new InteriorDesign { Building = "HouseA" });
        Rejects(new InteriorDesign { Building = "HouseA", Rooms = [new(0, 0, 0, (RoomUse)99)] });
        Rejects(new InteriorDesign { Building = " " });
    }
}
