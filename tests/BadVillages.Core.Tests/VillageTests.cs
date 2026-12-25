using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace BadVillages.Core.Tests;

public class VillageTests
{
    /// <summary>The first styles over many seeds, plus the corners of the settings: steep, dense, tiny and sprawling.</summary>
    public static IEnumerable<object[]> Recipes()
    {
        foreach (var style in BuildingStyle.All)
            for (ulong seed = 1; seed <= 12; seed++) yield return [style.Id, seed, "default"];
        foreach (var style in Oldest)
            for (ulong seed = 1; seed <= 4; seed++)
                foreach (var kind in new[] { "steep", "dense", "small", "large", "flat" }) yield return [style.Id, seed, kind];
        foreach (var style in Oldest)
            foreach (var shape in new[] { "crossroads", "ring", "longgreen" })
            {
                for (ulong seed = 1; seed <= 8; seed++) yield return [style.Id, seed, shape];
                for (ulong seed = 1; seed <= 2; seed++)
                    foreach (var kind in new[] { "steep", "dense", "small", "large", "flat" }) yield return [style.Id, seed, shape + " " + kind];
            }
        for (ulong seed = 1; seed <= 12; seed++) yield return ["slavic", seed, "scribble"];
        foreach (var style in BuildingStyle.All)
            foreach (var place in new[] { "hamlet", "town" })
            {
                for (ulong seed = 1; seed <= 5; seed++) yield return [style.Id, seed, place];
                foreach (var kind in new[] { "steep", "dense", "small", "large", "flat", "street", "crossroads", "ring", "longgreen", "market", "stream", "scribble" })
                    for (ulong seed = 1; seed <= 2; seed++) yield return [style.Id, seed, place + " " + kind];
            }
        for (ulong seed = 1; seed <= 6; seed++) yield return ["medieval", seed, "market stream"];
        for (ulong seed = 1; seed <= 12; seed++) yield return ["medieval", seed, "scribble rows"];
        foreach (object[] row in StreamRecipes()) yield return row;
        foreach (object[] row in SeaRecipes()) yield return row;
    }

    /// <summary>The others differ in sizes and looks only, so they get by with fewer villages.</summary>
    private static IEnumerable<BuildingStyle> Oldest => BuildingStyle.All.Where(s => s.Id is "slavic" or "medieval");

    public static IEnumerable<object[]> StreamRecipes()
    {
        foreach (var style in Oldest)
            foreach (var shape in new[] { "street", "crossroads", "ring", "longgreen" })
            {
                for (ulong seed = 1; seed <= 8; seed++) yield return [style.Id, seed, shape + " stream"];
                for (ulong seed = 1; seed <= 2; seed++)
                    foreach (var kind in new[] { "steep", "dense", "small", "large", "flat" }) yield return [style.Id, seed, shape + " " + kind + " stream"];
            }
        for (ulong seed = 1; seed <= 16; seed++) yield return ["medieval", seed, "scribble stream"];
    }

    public static IEnumerable<object[]> SeaRecipes()
    {
        foreach (var style in BuildingStyle.All)
            for (ulong seed = 1; seed <= 4; seed++) yield return [style.Id, seed, "shore"];
        foreach (var kind in new[] { "shore steep", "shore dense", "shore small", "shore large", "shore flat", "shore stream", "town shore", "hamlet shore", "town market sea", "street sea", "crossroads stream sea", "ring sea", "longgreen stream sea" })
            for (ulong seed = 1; seed <= 4; seed++) yield return ["slavic", seed, kind];
        for (ulong seed = 1; seed <= 16; seed++) yield return ["medieval", seed, "scribble stream sea"];
        for (ulong seed = 1; seed <= 8; seed++) yield return ["viking", seed, "scribble island"];
        foreach (var style in BuildingStyle.All)
            for (ulong seed = 1; seed <= 2; seed++) yield return [style.Id, seed, "grod"];
        foreach (var kind in new[] { "grod steep", "grod dense", "grod small", "grod large", "grod flat", "grod stream", "town grod", "hamlet grod", "logs shore" })
            for (ulong seed = 3; seed <= 5; seed++) yield return ["slavic", seed, kind];
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, ulong, string), VillagePlan> Plans = new();

    /// <summary>Several tests look at the same villages, and none of them changes one.</summary>
    private static VillagePlan Plan(string style, ulong seed, string kind) => Plans.GetOrAdd((style, seed, kind), k => Planner.Plan(Recipe(k.Item1, k.Item2, k.Item3)));

