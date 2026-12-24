using System.Numerics;
using BadVillages.Core;

namespace BadVillages.Rendering;

/// <summary>What the renderer shows: a village on its slab of land, or one model on a lawn.</summary>
/// <param name="Turning">Models that turn around their Z axis, in radians per second.</param>
public sealed record ViewScene(IReadOnlyList<Model> Models, IReadOnlyList<Instance> Instances, IReadOnlyList<MeshData> Ground, Image GroundTexture, Image Atlas,
    MeshData? Water, MeshData Skirt, Vector3 Center, float Radius, IReadOnlyDictionary<int, float> Turning, Func<Vector2, float> HeightAt, float LandSize = 0, Image? AtlasNormal = null, bool Paved = false, Materials? Own = null)
{
    public static ViewScene Of(Village village)
    {
        var t = village.Plan.Terrain;
        float half = t.Size / 2, middle = t.HeightAt(Vector2.Zero);
        return new ViewScene(village.Models, village.Instances, village.Ground, village.GroundTexture, village.Atlas, village.Water.TriangleCount > 0 ? village.Water : null, Edge(village.Plan), new Vector3(0, middle, 0), half * 1.35f,
            TurningModels(village), p => t.HeightAt(Vector2.Clamp(p, new(-half), new(half))), t.Size, village.AtlasNormal, village.Plan.Paved, village.Recipe.Materials);
    }

    private static Dictionary<int, float> TurningModels(Village village)
    {
        var catalog = village.Plan.Catalog;
        var result = new Dictionary<int, float> { [catalog["WindmillSails"]] = 0.45f };
        if (catalog.Find("WaterWheel") is { } wheel) result[wheel] = 0.6f;
        return result;
    }

    public static ViewScene Of(Village village, int model)
    {
        var m = village.Models[model];
        var instances = new List<Instance> { new(model, Vector3.Zero, Quaternion.Identity, Vector3.One) };
        int sails = village.Plan.Catalog["WindmillSails"];
        if (m.Plan is { Kind: BuildingKind.PostMill or BuildingKind.TowerMill } plan) instances.Add(new(sails, BuildingMesher.SailHub(plan), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.35f), Vector3.One));
        if (m.Plan is { Kind: BuildingKind.WaterMill } mill && village.Plan.Catalog.Find("WaterWheel") is { } wheel)
            instances.Add(new(wheel, new Vector3(0, 0.8f, -mill.Half.Y - 1.9f), village.Instances.First(i => i.Model == wheel).Rotation is var hung && village.Instances.First(i => i.Model == model).Rotation is var stands
                ? Quaternion.Concatenate(hung, Quaternion.Inverse(stands)) : Quaternion.Identity, Vector3.One));
        var (min, max) = m.Lods[0].Mesh.Bounds;
        bool steps = m.Name.StartsWith("Steps", StringComparison.Ordinal) || m.Name.StartsWith("Ramp", StringComparison.Ordinal);
        float ground = m.Plan is not null ? -0.35f : steps ? min.Y + 0.55f : model == sails || m.Name == "WaterWheel" ? min.Y - 0.3f : m.Name.StartsWith("Bridge", StringComparison.Ordinal) || m.Name.StartsWith("Pier", StringComparison.Ordinal) ? -1.4f : 0;
        float size = Vector3.Distance(min with { Y = MathF.Max(min.Y, ground) }, max);
        return OnLawn(village, village.Models, instances, ground, size, (ground + max.Y) / 2, TurningModels(village));
    }

    /// <summary>A building with its doors open and everything above <paramref name="level"/> taken off.</summary>
    public static ViewScene Inside(Village village, int model, int level)
    {
        var interior = village.InteriorOf(model) ?? throw new ArgumentException($"{village.Models[model].Name} has no rooms.");
        var models = new List<Model>();
        var instances = new List<Instance>();
        int Add(string name, MeshData mesh) { models.Add(new Model(name, ModelKind.Part, [new ModelLod(mesh, float.PositiveInfinity)])); return models.Count - 1; }
        foreach (var part in interior.Parts.Where(p => p.Level <= level)) instances.Add(new(Add(part.Name, part.Mesh), Vector3.Zero, Quaternion.Identity, Vector3.One));
        foreach (var door in interior.Doors) instances.Add(new(Add(door.Name, door.Mesh), door.Hinge, Quaternion.CreateFromAxisAngle(Vector3.UnitY, door.Yaw + door.OpenBy), Vector3.One));
        foreach (var kind in interior.Plan.Furnishings.Where(f => f.Storey <= level).GroupBy(f => f.Model))
        {
            int index = Add(kind.Key, Furniture.Mesh(kind.Key));
            foreach (var f in kind) instances.Add(interior.Place(f) is var (at, turn) ? new(index, at, turn, Vector3.One) : default);
        }
        var plan = interior.Plan;
        var (min, max) = village.Models[model].Lods[0].Mesh.Bounds;
        bool cut = level < interior.RoofLevel;
        float ground = -0.35f, floor = Math.Min(level, plan.Hall.Storeys - 1) * plan.Hall.WallHeight, top = cut ? floor + plan.Hall.WallHeight : max.Y;
        float size = cut ? new Vector3(max.X - min.X, 1.5f, max.Z - min.Z).Length() : Vector3.Distance(min with { Y = ground }, max);
        return OnLawn(village, models, instances, ground, size, cut ? floor + 0.8f : (ground + top) / 2, new Dictionary<int, float>());
    }

    private static ViewScene OnLawn(Village village, IReadOnlyList<Model> models, IReadOnlyList<Instance> instances, float ground, float size, float middle, IReadOnlyDictionary<int, float> turning)
    {
        var b = new MeshBuilder();
        b.Lathe([new(size * 1.1f, ground - size * 0.05f), new(size * 1.12f, ground)], 48, Core.Atlas.Stone);
        Disc(b, size * 1.12f, ground);
        return new ViewScene(models, instances, [], village.GroundTexture, village.Atlas, null, b.Build(), new Vector3(0, middle, 0), size * 0.62f, turning, _ => ground, 0, village.AtlasNormal);
    }

    private static void Disc(MeshBuilder b, float r, float y)
    {
        const int n = 48;
        var points = new Vector3[n];
        var uvs = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float a = MathF.Tau * i / n;
            points[i] = new(MathF.Sin(a) * r, y, MathF.Cos(a) * r);
            uvs[i] = Core.Atlas.Grass.Uv(0.5f + MathF.Sin(a) * 0.4f, 0.5f + MathF.Cos(a) * 0.4f);
        }
        b.Polygon(points, uvs);
    }

    /// <summary>Earth walls around the land, so it looks like a slab rather than a sheet.</summary>
    private static MeshData Edge(VillagePlan plan)
    {
        var t = plan.Terrain;
        var b = new MeshBuilder();
        float bottom = float.MaxValue;
        for (int i = 0; i <= Terrain.Cells; i++) bottom = MathF.Min(bottom, MathF.Min(MathF.Min(t[i, 0], t[i, Terrain.Cells]), MathF.Min(t[0, i], t[Terrain.Cells, i])));
        bottom -= t.Size * 0.035f;
        for (int i = 0; i < Terrain.Cells; i++)
        {
            Side(i + 1, 0, i, 0); Side(i, Terrain.Cells, i + 1, Terrain.Cells); Side(0, i, 0, i + 1); Side(Terrain.Cells, i + 1, Terrain.Cells, i);
        }
        return b.Build();

        void Side(int x0, int z0, int x1, int z1)
        {
            Vector2 p = t.PointAt(x0, z0), q = t.PointAt(x1, z1);
            Vector3 a = new(p.X, t[x0, z0], p.Y), c = new(q.X, t[x1, z1], q.Y), low = new(0, 1.2f, 0);
            Vector2 Uv(float v) => Core.Atlas.Soil.Uv(0.5f, v);
            // Where a stream leaves the land, its water is cut off like the ground. Along a whole sea the ripples would only flicker.
            float wide = plan.Sea is null ? 1 : 0.03f;
            if ((plan.WaterOver(p) ?? plan.WaterOver(q)) is { } level)
                b.Quad(a, c, c with { Y = MathF.Max(c.Y, level) }, a with { Y = MathF.Max(a.Y, level) }, Core.Atlas.Water.Uv(0, 0), Core.Atlas.Water.Uv(wide, 0), Core.Atlas.Water.Uv(wide, wide), Core.Atlas.Water.Uv(0, wide));
            b.Quad(a - low, c - low, c, a, Uv(0.4f), Uv(0.4f), Uv(0.6f), Uv(0.6f));
            using (b.Shade(0.55f)) b.Quad(a with { Y = bottom }, c with { Y = bottom }, c - low, a - low, Uv(0.4f), Uv(0.4f), Uv(0.6f), Uv(0.6f));
        }
    }
}
