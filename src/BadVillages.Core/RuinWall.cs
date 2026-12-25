using System.Numerics;

namespace BadVillages.Core;

/// <summary>Covers a flat convex shape, given in metres along <paramref name="right"/> and <paramref name="up"/> from the origin.</summary>
internal delegate void Skin(MeshBuilder b, Vector3 origin, Vector3 right, Vector3 up, Vector2[] shape);

/// <summary>How a kind of wall falls apart.</summary>
internal enum Crumble
{
    /// <summary>Stone by stone.</summary>
    Steps,
    /// <summary>Washed out by the rain.</summary>
    Smooth,
    /// <summary>Whole logs at a time.</summary>
    Courses,
    /// <summary>Boards of different lengths.</summary>
    Splinters,
}

/// <summary>A hole in a wall, from X0 to X1 and Y0 to Y1.</summary>
internal readonly record struct Hole(float X0, float X1, float Y0, float Y1);

/// <summary>
/// A wall with two faces and a ragged top. It is made of upright strips, each with its own height, so a hole in it,
/// a broken edge and the end of the wall are all the same thing: a place where one strip is solid and the next is not.
/// </summary>
internal sealed class RuinWall
{
    private readonly record struct Part(float Low, float Left, float Right);
    private readonly record struct Column(float X0, float X1, List<Part> Parts);

    private readonly List<Column> _columns = [];
    private readonly BuildingMesher.Wall _wall;
    private readonly float _thickness;
    /// <summary>From far away nobody sees the sides of a window.</summary>
    private readonly bool _far;
    /// <summary>Whether nothing of it has fallen.</summary>
    public bool Whole { get; private set; } = true;

    /// <param name="wall">Its outer face; y = 0 is where it starts to be cut.</param>
    /// <param name="top">What is left of it at a place along the wall.</param>
    /// <param name="limit">How high it was built.</param>
    public RuinWall(BuildingMesher.Wall wall, float thickness, IEnumerable<Hole> holes, Func<float, float> top, Func<float, float> limit, Crumble crumble, ulong seed, int lod, float low = 0, IEnumerable<float>? cuts = null)
    {
        (_wall, _thickness, _far) = (wall, thickness, lod == 2);
        float half = wall.Width / 2, step = (crumble switch { Crumble.Steps => 0.5f, Crumble.Smooth => 0.6f, Crumble.Courses => 0.9f, _ => 0.34f }) * (lod == 0 ? 1 : lod == 1 ? 1.8f : 4.5f);
        var open = holes.Where(h => h.X1 > -half && h.X0 < half).ToList();
        var xs = new SortedSet<float> { -half, half };
        foreach (float c in cuts ?? []) if (MathF.Abs(c) < half) xs.Add(c);
        foreach (var h in open) { xs.Add(MathF.Max(-half, h.X0)); xs.Add(MathF.Min(half, h.X1)); }
        var fixed_ = xs.ToArray();
        for (int i = 0; i < fixed_.Length - 1; i++)
        {
            float a = fixed_[i], z = fixed_[i + 1];
            // Strips are only needed where the top is ragged.
            int n = Math.Max(1, (int)MathF.Round((z - a) / step));
            bool ragged = false;
            for (int k = 0; k <= 4; k++) if (a + (z - a) * k / 4 is var x && top(x) < limit(x)) ragged = true;
            if (!ragged) continue;
            for (int k = 1; k < n; k++) xs.Add(a + (z - a) * (k + 0.24f * (Noise.Hash(i, k, seed) - 0.5f)) / n);
        }
        var at = xs.ToArray();
        for (int i = 0; i < at.Length - 1; i++)
        {
            float x0 = at[i], x1 = at[i + 1], middle = (x0 + x1) / 2;
            if (x1 - x0 < 0.004f) continue;
            float l = limit(x0), r = limit(x1), left = top(x0), right = top(x1), mean = top(middle);
            if (left < l || right < r || mean < limit(middle))
            {
                Whole = false;
                float dice = Noise.Hash(i, 17, seed) - 0.5f, tilt = (Noise.Hash(i, 18, seed) - 0.5f);
                switch (crumble)
                {
                    case Crumble.Steps: left = mean + dice * 0.42f + tilt * 0.16f; right = mean + dice * 0.42f - tilt * 0.16f; break;
                    case Crumble.Courses: left = right = MathF.Round((mean + dice * 0.5f) / 0.26f) * 0.26f; break;
                    case Crumble.Splinters: left = mean + dice * 0.9f + tilt * 0.25f; right = mean + dice * 0.9f - tilt * 0.25f; break;
                }
            }
            left = MathF.Min(left, l); right = MathF.Min(right, r);
            var parts = new List<Part>();
            float from = low;
            foreach (var h in open.Where(h => middle > h.X0 && middle < h.X1).OrderBy(h => h.Y0))
            {
                Add(from, MathF.Min(left, h.Y0), MathF.Min(right, h.Y0));
                // Nothing stays above an opening without something to rest on.
                from = MathF.Min(left, right) > h.Y1 + 0.22f || Whole ? h.Y1 : float.PositiveInfinity;
            }
            Add(from, left, right);
            _columns.Add(new(x0, x1, parts));

            void Add(float bottom, float a, float c)
            {
                if (MathF.Max(a, c) < bottom + 0.03f) return;
                parts.Add(new(bottom, MathF.Max(a, bottom), MathF.Max(c, bottom)));
            }
        }
    }