    private static VillageRecipe Recipe(string style, ulong seed, string kind)
    {
        var r = new VillageRecipe { Style = style, Seed = seed };
        if (kind.EndsWith(" sea", StringComparison.Ordinal))
        {
            r = Recipe(style, seed, kind[..^4]);
            var rng = new Rng(seed * 191);
            // From one side to the other, over whatever is there.
            float turn = rng.Range(0, MathF.Tau), far = rng.Range(-20, 60);
            var coast = Enumerable.Range(0, 6).Select(i => Vector2.Transform(new Vector2(-150 + i * 60, far + rng.Signed() * 18), Matrix3x2.CreateRotation(turn)));
            return r.Sketch is { } lines ? r with { Sketch = lines.With(new SketchShape(SketchKind.Coast, coast)) } : r with { Sea = true };
        }
        if (kind == "scribble rows")
        {
            // Rows of houses dropped onto roads, ponds and hills, and sometimes into the sea.
            var rng = new Rng(seed * 311);
            var lines = Recipe(style, seed, seed % 3 == 0 ? "scribble stream sea" : "scribble").Sketch!;
            for (int k = 0; k < 2; k++)
            {
                var centre = new Vector2(rng.Signed(), rng.Signed()) * 65;
                lines = lines.With(new SketchShape(SketchKind.Rows, Enumerable.Range(0, 8).Select(i => centre + new Vector2(MathF.Cos(i * MathF.Tau / 8) * 1.4f, MathF.Sin(i * MathF.Tau / 8)) * rng.Range(18, 38))));
            }
            return r with { Shape = VillageShape.Drawn, Sketch = lines, Homes = 24, CityWall = seed % 2 == 0 ? CityWall.Timber : CityWall.None };
        }
        if (kind.StartsWith("logs ", StringComparison.Ordinal)) return Recipe(style, seed, kind[5..]) with { Paving = StreetPaving.Logs };
        if (kind == "scribble island")
            return Recipe(style, seed, "scribble") with { Sketch = Scribble(seed).With(new SketchShape(SketchKind.Coast, Enumerable.Range(0, 11).Select(i => new Vector2(MathF.Cos(i % 10 * MathF.Tau / 10), MathF.Sin(i % 10 * MathF.Tau / 10)) * (60 + 14 * Noise.Hash(i % 10, (int)seed, 5))))) };
        if (Enum.TryParse<Settlement>(kind.Split(' ')[0], true, out var place))
        {
            r = VillageRecipe.Usual(place) with { Style = style, Seed = seed };
            kind = kind.Contains(' ') ? kind[(kind.IndexOf(' ') + 1)..] : "default";
            if (kind == "stream") return r with { Stream = true };
        }
        if (kind.EndsWith(" stream", StringComparison.Ordinal))
        {
            r = Recipe(style, seed, kind[..^7]);
            if (r.Sketch is not { } drawn) return r with { Stream = true };
            // Streams drawn without a thought: over hills, through ponds, along roads, one into the other.
            var rng = new Rng(seed * 131);
            Vector2 Any() => new Vector2(rng.Signed(), rng.Signed()) * 100;
            var first = new SketchShape(SketchKind.Stream, [Any(), Any(), drawn.Of(SketchKind.Pond).First().ToArea().Centre, Any()]);
            return r with { Sketch = drawn.With(first).With(new SketchShape(SketchKind.Stream, [Any(), Any(), first.Points[1]])) };
        }
        var words = kind.Split(' ');
        if (Enum.TryParse<VillageShape>(words[0], true, out var shape)) (r, kind) = (r.Shaped(shape), words.Length > 1 ? words[1] : "default");
        return kind switch
        {
            "scribble" => r with { Shape = VillageShape.Drawn, Sketch = Scribble(seed) },
            "steep" => r with { Relief = 24, HillSize = 60, Roughness = 1.5f },
            "dense" => r with { Homes = 30, PlotWidth = 16, PlotDepth = 24, Spacing = 0.5f, Farms = 1, Fences = 1, Props = 1, Trees = 1 },
            "small" => r with { Size = VillageParameters.All.First(p => p.Key == "size").Min, Homes = 4 },
            "large" => r with { Size = 320, Homes = 30, StreetBend = 1, BuildingScale = 1.25f, RoofPitch = 1.3f, RoofSag = 2.5f },
            "flat" => r with { Relief = 0, Roughness = 0, StreetBend = 0 },
            _ => r,
        };
    }

    /// <summary>What a child would draw: roads crossing anywhere, a track, and areas dropped on top of them.</summary>
    private static Sketch Scribble(ulong seed)
    {
        var rng = new Rng(seed * 77);
        Vector2 Any(float reach) => new Vector2(rng.Signed(), rng.Signed()) * reach;
        SketchShape Line(SketchKind kind, int points) => new(kind, Enumerable.Range(0, points).Select(_ => Any(110)));
        SketchShape Blob(SketchKind kind, float radius)
        {
            var centre = Any(70);
            return new(kind, Enumerable.Range(0, 7).Select(i => centre + new Vector2(MathF.Cos(i * MathF.Tau / 7), MathF.Sin(i * MathF.Tau / 7)) * radius * rng.Range(0.6f, 1.3f)));
        }
        return new Sketch([Line(SketchKind.Road, 4), Line(SketchKind.Road, 3), Line(SketchKind.Track, 3), Blob(SketchKind.Green, 22), Blob(SketchKind.Pond, 11), Blob(SketchKind.Pond, 6)]);
    }

