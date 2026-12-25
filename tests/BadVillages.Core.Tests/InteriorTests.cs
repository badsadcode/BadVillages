using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace BadVillages.Core.Tests;

public class InteriorTests
{
    /// <summary>Every kind of building in every style, at the sizes and roof angles a recipe can ask for.</summary>
    public static IEnumerable<object[]> Looks()
    {
        foreach (var style in BuildingStyle.All)
            foreach (float scale in new[] { 0.8f, 1, 1.25f })
                for (ulong seed = 1; seed <= 12; seed++) yield return [style.Id, scale, seed];
    }

    private static IEnumerable<Interior> Interiors(string style, float scale, ulong seed)
    {
        var recipe = new VillageRecipe { Style = style, Seed = seed, BuildingScale = scale, HomeModels = 8, RoofPitch = 0.7f + seed % 3 * 0.3f, RoofSag = seed % 4 * 0.8f };
        var look = BuildingStyle.Find(style);
        return new Catalog(recipe, look).Models.Where(m => m.Plan is { } p && InteriorPlan.Fits(p)).Select((m, i) => Interior.Build(m.Plan!, look, seed * 100 + (ulong)i));
    }

    [Theory, MemberData(nameof(Looks))]
    public void EveryRoomAndEveryThingInItCanBeReached(string style, float scale, ulong seed)
    {
        foreach (var plan in Interiors(style, scale, seed).Select(i => i.Plan))
        {
            string name = plan.Building.Name;
            Assert.Equal(plan.Hall.Storeys > 1, plan.Stair is not null);
            for (int storey = 0; storey < plan.Hall.Storeys; storey++)
            {
                var walk = new RoomWalk(plan, storey, storey == 0 ? plan.Door : plan.Stair!.Head);
                Assert.True(walk.Near(storey == 0 ? plan.Door : plan.Stair!.Head, 0.1f), $"{name}: no room to arrive on storey {storey}");
                if (storey == 0 && plan.Stair is { } stair) Assert.True(walk.Near(stair.Foot), $"{name}: the stair cannot be reached");
                foreach (var room in plan.Rooms.Where(r => r.Storey == storey))
                {
                    int spots = (from x in Enumerable.Range(1, 19) from z in Enumerable.Range(1, 19) select new Vector2(room.Area.MinX + room.Area.Width * x / 20, room.Area.MinZ + room.Area.Depth * z / 20)).Count(p => walk.Near(p, 0.05f));
                    Assert.True(spots > 5, $"{name}: the {room.Use} is shut off");
                }
                foreach (var f in plan.Furnishings.Where(f => f.Storey == storey)) Assert.True(walk.Near(f.Use), $"{name}: nobody gets to the {f.Model}");
            }
        }
    }

    [Theory, MemberData(nameof(Looks))]
    public void RoomsAreFurnishedAndNothingOverlaps(string style, float scale, ulong seed)
    {
        foreach (var plan in Interiors(style, scale, seed).Select(i => i.Plan))
        {
            string name = plan.Building.Name;
            for (int storey = 0; storey < plan.Hall.Storeys; storey++)
            {
                var solids = plan.Solids(storey).ToList();
                var rooms = plan.Rooms.Where(r => r.Storey == storey).ToList();
                for (int i = 0; i < solids.Count; i++)
                    for (int j = i + 1; j < solids.Count; j++) Assert.False(solids[i].Overlaps(solids[j]), $"{name}: things stand in each other");
                for (int i = 0; i < rooms.Count; i++)
                    for (int j = i + 1; j < rooms.Count; j++) Assert.False(rooms[i].Area.Overlaps(rooms[j].Area), $"{name}: rooms overlap");
                foreach (var way in plan.Doorways().Where(d => d.Storey == storey)) Assert.DoesNotContain(solids, s => s.Overlaps(way.Area));
                foreach (var f in plan.Furnishings.Where(f => f.Storey == storey)) Assert.Contains(rooms, r => r.Area.Contains(f.Area));
            }
            if (plan.Building.Kind == BuildingKind.House)
            {
                Assert.Contains(plan.Furnishings, f => Furniture.Get(f.Model).Is("Bed"));
                Assert.True(plan.Hearth is { } h && h.Area.Grow(0.01f).Contains(Rect.Around(new Vector2(plan.Hall.ChimneyX ?? 0, 0), new Vector2(0.36f))), $"{name}: the hearth is not under the chimney");
            }
            Assert.True(plan.Furnishings.Count >= 3, $"{name} is empty");
        }
    }

