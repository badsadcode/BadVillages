using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace BadVillages.Core.Tests;

public class RuinTests
{
    public static TheoryData<string> Styles => [.. BuildingStyle.All.Select(s => s.Id)];

    [Theory, MemberData(nameof(Styles))]
    public void EveryRuinIsSoundAndAffordable(string style)
    {
        foreach (float decay in new[] { 0, 0.5f, 1 })
        {
            var village = Village.Generate(new VillageRecipe { Seed = 3, Style = style, Ruins = 1, Decay = decay, Landmark = Landmark.Both, Stream = decay == 1, Trades = Trades.All, Detail = decay == 0.5f ? HouseDetail.Wonky : default }, 512);
            Assert.All(village.Plan.Buildings, b => Assert.True(b.Plan.Decay != Decay.None || b.Plan.Kind is BuildingKind.WindPump or BuildingKind.Lookout));
            Check(village);
        }
    }

    [Theory]
    [InlineData(CityWall.Palisade), InlineData(CityWall.Fieldstone), InlineData(CityWall.Ashlar), InlineData(CityWall.Brick), InlineData(CityWall.Timber)]
    public void WallsFallDownWithoutOpeningSeams(CityWall kind)
    {
        foreach (float decay in new[] { 0.3f, 1 })
        {
            var village = Village.Generate(new VillageRecipe { Seed = 2, Shape = VillageShape.Castle, CastleWall = kind, CityWall = kind, Ruins = 0.7f, Decay = decay }, 512);
            Check(village);
            Assert.Contains(village.Models, m => m.Name.StartsWith("CastleWallRuin"));
        }
    }

    [Theory, InlineData(Ancient.Temple), InlineData(Ancient.Rotunda), InlineData(Ancient.StoneCircle), InlineData(Ancient.Pyramid), InlineData(Ancient.Abbey)]
    public void AncientPlacesAreSoundInEveryStyle(Ancient kind)
    {
        foreach (var style in BuildingStyle.All)
        {
            var meshes = Enumerable.Range(0, 3).Select(lod => PropMesher.Make(b => AncientMesher.Build(b, kind, Vector3.One * 0.5f, lod))).ToList();
            Assert.All(meshes, m => VillageTests.CheckMesh(kind + " " + style.Id, m));
            Assert.InRange(meshes[0].TriangleCount, 100, kind == Ancient.Abbey ? 32_000 : 13_000);
            Assert.InRange(meshes[2].TriangleCount, 20, kind == Ancient.Abbey ? 4000 : 1500);
            var half = AncientMesher.Half(kind);
            Assert.All(meshes[0].Vertices, v => Assert.True(MathF.Abs(v.Position.X) <= half.X + 0.05f && MathF.Abs(v.Position.Z) <= half.Y + 0.05f, $"{kind} reaches {v.Position}"));
        }
    }

    [Fact]
    public void PiecesOfTheAbbeyFitTogether()
    {
        foreach (var name in AbbeyKit.Names)
        {
            var meshes = Enumerable.Range(0, 3).Select(lod => PropMesher.Make(b => AbbeyKit.Build(b, name, Vector3.One * 0.5f, lod))).ToList();
            Assert.All(meshes, m => VillageTests.CheckMesh(name, m));
            Assert.InRange(meshes[0].TriangleCount, 12, 7000);
            Assert.True(meshes[1].TriangleCount <= meshes[0].TriangleCount && meshes[2].TriangleCount <= meshes[1].TriangleCount, name);
            // Nothing hangs in the air or sinks into the ground.
            Assert.All(meshes, m => Assert.InRange(m.Bounds.Min.Y, -0.25f, 0.05f));
            // Stones stay on their piece of the grid; only ivy may reach over.
            if (name is "Arch" or "ArchWide" or "WallTall" or "WallBroken" or "Lancet") Assert.All(meshes, m => { Assert.InRange(m.Bounds.Min.X, -2.4f, -1.85f); Assert.InRange(m.Bounds.Max.X, 1.85f, 2.4f); });
        }
    }

    [Fact]
    public void PeopleCanWalkThroughTheArches()
    {
        foreach (var name in new[] { "Arch", "ArchWide", "ArchBare" })
        {
            var mesh = PropMesher.Make(b => AbbeyKit.Build(b, name, Vector3.One, 0));
            Assert.DoesNotContain(mesh.Vertices, v => MathF.Abs(v.Position.X) < 0.75f && v.Position.Y is > 0.4f and < 2.2f);
        }
    }

