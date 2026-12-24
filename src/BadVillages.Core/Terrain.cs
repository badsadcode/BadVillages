using System.Numerics;

namespace BadVillages.Core;

/// <summary>A square height field around the origin. Streets and buildings grade it; <see cref="BuildMesh"/> turns it into few triangles.</summary>
public sealed class Terrain
{
    public const int Cells = 256; // a power of two, which the mesh simplification needs
    public const int Side = Cells + 1;

    private readonly float[] _heights = new float[Side * Side];

    public float Size { get; }
    public float CellSize => Size / Cells;

    /// <summary>Samples per side of the land this was made from, or 0 if the hills are its own.</summary>
    private int _landSide;

    /// <summary>Metres between the heights of given land, 0 for its own hills.</summary>
    public float LandStep => _landSide > 0 ? Size / (_landSide - 1) : 0;

    private Terrain(float size) => Size = size;

    public static Terrain Create(VillageRecipe recipe, Land? land = null)
    {
        var terrain = new Terrain(recipe.Size);
        if (land is not null)
        {
            terrain.Edit((p, _) => land.HeightAt(p / recipe.Size + new Vector2(0.5f)));
            terrain._landSide = land.Side;
            return terrain;
        }
        ulong seed = Rng.Key(recipe.Seed, 1);
        var rng = new Rng(seed);
        float angle = rng.Range(0, MathF.Tau);
        var tilt = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * recipe.Relief * 0.35f / recipe.Size;
        terrain.Edit((p, _) =>
        {
            var q = p / recipe.HillSize;
            float hills = Noise.Fbm(q.X, q.Y, seed, 2, 0.3f), bumps = Noise.Fbm(q.X * 5, q.Y * 5, seed + 77, 2);
            return hills * recipe.Relief * 0.75f + Vector2.Dot(p, tilt) + bumps * recipe.Roughness * 0.6f;
        });
        return terrain;
    }

