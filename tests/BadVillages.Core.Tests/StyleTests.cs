using System.Numerics;
using BadVillages.Core;
using Xunit;

namespace BadVillages.Core.Tests;

public class StyleTests
{
    private static Village Make(string style, ulong seed = 1) => Village.Generate(new VillageRecipe { Style = style, Seed = seed });
    public static TheoryData<string> Styles => [.. BuildingStyle.All.Select(s => s.Id)];

    [Theory, MemberData(nameof(Styles))]
    public void AGateOverTheStreetLeavesTheStreetFree(string id)
    {
        var style = BuildingStyle.Find(id);
        int found = 0;
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var plan = Planner.Plan(new VillageRecipe { Style = id, Seed = seed });
            if (plan.Catalog.Find("StreetGate") is not { } model) continue;
            found++;
            var gate = Assert.Single(plan.Instances, i => i.Model == model);
            // Nothing is in the way of a cart, and no house stands in the gate.
            Assert.DoesNotContain(plan.Catalog.Models[model].Lods[0].Mesh.Vertices, v => MathF.Abs(v.Position.X) < plan.Recipe.StreetWidth / 2 && v.Position.Y is > 0 and < 2.4f);
            Assert.All(plan.Buildings, b => Assert.True(b.Footprint.Distance(new Vector2(gate.Position.X, gate.Position.Z)) > plan.Recipe.StreetWidth / 2));
            Assert.All(plan.Catalog.Models[model].Lods, l => Assert.True(l.Mesh.Vertices.Max(v => v.Position.Y) > 3));
        }
        if (style.StreetGate == StreetGateKind.None) Assert.Equal(0, found); else Assert.True(found >= 3, $"{found} of 6");
    }

    [Theory, MemberData(nameof(Styles))]
    public void PeopleFitUnderVerandasAndThroughTheirDoors(string id)
    {
        var village = Make(id);
        foreach (var model in village.Models.Where(m => m.Plan is { Hall.Veranda: > 0 }))
        {
            var (plan, h) = (model.Plan!, model.Plan!.Hall);
            Assert.InRange(plan.DoorZ, plan.Half.Y - 0.02f, plan.Half.Y + 0.02f);
            float wall = plan.Shift.Y + h.Depth / 2, front = wall + h.Veranda;
            // From the door to the edge there is a way as wide as the door and as high as a person.
            Assert.DoesNotContain(model.Lods[0].Mesh.Vertices, v => MathF.Abs(v.Position.X - plan.DoorX) < 0.5f && v.Position.Z > wall + 0.35f && v.Position.Z < front + 0.3f && v.Position.Y is > 0.2f and < 1.95f);
            Assert.Contains(model.Lods[0].Mesh.Vertices, v => v.Position.Z > front - 0.3f && v.Position.Y > 2);
        }
        if (BuildingStyle.Find(id).House is { Veranda: > 0, VerandaChance: > 0.8f }) Assert.Contains(village.Models, m => m.Plan is { Hall.Veranda: > 0 });
    }

    [Theory, MemberData(nameof(Styles))]
    public void FlatRoofsAreFlatAndHaveNoAttic(string id)
    {
        foreach (var model in Make(id).Models.Where(m => m.Plan is { OnMillHill: false, Hall: { Style.Flat: true, Round: false } }))
        {
            var h = model.Plan!.Hall;
            Assert.Equal(h.TopHeight, h.RidgeHeight, 3);
            Assert.All(h.Openings, o => Assert.True(o.Storey < h.Storeys));
            Assert.Empty(h.Facade.Dormers);
        }
    }

    [Fact]
    public void OnlyChurchesHaveAltars()
    {
        foreach (var style in BuildingStyle.All)
        {
            var village = Make(style.Id);
            int chapel = village.Models.ToList().FindIndex(m => m.Plan?.Kind == BuildingKind.Chapel);
            if (chapel < 0) continue;
            var names = InteriorPlanner.Plan(village.Models[chapel].Plan!, 5).Furnishings.Select(f => f.Model).ToHashSet();
            bool church = style.Steeple <= SteepleKind.Battlements;
            Assert.Equal(church, names.Contains("Altar"));
            Assert.Equal(church, names.Contains("Pew"));
            Assert.Equal(!church, names.Contains("Mat"));
            Assert.Equal(style.Steeple is SteepleKind.Pagoda or SteepleKind.Pavilion, names.Contains("Offerings"));
        }
    }

    [Fact]
    public void ThingsInYardsAreKnownAndGetPlaced()
    {
        foreach (var style in BuildingStyle.All)
        {
            var plans = Enumerable.Range(1, 4).Select(i => Planner.Plan(new VillageRecipe { Style = style.Id, Seed = (ulong)i })).ToList();
            foreach (string name in style.Clutter)
                Assert.True(plans.Any(p => p.Catalog.Find(name) is { } m && p.Instances.Any(i => i.Model == m)), $"{style.Id} never has {name}");
        }
    }

    [Fact]
    public void ALookoutHasNoSails()
    {
        foreach (var style in BuildingStyle.All.Where(s => s.Mill is MillKind.Lookout or MillKind.WindPump))
        {
            var plan = Planner.Plan(new VillageRecipe { Style = style.Id, Seed = 1, Landmark = Landmark.Windmill });
            var mill = plan.Buildings.FirstOrDefault(b => b.Plan.OnMillHill);
            if (mill is null) continue;
            Assert.Equal(style.Mill == MillKind.WindPump, plan.Instances.Any(i => i.Model == plan.Catalog["WindmillSails"]));
        }
    }
}
