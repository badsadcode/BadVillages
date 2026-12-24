using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace BadVillages.Core.Tests;

public class VillageTests
{
    /// <summary>Both styles over many seeds, plus the corners of the settings: steep, dense, tiny and sprawling.</summary>
    public static IEnumerable<object[]> Recipes()
    {
        foreach (var style in BuildingStyle.All)
            for (ulong seed = 1; seed <= 12; seed++) yield return [style.Id, seed, "default"];
        foreach (var style in BuildingStyle.All)
            for (ulong seed = 1; seed <= 4; seed++)
                foreach (var kind in new[] { "steep", "dense", "small", "large", "flat" }) yield return [style.Id, seed, kind];
    }

    private static VillageRecipe Recipe(string style, ulong seed, string kind)
    {
        var r = new VillageRecipe { Style = style, Seed = seed };
        return kind switch
        {
            "steep" => r with { Relief = 24, HillSize = 60, Roughness = 1.5f },
            "dense" => r with { Homes = 30, PlotWidth = 16, PlotDepth = 24, Spacing = 0.5f, Farms = 1, Fences = 1, Props = 1, Trees = 1 },
            "small" => r with { Size = 120, Homes = 4 },
            "large" => r with { Size = 320, Homes = 30, StreetBend = 1, BuildingScale = 1.25f, RoofPitch = 1.3f, RoofSag = 2.5f },
            "flat" => r with { Relief = 0, Roughness = 0, StreetBend = 0 },
            _ => r,
        };
    }

    [Theory, MemberData(nameof(Recipes))]
    public void BuildingsStandFreeAndMeetTheGround(string style, ulong seed, string kind)
    {
        var plan = Planner.Plan(Recipe(style, seed, kind));
        Assert.True(plan.Homes >= 2, $"only {plan.Homes} homes");
        for (int i = 0; i < plan.Buildings.Count; i++)
            for (int j = i + 1; j < plan.Buildings.Count; j++)
                Assert.False(plan.Buildings[i].Footprint.Grow(plan.Buildings[i].Plan.Clearance / 2).Overlaps(plan.Buildings[j].Footprint.Grow(plan.Buildings[j].Plan.Clearance / 2)),
                    $"{plan.Buildings[i].Plan.Name} touches {plan.Buildings[j].Plan.Name}");

        // Checked against the triangles players see, not the height field they came from.
        var ground = new GroundMesh(plan.Terrain.BuildMesh(0.05f), plan.Terrain.Size);
        foreach (var b in plan.Buildings)
        {
            Assert.True(plan.Street.Points.All(p => b.Footprint.Distance(p) > plan.Recipe.StreetWidth / 2), $"{b.Plan.Name} stands in the street");
            foreach (var p in b.Footprint.Samples(0.6f))
            {
                float h = ground.HeightAt(p);
                Assert.True(h < b.Floor, $"ground {h - b.Floor:0.00} m above the floor of {b.Plan.Name}");
                Assert.True(h > b.Floor - BuildingPlan.FoundationDepth, $"foundation of {b.Plan.Name} hangs {b.Floor - BuildingPlan.FoundationDepth - h:0.00} m in the air");
            }
            // The last step: neither a jump down nor buried.
            float drop = b.Floor - ground.HeightAt(b.Footprint.ToWorld(b.Plan.DoorX, b.Footprint.Half.Y + b.ApproachLength + 0.1f));
            float covered = b.Approach is { } a ? -plan.Catalog.Models[a].Lods[0].Mesh.Vertices.Where(v => v.Normal.Y > 0.5f).Min(v => v.Position.Y) : b.Plan.Kind == BuildingKind.PostMill ? 0.75f : 0;
            Assert.InRange(drop - covered, -0.8f, 0.32f);
        }
    }

    [Theory, MemberData(nameof(Recipes))]
    public void EveryDoorIsReachableFromTheStreet(string style, ulong seed, string kind)
    {
        var plan = Planner.Plan(Recipe(style, seed, kind));
        var walk = new Walkability(plan);
        foreach (var b in plan.Buildings) Assert.True(walk.CanReach(b), $"{b.Plan.Name} on plot {b.Plot} ({plan.Plots.First(p => p.Id == b.Plot).Kind}) cannot be reached");
    }

