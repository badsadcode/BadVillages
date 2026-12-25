using System.Numerics;
using Xunit;

namespace BadVillages.Core.Tests;

public class FenceTests
{
    public static IEnumerable<object[]> Kinds() => Enum.GetValues<FenceKind>().Select(k => new object[] { k });
    public static IEnumerable<object[]> Styles() => BuildingStyle.All.Select(s => new object[] { s.Id });

    [Theory, MemberData(nameof(Kinds))]
    public void ModelsAreSoundAndFit(FenceKind kind)
    {
        foreach (var style in BuildingStyle.All)
        {
            var catalog = new Catalog(new VillageRecipe { Style = style.Id }.Checked(), style);
            catalog.NeedFence(kind);
            foreach (string part in new[] { "Fence", "Post", "Gate" })
            {
                var model = catalog.Models[catalog[part + kind]];
                Assert.All(model.Lods, l => VillageTests.CheckMesh($"{style.Id} {model.Name}", l.Mesh));
                int[] cost = [.. model.Lods.Select(l => l.Mesh.TriangleCount)];
                Assert.True(cost[0] >= cost[1] && cost[1] >= cost[2], $"{model.Name}: {string.Join(", ", cost)}");
                Assert.InRange(cost[0], 2, part == "Fence" ? 200 : 260);
                Assert.InRange(cost[2], 2, 60);
                // Rails hang between their posts.
                if (part != "Fence") Assert.True(model.Lods[0].Mesh.Vertices.Min(v => v.Position.Y) < -0.1f, $"{model.Name} floats");
            }
            // Panels end where the next one begins, give or take what is stacked crosswise.
            var xs = catalog.Models[catalog["Fence" + kind]].Lods[0].Mesh.Vertices.Select(v => v.Position.X).ToList();
            Assert.InRange(xs.Max(), 0.9f, 1.25f);
            Assert.InRange(xs.Min(), -1.25f, -0.9f);
        }
    }

    [Theory, MemberData(nameof(Kinds))]
    public void AGateLeavesRoomToWalkThrough(FenceKind kind)
    {
        var catalog = new Catalog(new VillageRecipe().Checked(), BuildingStyle.Find("slavic"));
        catalog.NeedFence(kind);
        // Nothing within a shoulder's width of the middle, from the street to a step inside.
        Assert.All(catalog.Models[catalog["Gate" + kind]].Lods[0].Mesh.Vertices, v => Assert.False(MathF.Abs(v.Position.X) < 0.4f && v.Position.Y is > 0 and < 2, $"{kind}: in the way at {v.Position}"));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void APickedFenceIsUsedEverywhere(FenceKind kind)
    {
        var recipe = new VillageRecipe { Seed = 3, Style = "medieval", Fences = 1, YardFence = kind, FarmFence = kind, ChapelFence = kind };
        var plan = Planner.Plan(recipe);
        Assert.NotEmpty(plan.Fences);
        Assert.All(plan.Fences, f => Assert.Equal(kind, f.Kind));
        var walk = new Walkability(plan);
        Assert.All(plan.Buildings, b => Assert.True(walk.CanReach(b), $"nobody gets to {b.Plan.Name}"));
        Assert.Equal(kind, VillageRecipe.FromJson(recipe.ToJson()).FarmFence);
        // Only what the fences are made of changes, not where they or anything else is.
        var usual = Planner.Plan(recipe with { YardFence = null, FarmFence = null, ChapelFence = null, FenceVariety = 0 });
        Assert.Equal(usual.Fences.Select(f => (f.From, f.To, f.Gap)), plan.Fences.Select(f => (f.From, f.To, f.Gap)));
        Assert.Equal(usual.Buildings.Select(b => b.Footprint), plan.Buildings.Select(b => b.Footprint));
    }

    [Theory, MemberData(nameof(Styles))]
    public void VarietyMixesWhatSuitsTheStyle(string id)
    {
        var style = BuildingStyle.Find(id);
        FenceKind[] fitting = [style.YardFence, style.ChapelFence, FenceKind.Rail, .. style.OtherFences.Yard, .. style.OtherFences.Farm, .. style.OtherFences.Chapel, .. style.DryStone.Length > 0 ? [FenceKind.DryStone] : Array.Empty<FenceKind>()];
        var seen = new HashSet<FenceKind>();
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var recipe = new VillageRecipe { Seed = seed, Style = id, Fences = 1 };
            var mixed = Planner.Plan(recipe).Fences;
            Assert.All(mixed, f => Assert.Contains(f.Kind, fitting));
            Assert.InRange(mixed.Select(f => f.Kind).Distinct().Count(), 1, 7);
            seen.UnionWith(mixed.Select(f => f.Kind));
            Assert.All(Planner.Plan(recipe with { FenceVariety = 0 }).Fences, f => Assert.True(f.Kind == style.YardFence || f.Kind == style.ChapelFence || f.Kind == (style.DryStone.Contains(FenceKind.Rail) ? FenceKind.DryStone : FenceKind.Rail) || f.Kind == FenceKind.DryStone && style.DryStone.Contains(style.YardFence)));
        }
        Assert.True(seen.Count >= 4, $"{id} shows only {string.Join(", ", seen)}");
    }

    [Fact]
    public void OlderRecipesKeepTheirFences()
    {
        Assert.Equal(0, VillageRecipe.FromJson("""{"version":8,"seed":3}""").FenceVariety);
        Assert.Equal(0.7f, VillageRecipe.FromJson("""{"version":9,"fenceVariety":0.7}""").FenceVariety);
        // Dry stone walls came later. Places from before keep the walls they have.
        var recipe = new VillageRecipe { Style = "highland", Seed = 3 };
        var old = VillageRecipe.FromJson("""{"version":18,"style":"highland","seed":3}""");
        Assert.DoesNotContain(Planner.Plan(old).Fences, f => f.Kind == FenceKind.DryStone);
        Assert.Contains(Planner.Plan(recipe).Fences, f => f.Kind == FenceKind.DryStone);
        Assert.Equal(Planner.Plan(old).Fences.Select(f => (f.From, f.To)), Planner.Plan(recipe).Fences.Select(f => (f.From, f.To)));
        Assert.True(VillageRecipe.FromJson(recipe.ToJson()).DryStone);
        Assert.False(VillageRecipe.FromJson(old.ToJson()).DryStone);
        Assert.Throws<FormatException>(() => new VillageRecipe { YardFence = (FenceKind)99 }.Checked());
    }
}