    [Theory, InlineData("highland"), InlineData("medieval"), InlineData("mediterranean")]
    public void PeopleCanWalkIntoRuinedChurches(string style)
    {
        foreach (float decay in new[] { 0.5f, 1 })
        {
            var village = Village.Generate(new VillageRecipe { Seed = 3, Style = style, Ruins = 1, Decay = decay, Landmark = Landmark.Chapel }, 512);
            foreach (var m in village.Models.Where(m => m.Plan is { Kind: BuildingKind.Chapel, Decay: Decay.Broken or Decay.Ruined }))
            {
                float front = m.Plan!.Half.Y, back = front - m.Plan.TowerWidth;
                Assert.DoesNotContain(m.Lods[0].Mesh.Vertices, v => MathF.Abs(v.Position.X) < 0.35f && v.Position.Y is > 0.5f and < 1.85f && (MathF.Abs(v.Position.Z - front) < 0.7f || MathF.Abs(v.Position.Z - back) < 0.7f));
            }
        }
    }

    /// <summary>A fallen beam or a hanging vine in a doorway is a wall to somebody who walks, once an engine makes the mesh solid.</summary>
    [Theory, MemberData(nameof(Styles))]
    public void NothingBlocksTheDoorsOfRuins(string style)
    {
        var blocked = new List<string>();
        for (ulong seed = 1; seed <= 3; seed++)
            foreach (float decay in new[] { 0, 0.5f, 1 })
            {
                var village = Village.Generate(new VillageRecipe { Seed = seed, Style = style, Ruins = 1, Decay = decay, Landmark = Landmark.None, Trades = Trades.All, HomeModels = 6 }, 512);
                foreach (var m in village.Models.Where(m => m.Plan is { Kind: not (BuildingKind.Chapel or BuildingKind.TowerMill or BuildingKind.PostMill), Decay: not Decay.None } p && !p.Hall.Round))
                {
                    var h = m.Plan!.Hall;
                    var into = Matrix4x4.CreateTranslation(m.Plan.Shift.X, 0, m.Plan.Shift.Y);
                    foreach (var o in h.Openings.Where(o => o.Kind == OpeningKind.Door && o.Storey == 0 && o.Sill < 0.1f))
                    {
                        var wall = BuildingMesher.WallOf(o.Face, h.Width, h.Depth, 0);
                        Vector3 foot = Vector3.Transform(wall.At(o.Along, 0), into), right = Vector3.TransformNormal(wall.Right, into), away = Vector3.TransformNormal(wall.Out, into);
                        var mesh = m.Lods[0].Mesh;
                        for (int i = 0; i < mesh.Indices.Length; i += 3)
                        {
                            Vector3 a = mesh.Vertices[(int)mesh.Indices[i]].Position, b = mesh.Vertices[(int)mesh.Indices[i + 1]].Position, c = mesh.Vertices[(int)mesh.Indices[i + 2]].Position;
                            int n = 1 + (int)(MathF.Max((b - a).Length(), (c - a).Length()) / 0.08f);
                            bool Inside(Vector3 q) => (q - foot) is var d && MathF.Abs(Vector3.Dot(d, right)) < 0.3f && d.Y is > 0.5f and < 1.7f && Vector3.Dot(d, away) is > -1.1f and < 0.2f;
                            var hit = (from u in Enumerable.Range(0, n + 1) from v in Enumerable.Range(0, n + 1 - u) select a + (b - a) * u / n + (c - a) * v / n).Where(Inside).Take(1).ToList();
                            if (hit.Count == 0) continue;
                            var at = hit[0] - foot;
                            blocked.Add($"{seed} {m.Name} {o.Face} door, across {Vector3.Dot(at, right):0.0} up {at.Y:0.0} out {Vector3.Dot(at, away):0.0}, size {(b - a).Length():0.00} {(c - a).Length():0.00}");
                            break;
                        }
                    }
                }
            }
        Assert.True(blocked.Count == 0, $"{blocked.Count} doors: " + string.Join("; ", blocked.Take(12)));
    }

