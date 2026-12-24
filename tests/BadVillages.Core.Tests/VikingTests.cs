using Xunit;

namespace BadVillages.Core.Tests;

public class VikingTests
{
    private static Catalog Models(string style, ulong seed, float scale = 1) =>
        new(new VillageRecipe { Style = style, Seed = seed, HomeModels = 8, BuildingScale = scale }, BuildingStyle.Find(style));

    [Theory, InlineData("viking"), InlineData("vikingturf")]
    public void LonghousesHaveAFireInsteadOfAChimney(string id)
    {
        var style = BuildingStyle.Find(id);
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var catalog = Models(id, seed);
            foreach (var model in catalog.Models.Where(m => m.Plan is { Kind: BuildingKind.House or BuildingKind.Tavern }))
            {
                var hall = model.Plan!.Hall;
                Assert.Null(hall.ChimneyX);
                Assert.Equal(1, hall.Storeys);
                Assert.DoesNotContain(hall.Openings, o => o.Kind == OpeningKind.ShutteredWindow);
                var inside = Interior.Build(model.Plan, style, seed).Plan;
                Assert.True(inside.OpenRoof);
                Assert.True(inside.Hearth!.Area.Width > inside.Hearth.Area.Depth);
            }
        }
    }

    [Fact]
    public void TheRidgeOfALonghouseRisesInTheMiddle()
    {
        foreach (var model in Models("viking", 1).Models.Where(m => m.Plan is { Kind: BuildingKind.House, Hall.Wings.Count: 0 }))
        {
            var hall = model.Plan!.Hall;
            Assert.True(hall.Sag < 0);
            // Beside the smoke hole and away from the dragons, on the ridge of the roof.
            float Top(float from, float to) => model.Lods[0].Mesh.Vertices.Where(v => MathF.Abs(v.Position.Z) < 0.01f && MathF.Abs(v.Position.X) >= from && MathF.Abs(v.Position.X) <= to).Max(v => v.Position.Y);
            float half = hall.Width / 2;
            Assert.True(Top(half * 0.2f, half * 0.4f) > hall.RidgeHeight + 0.2f);
        }
    }

    [Theory, InlineData("viking", 0.8f), InlineData("viking", 1.25f), InlineData("vikingturf", 0.8f), InlineData("vikingturf", 1.25f)]
    public void EveryModelIsSoundAndGetsCheaperFromAfar(string id, float scale)
    {
        for (ulong seed = 1; seed <= 6; seed++)
            foreach (var model in Models(id, seed, scale).Models)
            {
                foreach (var lod in model.Lods) VillageTests.CheckMesh(model.Name, lod.Mesh);
                for (int i = 1; i < model.Lods.Count; i++) Assert.True(model.Lods[i].Mesh.TriangleCount <= model.Lods[i - 1].Mesh.TriangleCount, $"{model.Name} grows with distance");
            }
    }

    [Fact]
    public void OtherStylesHaveNothingNorse()
    {
        foreach (var style in BuildingStyle.All.Where(s => !s.House.OpenFire))
            Assert.DoesNotContain(Models(style.Id, 1).Models, m => m.Plan is { } p && (p.Hall.Facade.Dragons || p.Hall.Facade.Shields || p.Hall.Sag < 0));
    }

    [Theory, InlineData("viking"), InlineData("vikingturf")]
    public void TheWholeAtlasIsPainted(string id)
    {
        Assert.Equal(512, RichAtlas.Get(BuildingStyle.Find(id), 512).Normal.Width);
        Assert.Equal(512, Atlas.Get(BuildingStyle.Find(id), 512).Width);
    }
}
