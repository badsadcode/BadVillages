using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public class HutTests
{
    private static List<Model> Houses(string style, ulong seed, float scale = 1)
    {
        var recipe = new VillageRecipe { Style = style, Seed = seed, HomeModels = 8, BuildingScale = scale };
        var catalog = new Catalog(recipe, BuildingStyle.Find(style));
        return [.. catalog.Houses.Select(i => catalog.Models[i])];
    }

    [Theory, InlineData("stonehuts"), InlineData("mudhuts")]
    public void HutVillagesMixRoundAndSquare(string style)
    {
        var all = Enumerable.Range(1, 12).SelectMany(seed => Houses(style, (ulong)seed)).ToList();
        int round = all.Count(m => m.Plan!.Hall.Round);
        Assert.InRange(round, all.Count * 0.4, all.Count * 0.9);
    }

    [Fact]
    public void OtherStylesStaySquare() =>
        Assert.DoesNotContain(BuildingStyle.All.Where(s => s.House.Round == 0).SelectMany(s => Houses(s.Id, 1)), m => m.Plan!.Hall.Round);

    [Theory, InlineData("stonehuts", 0.8f), InlineData("stonehuts", 1.25f), InlineData("mudhuts", 0.8f), InlineData("mudhuts", 1.25f)]
    public void RoundHutsAreSoundAndStandOnTheirFoundation(string style, float scale)
    {
        for (ulong seed = 1; seed <= 6; seed++)
            foreach (var model in Houses(style, seed, scale).Where(m => m.Plan!.Hall.Round))
            {
                var plan = model.Plan!;
                foreach (var lod in model.Lods) VillageTests.CheckMesh(model.Name, lod.Mesh);
                Assert.True(model.Lods[0].Mesh.TriangleCount < 500 && model.Lods[2].Mesh.TriangleCount < 100, $"{model.Name} has {model.Lods[0].Mesh.TriangleCount} and {model.Lods[2].Mesh.TriangleCount} triangles");
                var (min, max) = model.Lods[0].Mesh.Bounds;
                float reach = (plan.Half.X + plan.Clearance) / MathF.Cos(MathF.PI / 12) + 0.05f;
                Assert.True(max.X < reach && max.Z < reach && min.X > -reach && min.Z > -reach, $"{model.Name} is wider than it says");
                // Every opening lies within its flat side and under the eaves.
                float side = plan.Hall.Width * MathF.Tan(MathF.PI / 12);
                Assert.All(plan.Hall.Openings, o => Assert.True(o.Width < side && o.Sill + o.Height < plan.Hall.WallHeight - 0.2f));
                Assert.Equal(plan.Hall.Openings.Count, plan.Hall.Openings.Select(o => o.Face).Distinct().Count());
            }
    }

    [Fact]
    public void TheNewStylesPaintTheirWholeAtlas()
    {
        foreach (var id in new[] { "cabins", "stonehuts", "mudhuts" })
        {
            var (color, normal) = RichAtlas.Get(BuildingStyle.Find(id), 512);
            Assert.NotNull(Atlas.Get(BuildingStyle.Find(id), 512));
            Assert.Equal((512, 512), (color.Width, color.Height));
            Assert.Equal((512, 512), (normal.Width, normal.Height));
        }
    }
}