    [Theory, MemberData(nameof(Recipes))]
    public void BuildingsStandFreeAndMeetTheGround(string style, ulong seed, string kind)
    {
        var plan = Plan(style, seed, kind);
        // Scribbled roads on a small island may leave no room at all, as long as the notes say so.
        if (kind == "scribble island") Assert.True(plan.Homes > 0 || plan.Notes.Any(n => n.Contains("homes fit", StringComparison.Ordinal)), "no homes and no word about it");
        else Assert.True(plan.Homes >= (kind.StartsWith("scribble", StringComparison.Ordinal) ? 1 : 2), $"only {plan.Homes} homes");
        for (int i = 0; i < plan.Buildings.Count; i++)
            for (int j = i + 1; j < plan.Buildings.Count; j++)
                // Houses in a row stand wall to wall, but never inside each other.
                if (plan.Buildings[i].Plan.Name == "Rowhouse" && plan.Buildings[j].Plan.Name == "Rowhouse") Assert.False(plan.Buildings[i].Footprint.Grow(-0.005f).Overlaps(plan.Buildings[j].Footprint.Grow(-0.005f)), "two houses of a row overlap");
                else Assert.False(plan.Buildings[i].Footprint.Grow(plan.Buildings[i].Plan.Clearance / 2).Overlaps(plan.Buildings[j].Footprint.Grow(plan.Buildings[j].Plan.Clearance / 2)),
                    $"{plan.Buildings[i].Plan.Name} touches {plan.Buildings[j].Plan.Name}");

        // Checked against the triangles players see, not the height field they came from.
        var ground = new GroundMesh(plan.Terrain.BuildMesh(0.05f), plan.Terrain.Size);
        foreach (var b in plan.Buildings)
        {
            Assert.True(plan.Streets.SelectMany(s => s.Points).All(p => b.Footprint.Distance(p) > plan.Recipe.StreetWidth / 2), $"{b.Plan.Name} stands in the street");
            Assert.DoesNotContain(plan.Ponds, w => w.Shore.Touches(b.Footprint, 0.5f));
            Assert.All(b.Footprint.Samples(0.6f), p => Assert.False(plan.IsWet(p), $"{b.Plan.Name} stands in the water"));
            foreach (var p in b.Footprint.Samples(0.6f))
            {
                float h = ground.HeightAt(p);
                Assert.True(h < b.Floor, $"ground {h - b.Floor:0.00} m above the floor of {b.Plan.Name}");
                Assert.True(h > b.Floor - BuildingPlan.FoundationDepth, $"foundation of {b.Plan.Name} hangs {b.Floor - BuildingPlan.FoundationDepth - h:0.00} m in the air");
            }
            // The last step: neither a jump down nor buried.
            float drop = b.Floor - ground.HeightAt(b.Footprint.ToWorld(b.Plan.DoorX, b.Plan.DoorZ + b.ApproachLength + 0.1f));
            float covered = b.Approach is { } a ? -plan.Catalog.Models[a].Lods[0].Mesh.Vertices.Where(v => v.Normal.Y > 0.5f).Min(v => v.Position.Y) : b.Plan.Kind == BuildingKind.PostMill ? 0.75f : 0;
            Assert.InRange(drop - covered, -0.8f, 0.32f);
        }
    }

    [Theory, MemberData(nameof(Recipes))]
    public void EveryDoorIsReachableFromTheStreet(string style, ulong seed, string kind)
    {
        var plan = Plan(style, seed, kind);
        var walk = new Walkability(plan);
        foreach (var b in plan.Buildings) Assert.True(walk.CanReach(b), $"{b.Plan.Name} on plot {b.Plot} ({plan.Plots.First(p => p.Id == b.Plot).Kind}) cannot be reached");
    }