    [Theory, MemberData(nameof(Looks))]
    public void DoorsAndWindowsAreRealHoles(string style, float scale, ulong seed)
    {
        foreach (var interior in Interiors(style, scale, seed))
        {
            var plan = interior.Plan;
            var hall = plan.Hall;
            var shell = interior.Parts.Select(p => p.Mesh).ToList();
            foreach (var o in hall.Openings.Where(o => o.Kind is OpeningKind.Door or OpeningKind.BarnDoor or OpeningKind.Window or OpeningKind.ShutteredWindow))
            {
                var wall = BuildingMesher.WallOf(o.Face, hall.Width + o.Storey * hall.Jetty * 2, hall.Depth + o.Storey * hall.Jetty * 2, o.Storey * hall.WallHeight);
                wall = wall with { Origin = wall.Origin + new Vector3(plan.Building.Shift.X, 0, plan.Building.Shift.Y) };
                // Beside the crossbars, across the whole thickness of the wall.
                bool window = o.Kind is OpeningKind.Window or OpeningKind.ShutteredWindow;
                foreach (var (x, y) in window ? new[] { (-0.2f, 0.3f), (0.2f, 0.3f), (-0.2f, 0.7f), (0.2f, 0.7f) } : [(-0.4f, 0.1f), (0.4f, 0.1f), (0, 0.5f), (-0.4f, 0.95f), (0.4f, 0.95f)])
                    Assert.False(Blocked(shell, wall.At(o.Along + x * o.Width, o.Sill + y * o.Height, 0.12f), wall.At(o.Along + x * o.Width, o.Sill + y * o.Height, -InteriorPlan.WallThickness - 0.002f)), $"{plan.Building.Name}: a {o.Kind} on storey {o.Storey} is walled up");
                Assert.True(Blocked(shell, wall.At(o.Along, o.Sill + o.Height + 0.2f, 0.12f), wall.At(o.Along, o.Sill + o.Height + 0.2f, -0.3f)), $"{plan.Building.Name}: there is no wall above a {o.Kind}");
            }
            foreach (var (storey, way) in plan.Doorways())
                foreach (float y in new[] { 0.1f, 1, 1.8f })
                {
                    bool alongZ = way.Depth > way.Width;
                    Vector3 middle = new(way.Center.X, storey * hall.WallHeight + y, way.Center.Y), across = alongZ ? Vector3.UnitX * 0.3f : Vector3.UnitZ * 0.3f;
                    Assert.False(Blocked(shell, Vector3.Transform(middle - across, interior.ToBuilding), Vector3.Transform(middle + across, interior.ToBuilding)), $"{plan.Building.Name}: a doorway is walled up");
                }
            if (plan.Stair is { } stair)
                for (int i = 1; i < 10; i++)
                {
                    float t = i / 10f, tread = hall.WallHeight * t + 0.3f;
                    var at = new Vector3(stair.Up > 0 ? stair.Area.MinX + stair.Area.Width * t : stair.Area.MaxX - stair.Area.Width * t, tread, stair.Area.Center.Y);
                    at = Vector3.Transform(at, interior.ToBuilding);
                    Assert.False(Blocked(shell, at, at + Vector3.UnitY * 1.5f), $"{plan.Building.Name}: somebody hits their head on the stair, {t:0.0} of the way up");
                }
        }
    }

