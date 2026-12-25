using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace BadVillages.Core.Tests;

/// <summary>What a game is told about loose things, so that it can put others in their place.</summary>
public class PropTests
{
    [Fact]
    public void EveryPieceOfFurnitureSaysWhatItIs()
    {
        Assert.All(Props.Types, t => Assert.Matches(new Regex("^[a-z]+(_[a-z]+)*$"), t));
        foreach (var kind in Furniture.All)
        {
            var prop = Props.Of(kind);
            var size = Props.SizeOf(kind);
            Assert.Contains(prop.Type, Props.Types);
            Assert.NotEmpty(prop.Tags);
            Used(kind.Name, prop, size, Furniture.Mesh(kind.Name));
        }
    }

    [Fact]
    public void EveryLooseThingOutdoorsSaysWhatItIs()
    {
        // Rows of vegetables belong to the garden, boats float, and nobody replaces a dog.
        var others = new Regex("^(Crops|PortDog|Rowboat[AB]|FishingBoat[AB]|CargoShip[AB])$");
        foreach (var style in BuildingStyle.All)
        {
            var catalog = new Catalog(new VillageRecipe { Style = style.Id }.Checked(), style);
            catalog.NeedShore();
            catalog.NeedDrill();
            foreach (string cargo in new[] { "CargoCrates", "CargoBarrels", "CargoSacks", "CargoTimber" }) catalog.Cargo(cargo);
            foreach (string extra in style.Clutter ?? []) catalog.Extra(extra);
            for (int color = 0; color < 3; color++) catalog.Stall(color);
            foreach (var model in catalog.Models)
            {
                var prop = Props.Of(model, style);
                Assert.True(prop is not null == (model.Kind == ModelKind.Prop && !others.IsMatch(model.Name)), $"{style.Id}: {model.Name}");
                if (prop is null) continue;
                Assert.Contains(prop.Type, Props.Types);
                Used(model.Name, prop, Props.SizeOf(model), model.Lods[0].Mesh);
            }
        }
    }

    /// <summary>People sit on seats and light comes from flames, all inside the room the thing has.</summary>
    private static void Used(string name, PropInfo prop, Vector3 size, MeshData mesh)
    {
        Assert.True(size is { X: > 0.05f, Y: > 0.02f, Z: > 0.05f }, $"{name}: {size}");
        foreach (var use in prop.Uses)
        {
            Assert.True(MathF.Abs(use.At.X) <= size.X / 2 + 0.01f && MathF.Abs(use.At.Z) <= size.Z / 2 + 0.01f && use.At.Y >= 0 && use.At.Y <= size.Y + 0.02f, $"{name}: {use} is outside {size}");
            if (use.Facing is { } facing) Assert.Equal(1, facing.Length(), 3);
            if (use.Kind is "sit" or "sleep") Assert.True(mesh.Vertices.Any(v => MathF.Abs(v.Position.Y - use.At.Y) < 0.03f), $"{name}: nothing to {use.Kind} on");
            if (use.Kind is "light") Assert.True(mesh.Vertices.Any(v => Vector3.Distance(v.Position, use.At) < 0.22f), $"{name}: no flame at {use.At}");
        }
    }

    public static IEnumerable<object[]> Looks() => from style in BuildingStyle.All from detail in new[] { HouseDetail.Flat, HouseDetail.Wonky } select new object[] { style.Id, detail };

    [Theory, MemberData(nameof(Looks))]
    public void AFireOnItsOwnLeavesTheRestAsItWas(string style, HouseDetail detail)
    {
        var look = BuildingStyle.Find(style);
        var recipe = new VillageRecipe { Style = style, Seed = 5, Detail = detail, HomeModels = 4 };
        int fires = 0;
        foreach (var model in new Catalog(recipe, look).Models.Where(m => m.Plan is { } p && InteriorPlan.Fits(p)))
        {
            var interior = Interior.Build(model.Plan!, look, 9);
            var (parts, fire) = interior.Loose;
            Assert.Equal(interior.Plan.Hearth is not null, fire is not null);
            if (fire is null) { Assert.Same(interior.Parts, parts); continue; }
            fires++;
            Assert.Equal(interior.Parts.Skip(1).Select(p => p.Mesh.Vertices), parts.Skip(1).Select(p => p.Mesh.Vertices));
            VillageTests.CheckMesh(model.Name, fire.Mesh);
            // Put back where it stands, it fills the gap to the corner.
            var together = parts[0].Mesh.Vertices.Select(v => v.Position).Concat(fire.Mesh.Vertices.Select(v => Vector3.Transform(v.Position, fire.Rotation) + fire.Position)).Select(Key).Order().ToList();
            Assert.Equal(interior.Parts[0].Mesh.Vertices.Length, together.Count);
            var known = interior.Parts[0].Mesh.Vertices.Select(v => v.Position).ToList();
            var grid = known.Select(Key).ToHashSet();
            Assert.True(together.All(k => Near(k).Any(grid.Contains)), $"{model.Name}: the fire is not where it was");
            if (fire.Chimney is not { } chimney) continue;
            // The stack goes on above it.
            Assert.Equal(1, MathF.Abs(Vector3.Transform(Vector3.UnitZ, fire.Rotation).Length()), 3);
            var top = Vector3.Transform(chimney.At, fire.Rotation) + fire.Position;
            var want = interior.At(new(interior.Plan.Hearth!.ChimneyX, 0), interior.Plan.Hall.WallHeight - (interior.Plan.OpenRoof ? 0 : 0.1f));
            Assert.True(Vector3.Distance(top, want) < 0.01f, $"{model.Name}: the chimney is at {want}, not {top}");
            Assert.Equal("fire", Assert.Single(fire.Prop.Uses).Kind);
            Assert.Contains(fire.Prop.Type, Props.Types);
            // It is open to the front: from the flames out into the room nothing is in the way.
            if (detail == HouseDetail.Flat) Assert.False(InteriorTests.Blocked([fire.Mesh], fire.Prop.Uses[0].At + new Vector3(0, 0.12f, 0.3f), fire.Prop.Uses[0].At + new Vector3(0, 0.12f, 1.5f)), $"{model.Name}: the fire looks at a wall");
        }
        Assert.True(fires > 0);

        static (int, int, int) Key(Vector3 p) => ((int)MathF.Round(p.X * 100), (int)MathF.Round(p.Y * 100), (int)MathF.Round(p.Z * 100));
        static IEnumerable<(int, int, int)> Near((int X, int Y, int Z) k) => from x in new[] { 0, -1, 1 } from y in new[] { 0, -1, 1 } from z in new[] { 0, -1, 1 } select (k.X + x, k.Y + y, k.Z + z);
    }

