using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public class DetailTests
{
    public static IEnumerable<object[]> Looks() => from style in BuildingStyle.All from detail in new[] { HouseDetail.Detailed, HouseDetail.Storybook, HouseDetail.Wonky } select new object[] { style.Id, detail };

    private static VillageRecipe Recipe(string style, HouseDetail detail, ulong seed) => new()
    {
        Style = style, Seed = seed, Detail = detail, HomeModels = 6, Look = seed % 2 == 0 ? Look.Simple : Look.Rich, RoofPitch = 0.7f + seed % 3 * 0.3f, RoofSag = seed % 4 * 0.8f,
        Settlement = seed == 3 ? Settlement.Town : Settlement.Village,
    };

    private static IEnumerable<Model> Buildings(VillageRecipe recipe) => new Catalog(recipe, BuildingStyle.Find(recipe.Style)).Models.Where(m => m.Plan is not null);

    [Theory, MemberData(nameof(Looks))]
    public void ModelsAreSoundAndCheapFromAfar(string style, HouseDetail detail)
    {
        for (ulong seed = 1; seed <= 4; seed++)
            foreach (var model in Buildings(Recipe(style, detail, seed)))
            {
                foreach (var lod in model.Lods) VillageTests.CheckMesh(model.Name, lod.Mesh);
                Assert.InRange(model.Lods[0].Mesh.TriangleCount, model.Plan!.OnMillHill ? 150 : 900, detail == HouseDetail.Wonky ? 26_000 : 16_000);
                // What bends needs more pieces.
                int more = detail == HouseDetail.Wonky ? 3 : 1;
                Assert.True(model.Lods[1].Mesh.TriangleCount <= (detail == HouseDetail.Wonky ? 2_800 : 800), $"{model.Name}: {model.Lods[1].Mesh.TriangleCount} triangles at the second level");
                Assert.True(model.Lods[2].Mesh.TriangleCount <= 300 * more, $"{model.Name}: {model.Lods[2].Mesh.TriangleCount} triangles at the last level");
                // Levels take turns without the house growing or shrinking much. A steeple's cross and dragons are only there up close.
                var (a, b) = (model.Lods[0].Mesh.Bounds, model.Lods[1].Mesh.Bounds);
                float slack = detail == HouseDetail.Wonky ? 0.6f : 0.45f;
                Assert.True(MathF.Abs(a.Max.X - b.Max.X) < slack && MathF.Abs(a.Min.X - b.Min.X) < slack && MathF.Abs(a.Max.Z - b.Max.Z) < slack && MathF.Abs(a.Min.Z - b.Min.Z) < slack, $"{model.Name}: {a} is not {b}");
            }
    }

    /// <summary>Detail is only paint in triangles: the village and everything further than a few steps away stay the same.</summary>
    [Theory, InlineData("slavic"), InlineData("medieval"), InlineData("mudhuts"), InlineData("viking")]
    public void DetailMovesNothing(string style)
    {
        VillageRecipe flat = new() { Style = style, Seed = 4 }, detailed = flat with { Detail = HouseDetail.Detailed };
        VillagePlan a = Planner.Plan(flat), b = Planner.Plan(detailed);
        Assert.Equal(a.Instances, b.Instances);
        foreach (var (x, y) in a.Catalog.Models.Zip(b.Catalog.Models))
        {
            Assert.Equal(x.Name, y.Name);
            for (int lod = x.Kind == ModelKind.Building ? 1 : 0; lod < x.Lods.Count; lod++) Assert.Equal(x.Lods[lod].Mesh.Vertices, y.Lods[lod].Mesh.Vertices);
        }
    }

    [Theory, MemberData(nameof(Looks))]
    public void RoomsStayFree(string style, HouseDetail detail)
    {
        var look = BuildingStyle.Find(style);
        for (ulong seed = 1; seed <= 3; seed++)
            foreach (var model in Buildings(Recipe(style, detail, seed)).Where(m => InteriorPlan.Fits(m.Plan!)))
            {
                // Before anything bends: a bend moves rooms and walls alike. WonkyBuildingsStayWhole looks at the rest.
                var inside = Interior.Build(model.Plan! with { Warp = null }, look, seed);
                var plain = Interior.Build(model.Plan! with { Detail = null, Warp = null }, look, seed);
                foreach (var part in inside.Parts) VillageTests.CheckMesh($"{model.Name} {part.Name}", part.Mesh);
                // Logs, rafters and stones belong outdoors. The wall between the hall and a wing is the one that has an outside in a room.
                foreach (var room in plain.Plan.Rooms)
                {
                    float floor = room.Storey * plain.Plan.Hall.WallHeight;
                    int In(Interior i) => i.Parts.Sum(p => p.Mesh.Vertices.Count(v =>
                    {
                        Assert.True(Matrix4x4.Invert(i.ToBuilding, out var back));
                        var at = Vector3.Transform(v.Position, back);
                        return at.Y > floor + 0.25f && at.Y < floor + plain.Plan.Hall.WallHeight - 0.35f && room.Area.Grow(-0.25f).Contains(new Vector2(at.X, at.Z));
                    }));
                    Assert.True(In(inside) <= In(plain), $"{model.Name}: something from outside is in the {room.Use}");
                }
                // The doors people see are the doors people use.
                foreach (var o in inside.Plan.Hall.Openings.Where(o => o.Storey == 0 && o.Kind is OpeningKind.Door or OpeningKind.BarnDoor or OpeningKind.Window or OpeningKind.ShutteredWindow))
                {
                    if (inside.Plan.Hall.Round) continue;
                    var hall = inside.Plan.Hall;
                    var wall = BuildingMesher.WallOf(o.Face, hall.Width + o.Storey * hall.Jetty * 2, hall.Depth + o.Storey * hall.Jetty * 2, o.Storey * hall.WallHeight);
                    foreach (var (x, y) in new[] { (-0.2f, 0.3f), (0.2f, 0.3f), (-0.2f, 0.7f), (0.2f, 0.7f) })
                    {
                        Vector3 At(float out_) => Vector3.Transform(wall.At(o.Along + x * o.Width, o.Sill + y * o.Height, out_), inside.ToBuilding);
                        Assert.False(InteriorTests.Blocked([.. inside.Parts.Select(p => p.Mesh)], At(0.2f), At(-InteriorPlan.WallThickness - 0.002f)), $"{model.Name}: a {o.Kind} is walled up");
                    }
                }
                var (a, b) = (model.Lods[0].Mesh.Bounds, Bounds(Interior.Build(model.Plan!, look, seed)));
                Assert.True(Vector3.Distance(a.Min, b.Min) < 0.05f && Vector3.Distance(a.Max, b.Max) < 0.05f, $"{model.Name}: {a} is not {b}");
            }

        static (Vector3 Min, Vector3 Max) Bounds(Interior i) => i.Parts.Select(p => p.Mesh.Bounds).Aggregate((a, b) => (Vector3.Min(a.Min, b.Min), Vector3.Max(a.Max, b.Max)));
    }

    [Theory, MemberData(nameof(Styles))]
    public void WonkyBuildingsStayWhole(string style)
    {
        var look = BuildingStyle.Find(style);
        var tops = new List<Vector3>();
        for (ulong seed = 1; seed <= 3; seed++)
            foreach (var model in Buildings(Recipe(style, HouseDetail.Wonky, seed)))
            {
                var warp = model.Plan!.Warp!;
                // The ground floor and all below it stay where they are, so steps, paths and the land still fit.
                foreach (var p in new Vector3[] { new(3, 0, 2), new(-4, -1, 3) }) Assert.Equal(p, warp.At(p));
                float top = model.Plan.Hall.RidgeHeight;
                tops.Add(warp.At(new(model.Plan.Shift.X, top, model.Plan.Shift.Y)) - new Vector3(model.Plan.Shift.X, top, model.Plan.Shift.Y));
                // Nothing folds over: higher stays higher, and right stays right.
                for (float x = -7; x <= 7; x += 1) for (float y = 0.1f; y < top; y += 0.4f)
                {
                    Assert.True(warp.At(new(x, y + 0.1f, 1)).Y > warp.At(new(x, y, 1)).Y + 0.03f);
                    Assert.True(warp.At(new(x + 0.1f, y, 1)).X > warp.At(new(x, y, 1)).X + 0.05f);
                }
                if (Interior.Build(model.Plan, look, seed) is not { } inside || !InteriorPlan.Fits(model.Plan)) continue;
                var straight = Interior.Build(model.Plan with { Warp = null }, look, seed);
                foreach (var part in inside.Parts) VillageTests.CheckMesh($"{model.Name} {part.Name}", part.Mesh);
                foreach (var (door, before) in inside.Doors.Zip(straight.Doors))
                {
                    VillageTests.CheckMesh($"{model.Name} {door.Name}", door.Mesh);
                    // Closed, its corners are where the bent frame has them.
                    foreach (var v in before.Mesh.Vertices)
                    {
                        var want = warp.At(Vector3.Transform(v.Position, Matrix4x4.CreateRotationY(before.Yaw)) + before.Hinge);
                        Assert.Contains(door.Mesh.Vertices, w => Vector3.Distance(Vector3.Transform(w.Position, Matrix4x4.CreateRotationY(door.Yaw)) + door.Hinge, want) < 0.002f);
                    }
                }
                foreach (var f in inside.Plan.Furnishings)
                {
                    var (at, _) = inside.Place(f);
                    Assert.True(Vector3.Distance(at, inside.At(f.At, inside.Plan.FloorOf(f.Storey))) < 0.7f, $"{model.Name}: the {f.Model} is not where it should be");
                }
            }
        Assert.True(tops.Average(t => new Vector2(t.X, t.Z).Length()) > 0.5f, "hardly wonky at all");
    }

    public static IEnumerable<object[]> Styles() => BuildingStyle.All.Select(s => new object[] { s.Id });

    [Theory, InlineData("slavic"), InlineData("medieval")]
    public void SailsHangOnWonkyMills(string style)
    {
        var plan = Planner.Plan(new VillageRecipe { Style = style, Seed = 5, Detail = HouseDetail.Wonky, Landmark = Landmark.Windmill });
        var mill = plan.Buildings.First(b => b.Plan.HasSails);
        var stands = plan.Instances.First(i => i.Model == mill.Model);
        var sails = plan.Instances.First(i => i.Model == plan.Catalog["WindmillSails"]);
        var hub = Vector3.Transform(sails.Position - stands.Position, Quaternion.Inverse(stands.Rotation));
        // The end of the shaft is there.
        Assert.Contains(plan.Catalog.Models[mill.Model].Lods[0].Mesh.Vertices, v => Vector3.Distance(v.Position, hub) < 0.35f);
        // And no wall reaches the turning sails.
        Assert.DoesNotContain(plan.Catalog.Models[mill.Model].Lods[0].Mesh.Vertices, v => v.Position.Y > hub.Y - BuildingMesher.SailLength && v.Position.Z < hub.Z - 0.1f);
    }

    [Theory, MemberData(nameof(Looks))]
    public void VillagesOfThemWork(string style, HouseDetail detail)
    {
        var plan = Planner.Plan(new VillageRecipe { Style = style, Detail = detail, Seed = 3 });
        Assert.True(plan.Households >= 8, $"only {plan.Households} homes");
        var walk = new Walkability(plan);
        foreach (var b in plan.Buildings) Assert.True(walk.CanReach(b), $"{b.Plan.Name} cannot be reached");
    }

    [Fact]
    public void EveryStyleHasAStorybookOfItsOwn()
    {
        Assert.Equal(BuildingStyle.All.Count, BuildingStyle.All.Select(s => s.Storybook).Distinct().Count());
        Assert.Equal(BuildingStyle.All.Count, BuildingStyle.All.Select(s => s.Wonky).Distinct().Count());
        foreach (var style in BuildingStyle.All)
        {
            var book = style.AsStorybook();
            // A flat roof has nothing to make steeper or to curve.
            Assert.True((style.House.Flat || book.House.Pitch[1] > style.House.Pitch[1] && book.House.Flare > 0) && book.House.RoofThickness > style.House.RoofThickness);
        }
    }

    [Fact]
    public void RecipesKeepIt()
    {
        Assert.Equal(HouseDetail.Flat, new VillageRecipe().Detail);
        Assert.Equal(HouseDetail.Flat, VillageRecipe.FromJson("""{ "version": 9 }""").Detail);
        Assert.Equal(HouseDetail.Storybook, VillageRecipe.FromJson(new VillageRecipe { Detail = HouseDetail.Storybook }.ToJson()).Detail);
        Assert.Throws<FormatException>(() => (new VillageRecipe() with { Detail = (HouseDetail)9 }).Checked());
    }
}