    public Vector2 PointAt(int x, int z) => new((x / (float)Cells - 0.5f) * Size, (z / (float)Cells - 0.5f) * Size);
    public float this[int x, int z] => _heights[z * Side + x];
    public bool Inside(Vector2 p, float margin) => MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y)) <= Size / 2 - margin;

    /// <summary>Replaces every height with <paramref name="height"/>(point, old height).</summary>
    public void Edit(Func<Vector2, float, float> height) => Parallel.For(0, Side, z =>
    {
        for (int x = 0; x < Side; x++)
        {
            ref float h = ref _heights[z * Side + x];
            var p = PointAt(x, z);
            // Given land has to keep fitting what lies around it.
            float weight = _landSide > 0 ? Curve.Smooth(0, 10, Size / 2 - MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y))) : 1;
            h += (height(p, h) - h) * weight;
        }
    });

    /// <summary>The ground as it is now, in the grid the land came in.</summary>
    public Land ToLand()
    {
        int side = _landSide > 0 ? _landSide : Side;
        return new Land([.. Enumerable.Range(0, side * side).Select(i => HeightAt((new Vector2(i % side, i / side) / (side - 1) - new Vector2(0.5f)) * Size))]);
    }

    /// <summary>
    /// Gives up every detail the land's own grid cannot hold. Whatever is placed after this stands on exactly the
    /// ground its world will draw.
    /// </summary>
    public void SnapToLand()
    {
        if (_landSide == 0) return;
        var land = ToLand();
        Edit((p, _) => land.HeightAt(p / Size + new Vector2(0.5f)));
    }

    public float HeightAt(Vector2 p) => Sample(_heights, p);

    public Vector3 On(Vector2 p) => new(p.X, HeightAt(p), p.Y);

    /// <summary>Steepness at a point, rise over run.</summary>
    public float SlopeAt(Vector2 p)
    {
        float e = CellSize;
        return new Vector2(HeightAt(p + new Vector2(e, 0)) - HeightAt(p - new Vector2(e, 0)), HeightAt(p + new Vector2(0, e)) - HeightAt(p - new Vector2(0, e))).Length() / (2 * e);
    }

    public (float Min, float Max) RangeIn(in Obb area)
    {
        float min = float.MaxValue, max = float.MinValue;
        foreach (var p in area.Samples(CellSize * 0.75f)) { float h = HeightAt(p); min = MathF.Min(min, h); max = MathF.Max(max, h); }
        return (min, max);
    }

    /// <summary>Bilinear lookup in any map laid out like the terrain.</summary>
    public float Sample(float[] map, Vector2 p)
    {
        float x = Math.Clamp((p.X / Size + 0.5f) * Cells, 0, Cells - 0.001f), z = Math.Clamp((p.Y / Size + 0.5f) * Cells, 0, Cells - 0.001f);
        int xi = (int)x, zi = (int)z;
        float fx = x - xi, fz = z - zi;
        int i = zi * Side + xi;
        return (map[i] * (1 - fx) + map[i + 1] * fx) * (1 - fz) + (map[i + Side] * (1 - fx) + map[i + Side + 1] * fx) * fz;
    }

    /// <summary>
    /// Right-triangulated irregular network: halves triangles only where the ground would otherwise be off by more than
    /// <paramref name="maxError"/> metres. Neighbours always split together, so there are no cracks.
    /// </summary>
    public MeshData BuildMesh(float maxError)
    {
        var errors = Errors();
        var vertices = new List<Vertex>();
        var indices = new List<int>();
        var ids = new int[Side * Side];
        Split(0, 0, Cells, Cells, Cells, 0);
        Split(Cells, Cells, 0, 0, 0, Cells);
        return new MeshData([.. vertices], [.. indices]);

        void Split(int ax, int ay, int bx, int by, int cx, int cy)
        {
            int mx = (ax + bx) / 2, my = (ay + by) / 2;
            if (Math.Abs(ax - cx) + Math.Abs(ay - cy) > 1 && errors[my * Side + mx] > maxError)
            {
                Split(cx, cy, ax, ay, mx, my);
                Split(bx, by, cx, cy, mx, my);
                return;
            }
            indices.Add(Id(ax, ay)); indices.Add(Id(bx, by)); indices.Add(Id(cx, cy));
        }

        int Id(int x, int z)
        {
            ref int id = ref ids[z * Side + x];
            if (id != 0) return id - 1;
            var p = PointAt(x, z);
            int xa = Math.Max(x - 1, 0), xb = Math.Min(x + 1, Cells), za = Math.Max(z - 1, 0), zb = Math.Min(z + 1, Cells);
            var normal = Vector3.Normalize(new Vector3((this[xa, z] - this[xb, z]) / ((xb - xa) * CellSize), 1, (this[x, za] - this[x, zb]) / ((zb - za) * CellSize)));
            vertices.Add(new Vertex(new Vector3(p.X, this[x, z], p.Y), normal, new Vector2(x / (float)Cells, z / (float)Cells), 0xFFFFFFFF));
            id = vertices.Count;
            return id - 1;
        }
    }

    // Each entry is the worst error of any triangle that would be split at that point, children included.
    private float[] Errors()
    {
        var errors = new float[Side * Side];
        int triangles = Cells * Cells * 2 - 2, parents = triangles - Cells * Cells;
        for (int i = triangles - 1; i >= 0; i--)
        {
            int id = i + 2, ax = 0, ay = 0, bx = 0, by = 0, cx = 0, cy = 0;
            if ((id & 1) != 0) bx = by = cx = Cells; else ax = ay = cy = Cells;
            while ((id >>= 1) > 1)
            {
                int hx = (ax + bx) / 2, hy = (ay + by) / 2;
                if ((id & 1) != 0) { bx = ax; by = ay; ax = cx; ay = cy; }
                else { ax = bx; ay = by; bx = cx; by = cy; }
                cx = hx; cy = hy;
            }
            int mx = (ax + bx) / 2, my = (ay + by) / 2, m = my * Side + mx;
            errors[m] = MathF.Max(errors[m], MathF.Abs((this[ax, ay] + this[bx, by]) / 2 - _heights[m]));
            if (i < parents)
            {
                int left = (ay + cy) / 2 * Side + (ax + cx) / 2, right = (by + cy) / 2 * Side + (bx + cx) / 2;
                errors[m] = MathF.Max(errors[m], MathF.Max(errors[left], errors[right]));
            }
        }
        return errors;
    }
}