    /// <summary>Whether there is wall at a place, with some to spare around it.</summary>
    public bool Solid(float x, float y, float margin = 0) => Inside(x - margin, y) && Inside(x + margin, y);

    private bool Inside(float x, float y)
    {
        foreach (var c in _columns)
            if (x >= c.X0 && x <= c.X1)
                foreach (var p in c.Parts) if (y >= p.Low - 1e-3f && y <= p.Left + (p.Right - p.Left) * (x - c.X0) / (c.X1 - c.X0)) return true;
        return false;
    }

    public void Build(MeshBuilder b, Skin outside, Skin inside, Skin core, bool ends = true)
    {
        Vector3 right = _wall.Right, out_ = _wall.Out, up = Vector3.UnitY;
        var back = _wall.At(0, 0, -_thickness);
        for (int i = 0; i < _columns.Count; i++)
        {
            var (x0, x1, parts) = _columns[i];
            foreach (var p in parts)
            {
                outside(b, _wall.Origin, right, up, Shape(new(x0, p.Low), new(x1, p.Low), new(x1, p.Right), new(x0, p.Left)));
                inside(b, back, -right, up, Shape(new(-x1, p.Low), new(-x0, p.Low), new(-x0, p.Left), new(-x1, p.Right)));
                var along = _wall.At(x1, p.Right) - _wall.At(x0, p.Left);
                float length = along.Length();
                if (length > 0.004f)
                    using (b.Shade(0.9f)) core(b, _wall.At(x0, p.Left) - along / length * x0, along / length, -out_, [new(x0, 0), new(x0 + length, 0), new(x0 + length, _thickness), new(x0, _thickness)]);
                if (p.Low > 0.01f && !_far) using (b.Shade(0.6f)) core(b, _wall.At(0, p.Low, -_thickness), right, out_, [new(x0, 0), new(x1, 0), new(x1, _thickness), new(x0, _thickness)]);
            }
            if (i == 0 && ends) Side([], parts, x0);
            if (i < _columns.Count - 1) { if (!_far || !Whole) Side(parts, _columns[i + 1].Parts, x1); } else if (ends) Side(parts, [], x1);
        }

        // Where one side of a line is solid and the other is not.
        void Side(List<Part> before, List<Part> after, float x)
        {
            var a = before.Select(p => (p.Low, High: p.Right)).ToList();
            var c = after.Select(p => (p.Low, High: p.Left)).ToList();
            foreach (var (low, high) in Without(a, c)) core(b, _wall.At(x, 0), -out_, up, [new(0, low), new(_thickness, low), new(_thickness, high), new(0, high)]);
            foreach (var (low, high) in Without(c, a)) core(b, _wall.At(x, 0, -_thickness), out_, up, [new(0, low), new(_thickness, low), new(_thickness, high), new(0, high)]);
        }
        static List<(float, float)> Without(List<(float Low, float High)> all, List<(float Low, float High)> less)
        {
            var left = all;
            foreach (var l in less)
                left = [.. left.SelectMany(s => new[] { (s.Low, High: MathF.Min(s.High, l.Low)), (Low: MathF.Max(s.Low, l.High), s.High) }).Where(s => s.High - s.Low > 0.004f)];
            return left;
        }
        static Vector2[] Shape(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => d.Y - a.Y < 0.004f ? [a, b, c] : c.Y - b.Y < 0.004f ? [a, b, d] : [a, b, c, d];
    }

    /// <summary>Leaves that climb a face, thickest near the ground.</summary>
    public void Ivy(MeshBuilder b, Vector3 tint, ulong seed, float amount, int lod, float ground = 0)
    {
        if (amount <= 0) return;
        float cell = lod == 0 ? 0.48f : lod == 1 ? 0.8f : 1.5f, half = _wall.Width / 2;
        int nx = (int)(_wall.Width / cell), ny = 1 + (int)((_columns.Count == 0 ? 0 : _columns.Max(c => c.Parts.Count == 0 ? 0 : c.Parts.Max(p => MathF.Max(p.Left, p.Right)))) / cell);
        bool Grows(int i, int k)
        {
            if (i < 0 || i >= nx || k < 0) return false;
            float x = -half + (i + 0.5f) * cell, y = ground + (k + 0.5f) * cell;
            // Few strong plants, each spreading as it climbs.
            float plant = Noise.Fbm(x * 0.55f + 31, 0.5f, seed, 2) * 0.5f + 0.5f, climb = (plant - (1 - amount)) * 11;
            return y < climb + 0.7f * Noise.Value(x * 1.7f, y * 1.7f, seed + 5) && plant > 1 - amount && Solid(x, y - cell * 0.4f, cell * 0.5f) && Solid(x, y + cell * 0.4f, cell * 0.5f);
        }
        Vector3 Corner(int i, int k) => _wall.At(-half + (i + 0.7f * (Noise.Hash(i, k, seed + 9) - 0.5f) * (i > 0 && i < nx ? 1 : 0)) * cell, ground + MathF.Max(0, (k + 0.6f * (Noise.Hash(i, k, seed + 10) - 0.5f)) * cell), 0.03f + 0.05f * Noise.Hash(i, k, seed + 11));
        for (int k = 0; k < ny; k++)
            for (int i = 0; i < nx; i++)
            {
                if (!Grows(i, k)) continue;
                Vector3 p = Corner(i, k), q = Corner(i + 1, k), r = Corner(i + 1, k + 1), s = Corner(i, k + 1), m = (p + q + r + s) / 4 + _wall.Out * (0.08f + 0.1f * Noise.Hash(i, k, seed + 12));
                float u = i * cell, v = Noise.Hash(i, k, seed + 13) * 0.6f;
                using var _ = b.Shade(tint * (0.78f + 0.4f * Noise.Hash(i, k, seed + 14)));
                var leaf = Atlas.Leaf;
                if (lod > 0) { b.Triangle(p, q, r, leaf.Uv(u, v), leaf.Uv(u + cell, v), leaf.Uv(u + cell, v + 0.3f)); b.Triangle(p, r, s, leaf.Uv(u, v), leaf.Uv(u + cell, v + 0.3f), leaf.Uv(u, v + 0.3f)); continue; }
                foreach (var (a, c, shade) in new[] { (p, q, 0.7f), (q, r, 0.95f), (r, s, 1.1f), (s, p, 0.9f) })
                    using (b.Shade(shade)) b.Triangle(a, c, m, leaf.Uv(u, v), leaf.Uv(u + cell, v), leaf.Uv(u + cell / 2, v + 0.3f));
            }
    }
}

internal static class Skins
{
    /// <summary>A band of the atlas in rows of <paramref name="row"/> metres, every other one upside down, like on a whole wall.</summary>
    public static Skin Of(Strip s, float row = 0, float offset = 0)
    {
        if (row <= 0) row = s.Height;
        return (b, origin, right, up, shape) =>
        {
            float low = shape.Min(p => p.Y), high = shape.Max(p => p.Y);
            for (int r = (int)MathF.Floor(low / row + 1e-3f); r * row < high - 1e-3f; r++)
            {
                var part = RampartMesher.Clip(RampartMesher.Clip([.. shape], 1, r * row, 1), 1, (r + 1) * row, -1);
                if (part.Count < 3) continue;
                float V(float y) { float v = Math.Clamp(y / row - r, 0, 1); return (r & 1) == 0 ? v : 1 - v; }
                b.Polygon([.. part.Select(p => origin + right * p.X + up * p.Y)], [.. part.Select(p => s.Uv(offset + p.X, V(p.Y)))]);
            }
        };
    }

    public static Skin Of(Tile t) => (b, origin, right, up, shape) => b.Polygon([.. shape.Select(p => origin + right * p.X + up * p.Y)], [.. shape.Select(_ => t.Uv(0.5f, 0.5f))]);

    public static Skin Tinted(this Skin skin, Vector3 tint) => (b, origin, right, up, shape) => { using (b.Shade(tint)) skin(b, origin, right, up, shape); };
}