    [Theory, MemberData(nameof(Recipes))]
    public void NothingSolidOverlapsBuildingsOrBlocksTheStreet(string style, ulong seed, string kind)
    {
        var plan = Planner.Plan(Recipe(style, seed, kind));
        foreach (var o in plan.Obstacles)
        {
            Assert.DoesNotContain(plan.Buildings, b => b.Footprint.Overlaps(o));
            Assert.True(plan.Street.Closest(o.Center).Distance > plan.Recipe.StreetWidth / 2);
        }
        foreach (var f in plan.Fences.Where(f => !f.Gap))
            for (int i = 0; i <= 4; i++)
                Assert.DoesNotContain(plan.Buildings, b => b.Footprint.Contains(Vector2.Lerp(f.From, f.To, i / 4f)));
        Assert.All(plan.Instances, i => Assert.True(float.IsFinite(i.Position.LengthSquared()) && plan.Terrain.Inside(new Vector2(i.Position.X, i.Position.Z), -1)));
    }

    [Fact]
    public void SameRecipeSameVillage()
    {
        var recipe = new VillageRecipe { Seed = 7, Style = "medieval" };
        string a = Fingerprint(recipe), b = Fingerprint(VillageRecipe.FromJson(recipe.ToJson()));
        Assert.Equal(a, b);
        Assert.NotEqual(a, Fingerprint(recipe with { Seed = 8 }));

        static string Fingerprint(VillageRecipe r)
        {
            string folder = Path.Combine(Path.GetTempPath(), "badvillages-" + Guid.NewGuid());
            try
            {
                var files = Exporter.WriteVillage(Village.Generate(r, 512), folder, "same", VillageLayout.Instanced);
                return string.Join(',', files.Select(f => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))));
            }
            finally { Directory.Delete(folder, true); }
        }
    }

    [Theory, InlineData("slavic"), InlineData("medieval")]
    public void ModelsStayCheapAndGetCheaper(string style)
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var village = Village.Generate(new VillageRecipe { Seed = seed, Style = style, HomeModels = 8 }, 512);
            foreach (var m in village.Models)
            {
                for (int i = 1; i < m.Lods.Count; i++) Assert.True(m.Lods[i].Mesh.TriangleCount <= m.Lods[i - 1].Mesh.TriangleCount, $"{m.Name} LOD{i} is no cheaper");
                int limit = m.Kind == ModelKind.Building ? 1300 : 400;
                Assert.InRange(m.Lods[0].Mesh.TriangleCount, 2, limit);
                if (m.Kind == ModelKind.Building) Assert.InRange(m.Lods[2].Mesh.TriangleCount, 20, 330);
                Assert.All(m.Lods, l => CheckMesh(m.Name, l.Mesh));
            }
            Assert.All(village.Ground, g => CheckMesh("ground", g));
            Assert.InRange(village.Cost(0).Triangles, 10_000, 130_000);
            Assert.InRange(village.Cost(0).Batches, 10, 60);
        }
    }

    private static void CheckMesh(string name, MeshData mesh)
    {
        Assert.All(mesh.Indices, i => Assert.InRange(i, 0, mesh.Vertices.Length - 1));
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vertex a = mesh.Vertices[mesh.Indices[i]], b = mesh.Vertices[mesh.Indices[i + 1]], c = mesh.Vertices[mesh.Indices[i + 2]];
            var face = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            Assert.True(face.Length() > 1e-7f, $"{name} has an empty triangle");
            Assert.True(Vector3.Dot(face, a.Normal + b.Normal + c.Normal) > 0, $"{name} has a triangle facing the wrong way");
            Assert.All(new[] { a, b, c }, v => Assert.InRange(v.Normal.Length(), 0.99f, 1.01f));
            Assert.All(new[] { a, b, c }, v => Assert.InRange(v.Uv.Y, 0, 1));
        }
    }

    [Fact]
    public void GroundMeshHasNoCracksAndFollowsTheTerrain()
    {
        var terrain = Planner.Plan(new VillageRecipe { Seed = 3, Relief = 20 }).Terrain;
        foreach (float error in new[] { 0.05f, 0.5f })
        {
            var mesh = terrain.BuildMesh(error);
            // In a closed sheet every inner edge belongs to two triangles, and only border edges to one.
            var edges = new Dictionary<(int, int), int>();
            for (int i = 0; i < mesh.Indices.Length; i++)
            {
                int a = mesh.Indices[i], b = mesh.Indices[i % 3 == 2 ? i - 2 : i + 1];
                var key = (Math.Min(a, b), Math.Max(a, b));
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }
            foreach (var ((a, b), count) in edges)
            {
                Vector3 m = (mesh.Vertices[a].Position + mesh.Vertices[b].Position) / 2;
                bool border = MathF.Max(MathF.Abs(m.X), MathF.Abs(m.Z)) > terrain.Size / 2 - 0.01f;
                Assert.Equal(border ? 1 : 2, count);
            }
            var ground = new GroundMesh(mesh, terrain.Size);
            var rng = new Rng(1);
            float worst = 0;
            for (int i = 0; i < 3000; i++)
            {
                var p = new Vector2(rng.Signed(), rng.Signed()) * terrain.Size * 0.49f;
                worst = MathF.Max(worst, MathF.Abs(ground.HeightAt(p) - terrain.HeightAt(p)));
            }
            Assert.True(worst < error * 3, $"off by {worst:0.00} m with a limit of {error}");
        }
    }

    [Theory, InlineData(VillageLayout.Instanced), InlineData(VillageLayout.Merged)]
    public void ExportedFilesAreValidAndComplete(VillageLayout layout)
    {
        string folder = Path.Combine(Path.GetTempPath(), "badvillages-" + Guid.NewGuid());
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            // Commas as decimal separators must not reach the files.
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("pl-PL");
            var village = Village.Generate(new VillageRecipe { Seed = 5 }, 512);
            var files = Exporter.WriteVillage(village, folder, "Wólka: Górna/1", layout);
            files.AddRange(Exporter.WriteModels(village, Path.Combine(folder, "models"), [village.Plan.Catalog.Chapel]));
            for (int level = 0; level < 3; level++)
            {
                var gltf = Read(files[level]);
                int triangles = 0;
                foreach (var node in gltf["nodes"]!.AsArray())
                    if (node!["mesh"] is { } mesh)
                        triangles += (int)gltf["accessors"]![(int)gltf["meshes"]![(int)mesh]!["primitives"]![0]!["indices"]!]!["count"]! / 3;
                Assert.Equal(village.Cost(level).Triangles, triangles);
                Assert.Equal(2, gltf["materials"]!.AsArray().Count);
                foreach (var sampler in gltf["samplers"]!.AsArray()) Assert.Equal((int)sampler!["wrapS"]!, (int)sampler["wrapT"]!); // Godot smears the atlas otherwise
            }
            Assert.Equal(village.Recipe, VillageRecipe.FromJson(File.ReadAllText(files.Single(f => f.EndsWith(".village.json", StringComparison.Ordinal)))));
            Assert.NotNull(JsonNode.Parse(File.ReadAllText(files.Single(f => f.EndsWith(".layout.json", StringComparison.Ordinal)))));
            var chapel = Read(files.Single(f => f.EndsWith("Chapel_LOD0.glb", StringComparison.Ordinal)));
            Assert.True(File.Exists(Path.Combine(folder, "models", (string)chapel["images"]![0]!["uri"]!)));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
            Directory.Delete(folder, true);
        }

        static JsonNode Read(string path)
        {
            var bytes = File.ReadAllBytes(path);
            Assert.Equal("glTF"u8.ToArray(), bytes[..4]);
            Assert.Equal(bytes.Length, BitConverter.ToInt32(bytes, 8));
            int json = BitConverter.ToInt32(bytes, 12), data = BitConverter.ToInt32(bytes, 20 + json);
            var root = JsonNode.Parse(bytes.AsSpan(20, json))!;
            foreach (var view in root["bufferViews"]!.AsArray()) Assert.True((int)view!["byteOffset"]! % 4 == 0 && (int)view["byteOffset"]! + (int)view["byteLength"]! <= data);
            return root;
        }
    }

    [Fact]
    public void RecipesAreRepairedOrRefused()
    {
        Assert.Equal(320, VillageRecipe.FromJson("""{"size": 9999}""").Size);
        Assert.Throws<FormatException>(() => VillageRecipe.FromJson("""{"style": "martian"}"""));
        Assert.Throws<FormatException>(() => VillageRecipe.FromJson("""{"version": 99}"""));
        Assert.Throws<System.Text.Json.JsonException>(() => VillageRecipe.FromJson("""{"sise": 10}"""));
        Assert.All(VillageParameters.All, p => Assert.InRange(p.Get(new VillageRecipe()), p.Min, p.Max));
        Assert.Equal(VillageParameters.All.Count, VillageParameters.All.Select(p => p.Key).Distinct().Count());
    }

    /// <summary>Finds the triangle under a point.</summary>
    private sealed class GroundMesh
    {
        private const int Grid = 64;
        private readonly MeshData _mesh;
        private readonly float _size;
        private readonly List<int>[] _cells = [.. Enumerable.Range(0, Grid * Grid).Select(_ => new List<int>())];

        public GroundMesh(MeshData mesh, float size)
        {
            (_mesh, _size) = (mesh, size);
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                var c = Enumerable.Range(0, 3).Select(k => mesh.Vertices[mesh.Indices[i + k]].Position).ToArray();
                for (int z = Cell(c.Min(p => p.Z)); z <= Cell(c.Max(p => p.Z)); z++)
                    for (int x = Cell(c.Min(p => p.X)); x <= Cell(c.Max(p => p.X)); x++) _cells[z * Grid + x].Add(i);
            }
        }

        private int Cell(float v) => Math.Clamp((int)((v / _size + 0.5f) * Grid), 0, Grid - 1);

        public float HeightAt(Vector2 p)
        {
            foreach (int i in _cells[Cell(p.Y) * Grid + Cell(p.X)])
            {
                Vector3 a = _mesh.Vertices[_mesh.Indices[i]].Position, b = _mesh.Vertices[_mesh.Indices[i + 1]].Position, c = _mesh.Vertices[_mesh.Indices[i + 2]].Position;
                float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
                float u = ((b.Z - c.Z) * (p.X - c.X) + (c.X - b.X) * (p.Y - c.Z)) / d, v = ((c.Z - a.Z) * (p.X - c.X) + (a.X - c.X) * (p.Y - c.Z)) / d;
                if (u >= -1e-4f && v >= -1e-4f && u + v <= 1.0001f) return u * a.Y + v * b.Y + (1 - u - v) * c.Y;
            }
            throw new InvalidOperationException($"No ground under {p}.");
        }
    }

    /// <summary>The command line gives every setting an option of its own, beside these.</summary>
    [Fact]
    public void SettingKeysDoNotClashWithCommandLineOptions()
    {
        string[] taken = ["recipe", "name", "style", "seed", "landmark", "out", "views", "size-px", "lod", "mode", "layout", "models", "textures", "ground"];
        var keys = VillageParameters.All.Select(p => p.Key).ToList();
        Assert.Empty(keys.Intersect(taken));
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void SeedMapsAreRepeatableAndDiffer()
    {
        byte[] Map(ulong seed) => MapPainter.Paint(Planner.Plan(new VillageRecipe { Seed = seed }), 108).Pixels;
        Assert.Equal(Map(3), Map(3));
        Assert.NotEqual(Map(3), Map(4));
    }

    private static Land Hillside() => new([.. Enumerable.Range(0, 61 * 61).Select(i => 120 + i % 61 * 0.35f + 5 * MathF.Sin(i / 61 * 0.2f))]);

    [Fact]
    public void GivenLandKeepsItsBorders()
    {
        var land = Hillside();
        var recipe = new VillageRecipe { Seed = 4, Size = 240 };
        var plan = Planner.Plan(recipe, land);
        Assert.True(plan.Homes >= 6, $"only {plan.Homes} homes");
        float changed = 0;
        for (int i = 0; i <= Terrain.Cells; i++)
            for (int k = 0; k <= Terrain.Cells; k++)
            {
                var p = plan.Terrain.PointAt(i, k);
                float off = MathF.Abs(plan.Terrain[i, k] - land.HeightAt(p / recipe.Size + new System.Numerics.Vector2(0.5f)));
                changed = MathF.Max(changed, off);
                if (i is 0 or Terrain.Cells || k is 0 or Terrain.Cells) Assert.True(off < 0.001f, $"border off by {off} m");
            }
        Assert.True(changed > 0.1f, "the ground was not graded at all");
        var walk = new Walkability(plan);
        Assert.All(plan.Buildings, b => Assert.True(walk.CanReach(b)));
    }

    [Fact]
    public void LandFilesComeBackWithTheVillage()
    {
        string folder = Path.Combine(Path.GetTempPath(), "badvillages-" + Guid.NewGuid());
        try
        {
            var village = Village.Generate(new VillageRecipe { Seed = 4, Size = 240 }, 512, Hillside());
            var files = Exporter.WriteLand(village, folder, "Test", 256);
            var back = Land.Load(files[0]);
            Assert.Equal(61, back.Side);
            // What was placed stands on the ground that is handed back, as far as 1 m triangles can follow 4 m ones.
            foreach (var b in village.Plan.Buildings) Assert.Equal(village.Plan.Terrain.HeightAt(b.Foot), back.HeightAt(b.Foot / 240 + new System.Numerics.Vector2(0.5f)), 0.06f);
            var clearing = GroundPainter.Clearing(village.Plan);
            Assert.All(village.Plan.Buildings, b => Assert.True(clearing.Get((int)((b.Footprint.Center.X / 240 + 0.5f) * 256), (int)((b.Footprint.Center.Y / 240 + 0.5f) * 256)).X > 0.95f));
            Assert.Equal(0, clearing.Get(0, 0).X);
            Assert.Throws<FormatException>(() => new Land(new float[7]));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