    [Theory, MemberData(nameof(Recipes))]
    public void NothingSolidOverlapsBuildingsOrBlocksTheStreet(string style, ulong seed, string kind)
    {
        var plan = Plan(style, seed, kind);
        foreach (var o in plan.Obstacles)
        {
            Assert.DoesNotContain(plan.Buildings, b => b.Footprint.Overlaps(o));
            Assert.All(plan.Streets, s => Assert.True(s.Closest(o.Center).Distance > plan.Recipe.StreetWidth / 2));
            Assert.False(plan.IsWet(o.Center) && plan.DeckAt(o.Center) is null, "something stands in the water");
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
                // There is only one tavern, and it is large.
                int limit = m.Plan?.Kind == BuildingKind.Tavern ? 1800 : m.Kind == ModelKind.Building ? 1300 : 400;
                Assert.InRange(m.Lods[0].Mesh.TriangleCount, 2, limit);
                if (m.Kind == ModelKind.Building) Assert.InRange(m.Lods[2].Mesh.TriangleCount, 20, 330);
                Assert.All(m.Lods, l => CheckMesh(m.Name, l.Mesh));
            }
            Assert.All(village.Ground, g => CheckMesh("ground", g));
            Assert.InRange(village.Cost(0).Triangles, 10_000, 130_000);
            Assert.InRange(village.Cost(0).Batches, 10, 60);
        }
    }

    internal static void CheckMesh(string name, MeshData mesh, bool atlas = true)
    {
        Assert.All(mesh.Indices, i => Assert.InRange(i, 0, mesh.Vertices.Length - 1));
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vertex a = mesh.Vertices[mesh.Indices[i]], b = mesh.Vertices[mesh.Indices[i + 1]], c = mesh.Vertices[mesh.Indices[i + 2]];
            var face = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            Assert.True(face.Length() > 1e-7f, $"{name} has an empty triangle");
            Assert.True(Vector3.Dot(face, a.Normal + b.Normal + c.Normal) > 0, $"{name} has a triangle facing the wrong way");
            Assert.All(new[] { a, b, c }, v => Assert.InRange(v.Normal.Length(), 0.99f, 1.01f));
            Assert.All(new[] { a, b, c }, v => Assert.True(!atlas || v.Uv.Y is >= 0 and <= 1, $"{name} leaves its band of the atlas"));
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

    [Theory, InlineData(VillageLayout.Instanced, VillageShape.Street), InlineData(VillageLayout.Merged, VillageShape.Street), InlineData(VillageLayout.Instanced, VillageShape.LongGreen), InlineData(VillageLayout.Merged, VillageShape.LongGreen), InlineData(VillageLayout.Instanced, VillageShape.Shore), InlineData(VillageLayout.Merged, VillageShape.Shore)]
    public void ExportedFilesAreValidAndComplete(VillageLayout layout, VillageShape shape)
    {
        string folder = Path.Combine(Path.GetTempPath(), "badvillages-" + Guid.NewGuid());
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            // Commas as decimal separators must not reach the files.
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("pl-PL");
            var village = Village.Generate(new VillageRecipe { Seed = 5, Shape = shape, Sketch = Scribble(5) }, 512);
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
                Assert.Equal(shape is VillageShape.LongGreen or VillageShape.Shore ? 3 : 2, gltf["materials"]!.AsArray().Count);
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
    internal sealed class GroundMesh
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
        string[] taken = ["recipe", "name", "style", "seed", "landmark", "trades", "out", "views", "size-px", "lod", "mode", "layout", "models", "textures", "ground", "land", "shape", "stream", "sea", "lighthouse", "moat", "machicolations", "streets", "interiors", "settlement", "material", "citywall", "castlewall", "houses", "detail", "yardfence", "farmfence", "chapelfence", .. Materials.Surfaces.Select(s => s.ToString().ToLowerInvariant())];
        var keys = VillageParameters.All.Select(p => p.Key).ToList();
        Assert.Empty(keys.Intersect(taken));
        Assert.Distinct(taken);
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void WaterStaysInItsPonds()
    {
        foreach (var shape in new[] { "longgreen", "longgreen steep", "scribble" })
            for (ulong seed = 1; seed <= 12; seed++)
            {
                var plan = Plan("slavic", seed, shape);
                if (shape != "scribble") Assert.Single(plan.Ponds);
                foreach (var pond in plan.Ponds)
                {
                    foreach (var p in pond.Shore.Points) if (plan.Terrain.Inside(p, 1)) Assert.True(plan.Terrain.HeightAt(p) > pond.Level, $"{shape} {seed}: the bank is {pond.Level - plan.Terrain.HeightAt(p):0.00} m under water");
                    Assert.Contains(pond.Shore.Points, p => plan.IsWet(Vector2.Lerp(p, pond.Shore.Centre, 0.5f)));
                }
                var water = WaterMesher.Build(plan);
                for (int i = 0; i < water.Indices.Length; i += 3)
                {
                    Vector3 a = water.Vertices[water.Indices[i]].Position, b = water.Vertices[water.Indices[i + 1]].Position, c = water.Vertices[water.Indices[i + 2]].Position;
                    Assert.True(Vector3.Cross(b - a, c - a).Y > -1e-3f, "water facing down");
                }
            }
    }

    [Theory, MemberData(nameof(SeaRecipes))]
    public void TheSeaHasAShoreAndPiersCanBeWalked(string style, ulong seed, string kind)
    {
        var plan = Plan(style, seed, kind);
        var t = plan.Terrain;
        var sea = plan.Sea;
        bool scribble = kind.StartsWith("scribble", StringComparison.Ordinal);
        if (sea is null) { Assert.True(scribble && plan.Notes.Any(n => n.Contains("coast", StringComparison.OrdinalIgnoreCase)), "no sea and no word about it"); return; }
        if (!scribble) Assert.NotEmpty(plan.Piers);

        float inner = t.Size / 2 - 1;
        for (float z = -inner; z <= inner; z += 2.5f)
            for (float x = -inner; x <= inner; x += 2.5f)
            {
                var p = new Vector2(x, z);
                float d = sea.Distance(p), h = t.HeightAt(p) - sea.Level;
                if (d < -5) Assert.True(h < 0, $"the seabed stands {h:0.00} m out of the water at {p}");
                if (d > 0.7f && plan.Watercourses.All(w => w.Distance(p) > 2) && plan.Ponds.All(w => w.Shore.Distance(p, 5) > 2)) Assert.True(h > 0, $"{-h:0.00} m under the sea at {p}, {d:0.0} m inland");
            }
        foreach (var p in plan.Streets.Concat(plan.Tracks).SelectMany(r => r.Points)) Assert.True(sea.Distance(p) > 1, $"a road in the sea at {p}");
        foreach (var w in plan.Watercourses) Assert.All(Enumerable.Range(0, w.Levels.Length), i => Assert.True(w.Levels[i] >= sea.Level - 1e-3f, "a stream below the sea"));
        var walk = new Walkability(plan);
        foreach (var pier in plan.Piers)
        {
            Assert.InRange(pier.Deck - t.HeightAt(pier.Root), 0.05f, 0.4f);
            Assert.All(pier.Area.Samples(0.5f), p => Assert.True(t.HeightAt(p) < pier.Deck, "sand on the planks"));
            Assert.True(walk.CanReach(pier.Area.ToWorld(0, pier.Area.Half.Y - 1)), "nobody gets to the end of the pier");
            var mesh = plan.Catalog.Models[pier.Model].Lods[0].Mesh;
            Assert.All(pier.Area.Samples(1), p => Assert.True(t.HeightAt(p) > pier.Deck + mesh.Bounds.Min.Y, "the posts do not reach the ground"));
        }
        // Boats float or lie on the ground, and never in each other or in a pier.
        foreach (var boat in plan.Instances.Where(i => plan.Catalog.Models[i.Model].Name.Contains("boat", StringComparison.OrdinalIgnoreCase)))
        {
            var at = new Vector2(boat.Position.X, boat.Position.Z);
            Assert.Null(plan.DeckAt(at));
            if (sea.Distance(at) < 0) Assert.True(sea.Level - t.HeightAt(at) > 0.35f, "aground");
            else Assert.InRange(boat.Position.Y - t.HeightAt(at), 0, 0.6f);
        }
        foreach (var hut in plan.Buildings.Where(b => b.Plan.Kind == BuildingKind.FishingHut)) Assert.True(sea.Distance(hut.Foot) < sea.Distance(hut.Footprint.Center), "a hut with its back to the sea");
        var water = WaterMesher.Build(plan);
        for (int i = 0; i < water.Indices.Length; i += 3)
        {
            Vector3 a = water.Vertices[water.Indices[i]].Position, b = water.Vertices[water.Indices[i + 1]].Position, c = water.Vertices[water.Indices[i + 2]].Position;
            Assert.True(Vector3.Cross(b - a, c - a).Y > -1e-3f, "water facing down");
        }
    }

    [Theory, InlineData("slavic"), InlineData("viking"), InlineData("mudhuts")]
    public void WhatLiesOnTheShoreIsCheap(string style)
    {
        var plan = Plan(style, 1, "shore");
        string[] names = ["Rowboat", "FishingBoat", "NetRack", "FishRack", "NetPile", "LobsterPots", "FishCrates", "Anchor", "PortDog", "Pier", "FishingHut"];
        foreach (var name in names) Assert.Contains(plan.Catalog.Models, m => m.Name.StartsWith(name, StringComparison.Ordinal));
        foreach (var model in plan.Catalog.Models.Where(m => names.Any(n => m.Name.StartsWith(n, StringComparison.Ordinal))))
        {
            Assert.All(model.Lods, l => CheckMesh(model.Name, l.Mesh));
            for (int i = 1; i < model.Lods.Count; i++) Assert.True(model.Lods[i].Mesh.TriangleCount < model.Lods[i - 1].Mesh.TriangleCount, $"{model.Name} LOD{i} is no cheaper");
            Assert.True(model.Lods[0].Mesh.TriangleCount <= (model.Name.StartsWith("Pier", StringComparison.Ordinal) ? 2600 : 1300), $"{model.Name}: {model.Lods[0].Mesh.TriangleCount}");
        }
    }

    [Fact]
    public void ACoastIsDrawnOnceAndMakesSeaOrIsland()
    {
        SketchShape Coast(params float[] xy) => new(SketchKind.Coast, Enumerable.Range(0, xy.Length / 2).Select(i => new Vector2(xy[2 * i], xy[2 * i + 1])));
        var first = Coast(-100, 40, 0, 50, 100, 40);
        var second = Coast(-30, -60, 30, -62); // stops short of the border on both sides
        var sketch = Sketch.Empty.With(first).With(second);
        Assert.Same(second, sketch.Coast);
        Assert.Throws<FormatException>(() => new Sketch([first, second]));

        var sea = Sea.From(second, 200, out _)!;
        Assert.True(sea.Distance(new(0, -90)) < -20 && sea.Distance(new(0, 0)) > 50);
        Assert.Equal(200, sea.Coast.Length, 3f);
        var island = Sea.From(Coast(-60, -60, 60, -60, 60, 60, -60, 60, -60, -60), 200, out _)!;
        Assert.True(island.Distance(Vector2.Zero) > 40 && island.Distance(new(-95, 0)) < 0 && island.Distance(new(95, 95)) < 0);
        Assert.InRange(island.Area.Area, 200 * 200 * 0.5f, 200 * 200 * 0.8f);
        Assert.Null(Sea.From(Coast(-100, 0, 60, 60, 60, -60, -60, 60, 0, 100), 200, out var problem));
        Assert.Contains("crosses itself", problem, StringComparison.Ordinal);

        // Roads lose what lies in the water, and only that.
        var pieces = sea.OnLand(new Polyline([new(0, 90), new(0, -90)]), 5).ToList();
        var road = Assert.Single(pieces);
        Assert.InRange(road.Length, 140, 160);
    }

    [Theory, MemberData(nameof(StreamRecipes))]
    public void StreamsFallAndBridgesMeetTheRoad(string style, ulong seed, string kind)
    {
        var plan = Plan(style, seed, kind);
        var t = plan.Terrain;
        bool scribble = kind.StartsWith("scribble", StringComparison.Ordinal);
        if (!scribble)
        {
            Assert.Single(plan.Watercourses);
            Assert.NotEmpty(plan.Bridges);
        }
        foreach (var w in plan.Watercourses)
            for (int i = 0; i < w.Levels.Length; i++)
            {
                if (i > 0) Assert.True(w.Levels[i] <= w.Levels[i - 1] + 1e-4f, "water flowing uphill");
                var (p, along) = w.Line.At(w.Line.Length * i / (w.Levels.Length - 1));
                var side = new Vector2(-along.Y, along.X) * (w.Width / 2 + 1.1f);
                foreach (var q in new[] { p + side, p - side })
                    if (t.Inside(q, 1) && plan.Ponds.All(o => o.Shore.Distance(q, 5) >= 2) && plan.Watercourses.All(o => o.Distance(q) >= 1)) Assert.True(t.HeightAt(q) > w.Levels[i], $"the bank is {w.Levels[i] - t.HeightAt(q):0.00} m under water");
                if (!scribble && t.Inside(p, 2)) Assert.True(plan.IsWet(p), $"dry bed at {p}");
            }
        foreach (var b in plan.Bridges)
        {
            foreach (int end in new[] { 1, -1 })
                Assert.InRange(b.Deck - t.HeightAt(b.Area.ToWorld(0, end * (b.Area.Half.Y + 0.2f))), -0.15f, 0.35f);
            var under = b.Area.Samples(0.5f).Select(plan.WaterOver).Where(l => l is not null).ToList();
            Assert.True(under.Count > 0, "a bridge without water");
            Assert.True(b.Deck - under.Max() > 0.9f, $"only {b.Deck - under.Max():0.00} m between bridge and water");
            var mesh = plan.Catalog.Models[b.Model].Lods[0].Mesh;
            Assert.All(b.Area.Samples(1), p => Assert.True(t.HeightAt(p) > b.Deck + mesh.Bounds.Min.Y, "a bridge's foot hangs in the air"));
        }
        // No road runs through water, except over a bridge.
        foreach (var p in plan.Streets.Concat(plan.Tracks).SelectMany(r => r.Points)) Assert.True(!plan.IsWet(p) || plan.BridgeAt(p) is not null, $"a road under water at {p}");
        foreach (var model in plan.Catalog.Models.Where(m => m.Name.StartsWith("Bridge", StringComparison.Ordinal) || m.Name is "WaterWheel" or "Watermill"))
        {
            Assert.All(model.Lods, l => CheckMesh(model.Name, l.Mesh));
            for (int i = 1; i < 3; i++) Assert.True(model.Lods[i].Mesh.TriangleCount < model.Lods[i - 1].Mesh.TriangleCount);
            if (model.Name != "Watermill") Assert.InRange(model.Lods[0].Mesh.TriangleCount, 40, 420);
        }
        foreach (var mill in plan.Buildings.Where(b => b.Plan.Kind == BuildingKind.WaterMill))
        {
            var wheel = Assert.Single(plan.Instances, i => plan.Catalog.Models[i.Model].Name == "WaterWheel");
            var hub = new Vector2(wheel.Position.X, wheel.Position.Z);
            Assert.InRange(wheel.Position.Y - plan.WaterOver(hub)!.Value, 1, BuildingMesher.WheelRadius);
            Assert.InRange(mill.Footprint.Distance(hub), 0.8f, 2.6f);
            // Turning like the viewer turns it, its lower edge goes with the stream.
            var stream = plan.Watercourses.MinBy(w => w.Closest(hub).Distance)!;
            var push = Vector3.Transform(Vector3.UnitX, wheel.Rotation);
            Assert.True(Vector2.Dot(new Vector2(push.X, push.Z), stream.Line.At(stream.Closest(hub).Along).Tangent) > 0.8f, "the wheel turns against the water");
        }
    }

    [Fact]
    public void MostStreamsGetAWatermill()
    {
        var rows = StreamRecipes().Where(r => !((string)r[2]).StartsWith("scribble", StringComparison.Ordinal)).ToList();
        int mills = rows.Count(r => Plan((string)r[0], (ulong)r[1], (string)r[2]).Buildings.Any(b => b.Plan.Kind == BuildingKind.WaterMill));
        Assert.True(mills > rows.Count * 0.85f, $"only {mills} of {rows.Count}");
        Assert.DoesNotContain(Planner.Plan(new VillageRecipe { Stream = true, Landmark = Landmark.Chapel }).Buildings, b => b.Plan.Kind == BuildingKind.WaterMill);
    }

    [Fact]
    public void WaterCoversEachSpotOnce()
    {
        foreach (var kind in new[] { "street stream", "scribble stream" })
            for (ulong seed = 1; seed <= 8; seed++)
            {
                var plan = Plan("slavic", seed, kind);
                var water = WaterMesher.Build(plan);
                CheckMesh("water", water, false);
                var rng = new Rng(seed);
                int doubled = 0, wet = 0;
                for (int k = 0; k < 4000; k++)
                {
                    var p = new Vector2(rng.Signed(), rng.Signed()) * 98;
                    if (!plan.IsWet(p)) continue;
                    wet++;
                    int layers = 0;
                    for (int i = 0; i < water.Indices.Length; i += 3)
                    {
                        Vector2 At(int c) => new(water.Vertices[water.Indices[i + c]].Position.X, water.Vertices[water.Indices[i + c]].Position.Z);
                        Vector2 a = At(0), b = At(1), c = At(2);
                        float Side(Vector2 u, Vector2 v) => (v.X - u.X) * (p.Y - u.Y) - (v.Y - u.Y) * (p.X - u.X);
                        if (Side(a, b) <= 0 && Side(b, c) <= 0 && Side(c, a) <= 0) layers++;
                    }
                    if (layers > 1) doubled++;
                    Assert.True(layers > 0 || plan.Watercourses.Any(w => w.Distance(p) is > -0.5f and < 1) || plan.Ponds.Any(w => MathF.Abs(w.Shore.Distance(p)) < 1), $"no water at {p}");
                }
                // A scribble may turn back so sharply that its water folds over itself.
                Assert.True(doubled <= wet * (kind.StartsWith("scribble", StringComparison.Ordinal) ? 0.1f : 0.02f) + 1, $"{kind} {seed}: {doubled} of {wet} spots are covered twice");
            }
    }

    [Fact]
    public void AreasFillCompletely()
    {
        // A bent shape, drawn both ways around.
        Vector2[] corners = [new(0, 0), new(10, 0), new(10, 10), new(6, 10), new(6, 4), new(4, 4), new(4, 10), new(0, 10)];
        foreach (var points in new[] { corners, [.. corners.Reverse()] })
        {
            var area = new Polygon(points);
            Assert.Equal(88, area.Area, 0.01f);
            var t = area.Triangulate();
            float sum = 0;
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector2 a = points[t[i]], b = points[t[i + 1]], c = points[t[i + 2]];
                sum -= ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2;
            }
            Assert.Equal(88, sum, 0.01f);
            Assert.True(area.Contains(new(2, 8)) && !area.Contains(new(5, 8)));
            Assert.Equal(-1, area.Distance(new(1, 5)), 0.001f);
        }
    }

    [Fact]
    public void SketchesSurviveSavingAndBadOnesAreRefused()
    {
        var recipe = new VillageRecipe { Shape = VillageShape.Drawn, Sketch = Scribble(3) };
        Assert.Equal(recipe, VillageRecipe.FromJson(recipe.ToJson()));
        Assert.NotEqual(recipe, recipe with { Sketch = Scribble(4) });
        Assert.DoesNotContain("sketch", new VillageRecipe().ToJson());
        foreach (var bad in new[] { """[{"kind":"road","points":[1,2]}]""", """[{"kind":"river","points":[1,2,30,4]}]""", """[{"kind":"road","points":[1,2,3]}]""", """[{"kind":"green","points":[1,2,30,4]}]""", """[null]""" })
            Assert.ThrowsAny<FormatException>(() => VillageRecipe.FromJson($$"""{"shape":"drawn","sketch":{{bad}}}"""));
    }

    [Fact]
    public void AStrokeBecomesAFewPointsCloseToTheHand()
    {
        var rng = new Rng(4);
        var wave = Enumerable.Range(0, 200).Select(i => new Vector2(i - 100, 20 * MathF.Sin(i / 25f)) + new Vector2(rng.Signed(), rng.Signed()) * 0.6f).ToList();
        var road = SketchShape.Freehand(SketchKind.Road, wave);
        Assert.InRange(road.Points.Count, 6, 30);
        var line = road.ToLine();
        Assert.All(wave, p => Assert.True(line.Closest(p).Distance < 3));
        var circle = Enumerable.Range(0, 60).Select(i => new Vector2(MathF.Cos(i * 0.103f), MathF.Sin(i * 0.103f)) * 30).ToList();
        Assert.True(SketchShape.Freehand(SketchKind.Road, circle).IsLoop);
        Assert.InRange(SketchShape.Freehand(SketchKind.Pond, circle).ToArea().Area, 2400, 3000);
        Assert.Throws<FormatException>(() => SketchShape.Freehand(SketchKind.Road, [new(1, 1), new(1.1f, 1)]));
    }

    [Fact]
    public void AnEmptyOrStrangeSketchStillMakesAVillage()
    {
        var recipe = new VillageRecipe { Shape = VillageShape.Drawn };
        var empty = Village.Generate(recipe, 512);
        Assert.Empty(empty.Plan.Buildings);
        Assert.NotEmpty(empty.Plan.Notes);
        _ = Exporter.LayoutJson(empty);
        SketchShape road = new(SketchKind.Road, [new(-90, 0), new(90, 5)]), pond = new(SketchKind.Pond, [new(-20, -20), new(20, 20), new(20, -20), new(-20, 20)]), far = new(SketchKind.Green, [new(500, 500), new(520, 500), new(500, 520)]);
        Sketch[] all = [new([pond]), new([road, road]), new([road, pond]), new([road, far]), new([new(SketchKind.Track, road.Points)]), new([new(SketchKind.Road, [new(0, 0), new(1, 0)])]),
            new([new(SketchKind.Road, [new(-300, 0), new(300, 0)])]), new([road, new(SketchKind.Stream, road.Points)]), new([new(SketchKind.Stream, road.Points)]), new([road, new(SketchKind.Stream, [new(0, -20), new(20, 0), new(0, 20), new(-20, 0), new(0, -20)])]), new([new(SketchKind.Road, [new(0, -20), new(20, 0), new(0, 20), new(-20, 0), new(0, -20)])])];
        foreach (var sketch in all)
        {
            var village = Village.Generate(recipe with { Sketch = sketch }, 512);
            var walk = new Walkability(village.Plan);
            Assert.All(village.Plan.Buildings, b => Assert.True(walk.CanReach(b)));
        }
    }

    /// <summary>Taking over a ready-made shape by hand must not change it under the user's eyes.</summary>
    [Fact]
    public void ASketchTakenOverByHandGivesTheSameVillage()
    {
        foreach (var shape in new[] { VillageShape.Crossroads, VillageShape.Ring, VillageShape.LongGreen, VillageShape.Grod })
        {
            var recipe = new VillageRecipe { Seed = 6 }.Shaped(shape);
            var plan = Planner.Plan(recipe);
            var again = Planner.Plan(recipe with { Shape = VillageShape.Drawn, Sketch = plan.Sketch });
            Assert.Equal(plan.Buildings.Select(b => (b.Footprint, b.Floor)), again.Buildings.Select(b => (b.Footprint, b.Floor)));
            Assert.Equal(plan.Instances, again.Instances);
            var wet = Planner.Plan(recipe with { Stream = true });
            Assert.Equal(wet.Instances, Planner.Plan(recipe with { Shape = VillageShape.Drawn, Sketch = wet.Sketch }).Instances);
        }
        var street = Planner.Plan(new VillageRecipe { Seed = 6 });
        var drawn = Planner.Plan(new VillageRecipe { Seed = 6, Shape = VillageShape.Drawn, Sketch = street.Sketch });
        Assert.InRange(drawn.Homes, street.Homes - 2, street.Homes + 2);
        Assert.All(drawn.Streets[0].Points, p => Assert.True(street.Streets[0].Closest(p).Distance < 1.5f));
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