    [Theory, InlineData("slavic"), InlineData("medieval"), InlineData("cabins"), InlineData("stonehuts"), InlineData("mudhuts"), InlineData("viking"), InlineData("vikingturf"), InlineData("japanese"), InlineData("oasis"), InlineData("wildwest")]
    public void InteriorMeshesAreSoundAndAffordable(string style)
    {
        for (ulong seed = 1; seed <= 6; seed++)
            foreach (var interior in Interiors(style, 1, seed))
            {
                string name = interior.Plan.Building.Name;
                foreach (var part in interior.Parts) VillageTests.CheckMesh($"{name} {part.Name}", part.Mesh);
                foreach (var door in interior.Doors) VillageTests.CheckMesh($"{name} {door.Name}", door.Mesh);
                Assert.InRange(interior.Triangles, 800, 12_000);
                // As large as the closed model it replaces, give or take a frame.
                var closed = BuildingMesher.Build(interior.Plan.Building, BuildingStyle.Find(style), 0).Bounds;
                Assert.True(Vector3.Distance(closed.Min, interior.Parts.Select(p => p.Mesh.Bounds.Min).Aggregate(Vector3.Min)) < 0.05f && Vector3.Distance(closed.Max, interior.Parts.Select(p => p.Mesh.Bounds.Max).Aggregate(Vector3.Max)) < 0.05f, $"{name} changes size");
            }
        foreach (var kind in Furniture.All)
        {
            var mesh = Furniture.Mesh(kind.Name);
            VillageTests.CheckMesh(kind.Name, mesh);
            Assert.InRange(mesh.TriangleCount, 10, 700);
            Assert.True(mesh.Bounds.Min.Y > -0.03f && mesh.Bounds.Max.X < kind.Half.X + 0.06f && mesh.Bounds.Min.X > -kind.Half.X - 0.06f && mesh.Bounds.Max.Z < kind.Half.Y + 0.06f && mesh.Bounds.Min.Z > -kind.Half.Y - 0.06f, $"{kind.Name} is larger than it says: {mesh.Bounds}");
        }
    }

    [Fact]
    public void InteriorFilesNameWhatTheyReplace()
    {
        string folder = Path.Combine(Path.GetTempPath(), "badvillages-" + Guid.NewGuid());
        try
        {
            var village = Village.Generate(new VillageRecipe { Seed = 3, Style = "medieval" }, 512);
            var files = Exporter.WriteInteriors(village, folder, Enumerable.Range(0, village.Models.Count));
            Assert.Equal(village.Models.Count(m => m.Plan is { } p && InteriorPlan.Fits(p)) + 2, files.Count); // and the two atlas files
            foreach (var file in files.Skip(2))
            {
                var bytes = File.ReadAllBytes(file);
                var gltf = JsonNode.Parse(bytes.AsSpan(20, BitConverter.ToInt32(bytes, 12)))!;
                var nodes = gltf["nodes"]!.AsArray();
                string name = (string)nodes[0]!["extras"]!["replaces"]!;
                Assert.Equal(name + "_inside.glb", Path.GetFileName(file));
                var interior = village.InteriorOf(village.Plan.Catalog[name])!;
                Assert.Equal(1 + interior.Parts.Count + interior.Doors.Count + interior.Plan.Furnishings.Count + (interior.Plan.Hearth is null ? 0 : 1), nodes.Count);
                Assert.Equal(interior.Plan.Rooms.Count, nodes[0]!["extras"]!["rooms"]!.AsArray().Count);
                Assert.Single(gltf["materials"]!.AsArray());
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>Whether any triangle, from either side, lies between two points.</summary>
    internal static bool Blocked(List<MeshData> meshes, Vector3 from, Vector3 to)
    {
        var d = to - from;
        foreach (var mesh in meshes)
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                Vector3 a = mesh.Vertices[mesh.Indices[i]].Position, e1 = mesh.Vertices[mesh.Indices[i + 1]].Position - a, e2 = mesh.Vertices[mesh.Indices[i + 2]].Position - a;
                var p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (MathF.Abs(det) < 1e-9f) continue;
                var s = from - a;
                float u = Vector3.Dot(s, p) / det;
                if (u is < 0 or > 1) continue;
                var q = Vector3.Cross(s, e1);
                float v = Vector3.Dot(d, q) / det, t = Vector3.Dot(e2, q) / det;
                if (v >= 0 && u + v <= 1 && t is > 0 and < 1) return true;
            }
        return false;
    }
}