    [Theory, InlineData("medieval", VillageShape.Street), InlineData("viking", VillageShape.Street), InlineData("slavic", VillageShape.Castle)]
    public void SlotsKeepEveryPlaceAndNothingInIt(string style, VillageShape shape)
    {
        string folder = Path.Combine(Path.GetTempPath(), "badvillages-" + Guid.NewGuid());
        try
        {
            var village = Village.Generate(new VillageRecipe { Seed = 3, Style = style, Shape = shape }, 512);
            var all = Enumerable.Range(0, village.Models.Count).ToList();
            var full = Exporter.WriteInteriors(village, Path.Combine(folder, "full"), all);
            var slots = Exporter.WriteInteriors(village, Path.Combine(folder, "slots"), all, true);
            var types = new HashSet<string>();
            foreach (var (a, b) in full.Zip(slots).Skip(2))
            {
                Assert.True(new FileInfo(b).Length <= new FileInfo(a).Length);
                var (whole, bare) = (Json(a), Json(b));
                Assert.True((bool)bare["nodes"]![0]!["extras"]!["slots"]!);
                Assert.Equal(whole["nodes"]!.AsArray().Count, bare["nodes"]!.AsArray().Count);
                var seeds = new HashSet<int>();
                foreach (var (x, y) in whole["nodes"]!.AsArray().Zip(bare["nodes"]!.AsArray()))
                {
                    Assert.Equal((string)x!["name"]!, (string)y!["name"]!);
                    if (x["extras"]?["prop"] is not { } prop) { Assert.Equal(x["mesh"] is null, y["mesh"] is null); continue; }
                    Assert.True(x["mesh"] is not null && y["mesh"] is null && x["scale"] is null);
                    Assert.True(JsonNode.DeepEquals(prop, y["extras"]!["prop"]) && JsonNode.DeepEquals(x["translation"], y["translation"]) && JsonNode.DeepEquals(x["rotation"], y["rotation"]));
                    Assert.Equal("floor", (string)prop["mount"]!);
                    Assert.Equal(3, prop["size"]!.AsArray().Count);
                    Assert.Contains(style, prop["tags"]!.AsArray().Select(t => (string)t!));
                    Assert.True(seeds.Add((int)prop["seed"]!), "two pieces share a seed");
                    types.Add((string)prop["type"]!);
                }
            }
            Assert.Contains("bed", types);
            Assert.Contains(style switch { "viking" => "fire_pit", "slavic" => "wall_fireplace", _ => "fireplace" }, types);
        }
        finally { Directory.Delete(folder, true); }

        static JsonNode Json(string file) { var bytes = File.ReadAllBytes(file); return JsonNode.Parse(bytes.AsSpan(20, BitConverter.ToInt32(bytes, 12)))!; }
    }

    [Fact]
    public void TheLayoutTellsLooseThingsFromTheRest()
    {
        var village = Village.Generate(new VillageRecipe { Seed = 4, Style = "japanese" }, 512);
        var objects = JsonNode.Parse(Exporter.LayoutJson(village))!["objects"]!.AsArray();
        foreach (var o in objects)
        {
            var model = village.Models[village.Plan.Catalog[(string)o!["model"]!]];
            Assert.Equal(Props.Of(model, village.Plan.Style) is not null, o["prop"] is not null);
        }
        Assert.Contains(objects, o => (string?)o!["prop"]?["type"] == "stone_lantern");
        Assert.Contains(objects, o => (string)o!["model"]! == "HouseA" && o["prop"] is null);
    }
}
