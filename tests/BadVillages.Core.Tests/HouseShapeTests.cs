using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public class HouseShapeTests
{
    private static readonly HomeShape[] Winged = [HomeShape.L, HomeShape.T, HomeShape.U, HomeShape.Annex];

    // Two blocks that make an L, a hall with a wing on every side, and one whose ridge runs away from the street.
    private static readonly HouseDesign Ell = new([new(0, 0, 10, 5), new(-3, 4, 4, 3)]);
    private static readonly HouseDesign Cross = new([new(0, 0, 12, 5.5f), new(3.5f, 4, 3.5f, 3), new(-3, -4.5f, 4, 4), new(8, 0, 4, 3.5f), new(-7.5f, 0, 3, 3)]);
    private static readonly HouseDesign Long = new([new(0, 0, 5, 11), new(4, 2, 3, 4)]);

    public static IEnumerable<object[]> Looks() => from style in BuildingStyle.All from shape in Winged.Append(HomeShape.Drawn) select new object[] { style.Id, shape };

    private static VillageRecipe Recipe(string style, HomeShape shape, ulong seed, float scale = 1) => new()
    {
        Style = style, Seed = seed, HomeModels = 6, BuildingScale = scale, HomeShape = shape, RoofPitch = 0.7f + seed % 3 * 0.3f, RoofSag = seed % 4 * 0.8f,
        Designs = shape == HomeShape.Drawn ? new([Ell, Cross, Long]) : default,
    };

    private static IEnumerable<Model> Houses(string style, HomeShape shape)
    {
        foreach (float scale in new[] { 0.8f, 1, 1.25f })
            for (ulong seed = 1; seed <= 6; seed++)
                foreach (var m in new Catalog(Recipe(style, shape, seed, scale), BuildingStyle.Find(style)).Models.Where(m => m.Plan?.Kind == BuildingKind.House)) yield return m;
    }

    [Theory, MemberData(nameof(Looks))]
    public void WingsLeaveTheDoorFreeAndKeepApart(string style, HomeShape shape)
    {
        foreach (var plan in Houses(style, shape).Select(m => m.Plan!))
        {
            var hall = plan.Hall;
            Assert.NotEmpty(hall.Wings);
            float door = hall.Openings.Single(o => o.Kind == OpeningKind.Door).Along;
            Assert.Equal(plan.DoorX, door + plan.Shift.X, 3);
            for (int i = 0; i < hall.Wings.Count; i++)
            {
                var wing = hall.Wings[i];
                var area = wing.Area(hall);
                if (wing.Side == Face.Front) Assert.True(MathF.Abs(wing.Along - door) > wing.Hall.Depth / 2 + 0.9f, $"{plan.Name}: a wing stands before the door");
                // Flat roofs may lie level; ridges may not run into each other.
                Assert.True(hall.Style.Flat ? wing.Hall.TopHeight <= hall.TopHeight : wing.Hall.RidgeHeight < hall.RidgeHeight - 0.2f, $"{plan.Name}: a wing is as high as the hall");
                for (int j = i + 1; j < hall.Wings.Count; j++) Assert.False(area.Overlaps(hall.Wings[j].Area(hall)));
                // Both ends of its front lie within the wall it leans on.
                float wall = (wing.AtEnd ? hall.Depth : hall.Width) / 2;
                Assert.True(MathF.Abs(wing.Along) + wing.Hall.Depth / 2 <= wall + 0.01f);
            }
        }
    }

    [Theory, MemberData(nameof(Looks))]
    public void TheMeshStandsOnItsFootprint(string style, HomeShape shape)
    {
        foreach (var model in Houses(style, shape))
        {
            var plan = model.Plan!;
            var blocks = plan.Blocks().ToList();
            Assert.Equal(-plan.Half.X, blocks.Min(b => b.MinX), 0.001f);
            Assert.Equal(plan.Half.X, blocks.Max(b => b.MaxX), 0.001f);
            Assert.Equal(-plan.Half.Y, blocks.Min(b => b.MinZ), 0.001f);
            Assert.Equal(plan.Half.Y, blocks.Max(b => b.MaxZ), 0.001f);
            foreach (var lod in model.Lods) VillageTests.CheckMesh(model.Name, lod.Mesh);
            for (int i = 1; i < model.Lods.Count; i++) Assert.True(model.Lods[i].Mesh.TriangleCount <= model.Lods[i - 1].Mesh.TriangleCount, $"{model.Name} grows with distance");
            // Foundations are the only thing below the floor, except for the porch before the door and the props of a longhouse.
            float beside = plan.Hall.Style.Props ? 1 : 0.02f;
            bool Porch(Vector3 v) => plan.Hall.Porch && MathF.Abs(v.X - plan.DoorX) < 1.3f && v.Z > plan.DoorZ - 0.1f && v.Z < plan.DoorZ + 2;
            foreach (var v in model.Lods[0].Mesh.Vertices.Where(v => v.Position.Y < -0.5f && !Porch(v.Position)))
                Assert.True(blocks.Any(b => b.Grow(beside).Contains(new Vector2(v.Position.X, v.Position.Z))), $"{model.Name}: a foundation beside the house");
        }
    }

    /// <summary>Where the roofs meet, a ray from above must hit one of them: no gap in the valley.</summary>
    [Theory, MemberData(nameof(Looks))]
    public void NoGapBetweenTheRoofs(string style, HomeShape shape)
    {
        foreach (var model in Houses(style, shape).Take(12))
        {
            var plan = model.Plan!;
            for (int lod = 0; lod < model.Lods.Count; lod++)
            {
                var mesh = model.Lods[lod].Mesh;
                foreach (var wing in plan.Hall.Wings)
                {
                    var toWorld = wing.ToMain(plan.Hall) * Matrix4x4.CreateTranslation(plan.Shift.X, 0, plan.Shift.Y);
                    for (float x = -wing.Hall.Width / 2 - 0.35f; x < -wing.Hall.Width / 2 + 0.6f; x += 0.17f)
                        for (float z = -wing.Hall.Depth / 2 + 0.13f; z < wing.Hall.Depth / 2; z += 0.31f)
                        {
                            var p = Vector3.Transform(new Vector3(x, 0, z), toWorld);
                            Assert.True(Top(mesh, p.X, p.Z) > wing.Hall.WallHeight - 0.05f, $"{model.Name} LOD{lod}: rain falls in at {x:0.00} {z:0.00} of the wing at the {wing.Side}");
                        }
                }
            }
        }
    }

    private static float Top(MeshData mesh, float x, float z)
    {
        float top = -99;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vector3 a = mesh.Vertices[mesh.Indices[i]].Position, b = mesh.Vertices[mesh.Indices[i + 1]].Position, c = mesh.Vertices[mesh.Indices[i + 2]].Position;
            float d = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
            // Only faces that look up.
            if (d > -1e-7f) continue;
            float u = ((x - a.X) * (c.Z - a.Z) - (c.X - a.X) * (z - a.Z)) / d, v = ((b.X - a.X) * (z - a.Z) - (x - a.X) * (b.Z - a.Z)) / d;
            if (u >= -1e-4f && v >= -1e-4f && u + v <= 1.0001f) top = MathF.Max(top, a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y));
        }
        return top;
    }

    [Theory, MemberData(nameof(Looks))]
    public void EveryWingIsARoomWithADoorway(string style, HomeShape shape)
    {
        foreach (var model in Houses(style, shape))
        {
            var inside = Interior.Build(model.Plan!, BuildingStyle.Find(style), 7).Plan;
            Assert.Equal(model.Plan!.Hall.Wings.Count, inside.Passages.Count);
            var walk = new RoomWalk(inside, 0, inside.Door);
            foreach (var wing in inside.Hall.Wings) Assert.True(walk.Near(wing.Inside(inside.Hall).Center, 0.6f), $"{model.Name}: the wing at the {wing.Side} is shut off");
            foreach (var f in inside.Furnishings.Where(f => f.Storey == 0)) Assert.True(walk.Near(f.Use), $"{model.Name}: nobody gets to the {f.Model}");
        }
    }

    [Theory, MemberData(nameof(Looks))]
    public void VillagesOfThemWork(string style, HomeShape shape)
    {
        var plan = Planner.Plan(Recipe(style, shape, 3));
        Assert.True(plan.Households >= 8, $"only {plan.Households} homes");
        var walk = new Walkability(plan);
        foreach (var b in plan.Buildings) Assert.True(walk.CanReach(b), $"{b.Plan.Name} cannot be reached");
    }

    [Fact]
    public void ADrawingBecomesAHallWithWings()
    {
        var ell = HouseShapes.Read(Ell.Blocks);
        Assert.Null(ell.Problem);
        Assert.False(ell.Turned);
        Assert.False(ell.Lost);
        Assert.Equal((10, 5), (ell.Width, ell.Depth));
        var wing = Assert.Single(ell.Wings);
        Assert.Equal(new HouseShapes.Place(Face.Front, -3, 4, 3), wing);
        Assert.True(HouseShapes.DoorPlace(ell).Along > 0);

        Assert.Equal(4, HouseShapes.Read(Cross.Blocks).Wings.Count);

        // The right of the drawing is the back of a hall that is turned.
        var turned = HouseShapes.Read(Long.Blocks);
        Assert.True(turned.Turned);
        Assert.Equal((11, 5), (turned.Width, turned.Depth));
        Assert.Equal(Face.Back, Assert.Single(turned.Wings).Side);
    }

    [Fact]
    public void DrawingsThatCannotBeBuiltSaySo()
    {
        Assert.NotNull(HouseShapes.Read([]).Problem);
        Assert.NotNull(HouseShapes.Read([new(0, 0, 4, 4)]).Problem);
        Assert.NotNull(HouseShapes.Read([new(0, 0, 10, 5), new(15, 0, 4, 4)]).Problem);
        Assert.Null(HouseShapes.Read([new(0, 0, 9, 5), new(-2.75f, 4, 3.5f, 3), new(2.75f, 4, 3.5f, 3)]).Problem);
        Assert.Contains("door", HouseShapes.Read([new(0, 0, 8, 5), new(-2.5f, 4, 3, 3), new(2, 4, 4, 3)]).Problem);
        // A part that touches nothing is left out, and somebody hears about it.
        Assert.True(HouseShapes.Read([new(0, 0, 8, 5), new(0, 7, 4, 3)]).Lost);
        var plan = Planner.Plan(new VillageRecipe { HomeShape = HomeShape.Drawn, Designs = new([new([new(0, 0, 4, 4)])]) });
        Assert.Contains(plan.Notes, n => n.Contains("House 1 cannot be built"));
        Assert.True(plan.Households > 5);
        Assert.Contains(Planner.Plan(new VillageRecipe { HomeShape = HomeShape.Drawn }).Notes, n => n.Contains("No house has been drawn"));
    }

    /// <summary>The bottom of the drawing faces the street, also where the ridge runs away from it.</summary>
    [Fact]
    public void DrawnHousesStandTheWayTheyWereDrawn()
    {
        foreach (var house in new[] { Ell, Long })
        {
            var plan = Planner.Plan(new VillageRecipe { HomeShape = HomeShape.Drawn, Designs = new([house]), Seed = 2 });
            var homes = plan.Buildings.Where(b => b.Plan.Kind == BuildingKind.House).ToList();
            Assert.NotEmpty(homes);
            foreach (var b in homes)
            {
                // The hall's X is the drawing's Z when it is turned.
                var front = b.Footprint.ToWorld(b.Plan.Turned ? 1 : 0, b.Plan.Turned ? 0 : 1) - b.Footprint.Center;
                var plot = plan.Plots.First(p => p.Id == b.Plot);
                Assert.True(Vector2.Dot(front, plot.Area.ToWorld(0, 1) - plot.Area.Center) > 0.7f, $"{b.Plan.Name} turns its back to the street");
            }
        }
    }

    [Fact]
    public void DrawnHousesSurviveARoundTrip()
    {
        // Checked puts them on half-metre lines, and once there they stay as they are.
        var recipe = new VillageRecipe { HomeShape = HomeShape.Drawn, Designs = new([Ell, Cross]) }.Checked();
        Assert.Equal(Ell, recipe.Designs.All[0]);
        Assert.Equal(recipe, recipe.Checked());
        Assert.Equal(recipe, VillageRecipe.FromJson(recipe.ToJson()));
        Assert.DoesNotContain("designs", new VillageRecipe().ToJson());
        Assert.Throws<FormatException>(() => VillageRecipe.FromJson(new VillageRecipe { Designs = new([.. Enumerable.Repeat(Ell, 9)]) }.ToJson()));
    }

    [Fact]
    public void OldRecipesKeepTheirRectangles()
    {
        var old = VillageRecipe.FromJson("""{"version": 9, "seed": 4}""");
        Assert.Equal(HomeShape.Rectangles, old.HomeShape);
        Assert.Equal(HomeShape.Mixed, new VillageRecipe().HomeShape);
        Assert.All(Planner.Plan(old).Catalog.Models.Where(m => m.Plan is not null), m => Assert.Empty(m.Plan!.Hall.Wings));
    }
}
