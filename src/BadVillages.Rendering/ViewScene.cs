using System.Numerics;
using BadVillages.Core;

namespace BadVillages.Rendering;

/// <summary>What the renderer shows: a village on its slab of land, or one model on a lawn.</summary>
public sealed record ViewScene(IReadOnlyList<Model> Models, IReadOnlyList<Instance> Instances, IReadOnlyList<MeshData> Ground, Image GroundTexture, Image Atlas,
    MeshData? Water, MeshData Skirt, Vector3 Center, float Radius, int SpinningModel, Func<Vector2, float> HeightAt, float LandSize = 0)
{
    public static ViewScene Of(Village village)
    {
        var t = village.Plan.Terrain;
        float half = t.Size / 2, middle = t.HeightAt(Vector2.Zero);
        return new ViewScene(village.Models, village.Instances, village.Ground, village.GroundTexture, village.Atlas, village.Water.TriangleCount > 0 ? village.Water : null, Edge(t), new Vector3(0, middle, 0), half * 1.35f,
            village.Plan.Catalog["WindmillSails"], p => t.HeightAt(Vector2.Clamp(p, new(-half), new(half))), t.Size);
    }

    public static ViewScene Of(Village village, int model)
    {
        var m = village.Models[model];
        var instances = new List<Instance> { new(model, Vector3.Zero, Quaternion.Identity, Vector3.One) };
        int sails = village.Plan.Catalog["WindmillSails"];
        if (m.Plan is { Kind: BuildingKind.PostMill or BuildingKind.TowerMill } plan) instances.Add(new(sails, BuildingMesher.SailHub(plan), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.35f), Vector3.One));
        var (min, max) = m.Lods[0].Mesh.Bounds;
        bool steps = m.Name.StartsWith("Steps", StringComparison.Ordinal) || m.Name.StartsWith("Ramp", StringComparison.Ordinal);
        float ground = m.Plan is not null ? -0.35f : steps ? min.Y + 0.55f : model == sails ? min.Y - 0.3f : 0;
        float size = Vector3.Distance(min with { Y = MathF.Max(min.Y, ground) }, max);
        var b = new MeshBuilder();
        b.Lathe([new(size * 1.1f, ground - size * 0.05f), new(size * 1.12f, ground)], 48, Core.Atlas.Stone);
        Disc(b, size * 1.12f, ground);
        return new ViewScene(village.Models, instances, [], village.GroundTexture, village.Atlas, null, b.Build(), new Vector3(0, (ground + max.Y) / 2, 0), size * 0.62f, sails, _ => ground);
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
    private static MeshData Edge(Terrain t)
    {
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
            b.Quad(a - low, c - low, c, a, Uv(0.4f), Uv(0.4f), Uv(0.6f), Uv(0.6f));
            using (b.Shade(0.55f)) b.Quad(a with { Y = bottom }, c with { Y = bottom }, c - low, a - low, Uv(0.4f), Uv(0.4f), Uv(0.6f), Uv(0.6f));
        }
    }
}