    [Fact]
    public void OnlyTheAncientPlacesAskedForStand()
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var plan = Planner.Plan(new VillageRecipe { Seed = seed, Homes = 6, Ancient = 2, AncientKinds = AncientKinds.Abbey | AncientKinds.StoneCircle });
            Assert.All(plan.Ancients, a => Assert.True(a.Kind is Ancient.Abbey or Ancient.StoneCircle));
        }
        Assert.Empty(Planner.Plan(new VillageRecipe { Ancient = 3, AncientKinds = AncientKinds.None }).Ancients);
        // Recipes from before there was an abbey keep what they had.
        Assert.Equal(AncientKinds.All & ~AncientKinds.Abbey, VillageRecipe.FromJson("""{"version": 21, "ancient": 3}""").AncientKinds);
        Assert.Equal(AncientKinds.Abbey, VillageRecipe.FromJson(new VillageRecipe { AncientKinds = AncientKinds.Abbey }.ToJson()).AncientKinds);
    }

    [Fact]
    public void RuinsMoveNothingElse()
    {
        var recipe = new VillageRecipe { Seed = 11, Shape = VillageShape.Castle, CityWall = CityWall.Fieldstone };
        var sound = Planner.Plan(recipe);
        foreach (var place in Enum.GetValues<RuinPlace>())
        {
            var fallen = Planner.Plan(recipe with { Ruins = 0.6f, RuinsIn = place });
            Assert.Equal(sound.Plots.Select(p => p.Area), fallen.Plots.Select(p => p.Area));
            Assert.Equal(sound.Buildings.Select(b => (b.Footprint, b.Floor)), fallen.Buildings.Select(b => (b.Footprint, b.Floor)));
            Assert.Contains(fallen.Buildings, b => b.Plan.Decay != Decay.None);
            var owners = fallen.Plots.ToDictionary(p => p.Id, p => p.Kind is PlotKind.Castle or PlotKind.Garrison);
            if (place != RuinPlace.Everywhere) Assert.All(fallen.Buildings.Where(b => b.Plan.Decay != Decay.None), b => Assert.Equal(place == RuinPlace.Castle, owners.GetValueOrDefault(b.Plot)));
        }
    }

    [Fact]
    public void AskingForAnotherDecayWithoutRuinsChangesNothing()
    {
        VillagePlan a = Planner.Plan(new VillageRecipe { Seed = 4 }), b = Planner.Plan(new VillageRecipe { Seed = 4, Decay = 1, RuinsIn = RuinPlace.Village });
        Assert.Equal(a.Instances, b.Instances);
    }

    [Fact]
    public void AncientRuinsKeepClearOfTheVillage()
    {
        int found = 0;
        foreach (var shape in new[] { VillageShape.Street, VillageShape.Shore, VillageShape.Castle, VillageShape.Fortress })
            for (ulong seed = 1; seed <= 4; seed++)
            {
                var recipe = VillageRecipe.Usual(Settlement.Village, shape) with { Seed = seed, Ancient = 3 };
                var plan = Planner.Plan(recipe);
                found += plan.Ancients.Count;
                foreach (var (kind, area) in plan.Ancients)
                {
                    Assert.DoesNotContain(plan.Buildings, b => b.Footprint.Overlaps(area));
                    Assert.DoesNotContain(plan.Plots, p => p.Area.Overlaps(area));
                    Assert.All(area.Samples(1.5f), p => Assert.False(plan.IsWet(p)));
                    var (low, high) = plan.Terrain.RangeIn(area);
                    Assert.True(high - low < 2, $"{kind} floats");
                    if (kind != Ancient.Pyramid) continue;
                    // Its stairs begin where people can step on them, and the ground nowhere covers the first terrace.
                    float ground = plan.Instances.Single(x => new Vector2(x.Position.X, x.Position.Z) == area.Center).Position.Y;
                    Assert.All(new[] { -1.2f, 0, 1.2f }, x => Assert.InRange(ground - plan.Terrain.HeightAt(area.ToWorld(x, area.Half.Y - 0.2f)), -0.25f, 0.2f));
                    Assert.True(high - ground < 1.25f, $"the ground reaches {high - ground} up the pyramid");
                }
                if (plan.Ancients.Count < 3) Assert.Contains(plan.Notes, n => n.Contains("ancient"));
            }
        Assert.True(found > 24, $"only {found} of 48 fit");
    }

    [Fact]
    public void FilesSayWhatIsRuined()
    {
        string folder = Path.Combine(Path.GetTempPath(), "badvillages-" + Guid.NewGuid());
        try
        {
            var recipe = VillageRecipe.FromJson(new VillageRecipe { Seed = 6, Ruins = 1, Decay = 0.5f, Ancient = 2, RuinsIn = RuinPlace.Village }.ToJson());
            Assert.Equal((1, 2, RuinPlace.Village), (recipe.Ruins, recipe.Ancient, recipe.RuinsIn));
            var village = Village.Generate(recipe, 512);
            var files = Exporter.WriteVillage(village, folder, "gone", VillageLayout.Instanced);
            var layout = JsonNode.Parse(File.ReadAllText(files.Single(f => f.EndsWith("layout.json"))))!;
            Assert.Equal(village.Plan.Ancients.Count, layout["ancients"]!.AsArray().Count);
            Assert.Contains(layout["buildings"]!.AsArray(), b => (string?)b!["model"] is { } name && (name.EndsWith("Broken") || name.EndsWith("Ruined")));
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void Check(Village village)
    {
        foreach (var m in village.Models)
        {
            Assert.All(m.Lods, l => VillageTests.CheckMesh(m.Name, l.Mesh));
            bool ruin = m.Plan is { Decay: not Decay.None } || m.Name.Contains("Ruin") || m.Name.EndsWith("Broken");
            if (!ruin) continue;
            for (int i = 1; i < m.Lods.Count; i++) Assert.True(m.Lods[i].Mesh.TriangleCount <= m.Lods[i - 1].Mesh.TriangleCount, $"{m.Name} LOD{i} is no cheaper");
            Assert.InRange(m.Lods[0].Mesh.TriangleCount, 2, village.Recipe.Detail == HouseDetail.Wonky ? 20_000 : m.Name.StartsWith("Chapel") || m.Name.StartsWith("Keep") ? 11_000 : 7500);
            Assert.InRange(m.Lods[^1].Mesh.TriangleCount, 2, 1500);
        }
    }
}
