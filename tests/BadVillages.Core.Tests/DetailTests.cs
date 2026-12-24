using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public class DetailTests
{
    public static IEnumerable<object[]> Looks() => from style in BuildingStyle.All from detail in new[] { HouseDetail.Detailed, HouseDetail.Storybook } select new object[] { style.Id, detail };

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
                Assert.InRange(model.Lods[0].Mesh.TriangleCount, model.Plan!.Kind is BuildingKind.PostMill or BuildingKind.TowerMill ? 150 : 900, 16_000);
                Assert.True(model.Lods[1].Mesh.TriangleCount <= 700, $"{model.Name}: {model.Lods[1].Mesh.TriangleCount} triangles at the second level");
                Assert.True(model.Lods[2].Mesh.TriangleCount <= 300, $"{model.Name}: {model.Lods[2].Mesh.TriangleCount} triangles at the last level");
                // Levels take turns without the house growing or shrinking much. A steeple's cross and dragons are only there up close.
                var (a, b) = (model.Lods[0].Mesh.Bounds, model.Lods[1].Mesh.Bounds);
                Assert.True(MathF.Abs(a.Max.X - b.Max.X) < 0.45f && MathF.Abs(a.Min.X - b.Min.X) < 0.45f && MathF.Abs(a.Max.Z - b.Max.Z) < 0.45f && MathF.Abs(a.Min.Z - b.Min.Z) < 0.45f, $"{model.Name}: {a} is not {b}");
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
                var inside = Interior.Build(model.Plan!, look, seed);
                var plain = Interior.Build(model.Plan! with { Detail = null }, look, seed);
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
                var (a, b) = (model.Lods[0].Mesh.Bounds, Bounds(inside));
                Assert.True(Vector3.Distance(a.Min, b.Min) < 0.05f && Vector3.Distance(a.Max, b.Max) < 0.05f, $"{model.Name}: {a} is not {b}");
            }

        static (Vector3 Min, Vector3 Max) Bounds(Interior i) => i.Parts.Select(p => p.Mesh.Bounds).Aggregate((a, b) => (Vector3.Min(a.Min, b.Min), Vector3.Max(a.Max, b.Max)));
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
        foreach (var style in BuildingStyle.All)
        {
            var book = style.AsStorybook();
            Assert.True(book.House.Pitch[1] > style.House.Pitch[1] && book.House.Flare > 0 && book.House.RoofThickness > style.House.RoofThickness);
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
