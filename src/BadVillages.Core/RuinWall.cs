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
/// <param name="Point">Shape of the arch that ends it, as in <see cref="BadVillages.Core.Arch"/>, or 0 for a straight lintel.</param>
internal readonly record struct Hole(float X0, float X1, float Y0, float Y1, float Point = 0)
{
    public Arch Arch
    {
        get
        {
            var a = new Arch((X0 + X1) / 2, (X1 - X0) / 2, Y0, 0, Point);
            return a with { Spring = Y1 - a.Rise() };
        }
    }

    /// <summary>Its upper end at a place along the wall.</summary>
    public float Head(float x)
    {
        if (Point <= 0) return Y1;
        float half = (X1 - X0) / 2, r = half * Point, d = MathF.Min(half, MathF.Abs(x - (X0 + X1) / 2)) + r - half;
        return Arch.Spring + MathF.Sqrt(MathF.Max(0, r * r - d * d));
    }
}

/// <summary>
/// A wall with two faces and a ragged top. It is made of upright strips, each with its own height, so a hole in it,
/// a broken edge and the end of the wall are all the same thing: a place where one strip is solid and the next is not.
/// </summary>
internal sealed class RuinWall
{
    private readonly record struct Part(float Low, float LowRight, float Left, float Right);
    private readonly record struct Column(float X0, float X1, float Limit, List<Part> Parts);

    private readonly List<Column> _columns = [];
    private readonly BuildingMesher.Wall _wall;
    private readonly float _thickness;
    private readonly List<Hole> _holes;
    private readonly ulong _seed;
    private readonly int _lod;
    /// <summary>From far away nobody sees the sides of a window.</summary>
    private readonly bool _far;
    /// <summary>Whether nothing of it has fallen.</summary>
    public bool Whole { get; private set; } = true;

    /// <param name="wall">Its outer face; y = 0 is where it starts to be cut.</param>
    /// <param name="top">What is left of it at a place along the wall.</param>
    /// <param name="limit">How high it was built.</param>
    public RuinWall(BuildingMesher.Wall wall, float thickness, IEnumerable<Hole> holes, Func<float, float> top, Func<float, float> limit, Crumble crumble, ulong seed, int lod, float low = 0, IEnumerable<float>? cuts = null)
    {
        (_wall, _thickness, _far, _seed, _lod) = (wall, thickness, lod == 2, seed, lod);
        float half = wall.Width / 2, step = (crumble switch { Crumble.Steps => 0.5f, Crumble.Smooth => 0.6f, Crumble.Courses => 0.9f, _ => 0.34f }) * (lod == 0 ? 1 : lod == 1 ? 1.8f : 4.5f);
        var open = holes.Where(h => h.X1 > -half && h.X0 < half).ToList();
        _holes = open;
        var xs = new SortedSet<float> { -half, half };
        foreach (float c in cuts ?? []) if (MathF.Abs(c) < half) xs.Add(c);
        foreach (var h in open) { xs.Add(MathF.Max(-half, h.X0)); xs.Add(MathF.Min(half, h.X1)); }
        foreach (var h in open.Where(h => h.Point > 0))
        {
            int n = lod == 0 ? 4 : lod == 1 ? 2 : 1;
            var a = h.Arch;
            for (int i = 1; i <= n; i++) foreach (int side in (int[])[1, -1]) xs.Add(i == n ? a.X : a.On(side, i / (float)n).X);
        }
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
            float from = low, from2 = low;
            foreach (var h in open.Where(h => middle > h.X0 && middle < h.X1).OrderBy(h => h.Y0))
            {
                Add(from, from2, MathF.Min(left, h.Y0), MathF.Min(right, h.Y0));
                // Nothing stays above an opening without something to rest on.
                (from, from2) = (h.Head(x0), h.Head(x1));
                if (MathF.Min(left, right) <= (h.Point > 0 ? MathF.Max(from, from2) + 0.12f : h.Y1 + 0.22f) && !Whole) from = from2 = float.PositiveInfinity;
            }
            Add(from, from2, left, right);
            _columns.Add(new(x0, x1, MathF.Min(l, r), parts));

            void Add(float bottom, float bottom2, float a, float c)
            {
                if (a < bottom + 0.03f && c < bottom2 + 0.03f) return;
                parts.Add(new(bottom, bottom2, MathF.Max(a, bottom), MathF.Max(c, bottom2)));
            }
        }
    }

    /// <summary>Whether there is wall at a place, with some to spare around it.</summary>
    public bool Solid(float x, float y, float margin = 0) => Inside(x - margin, y) && Inside(x + margin, y);

    private bool Inside(float x, float y)
    {
        foreach (var c in _columns)
            if (x >= c.X0 && x <= c.X1)
                foreach (var p in c.Parts) if ((x - c.X0) / (c.X1 - c.X0) is var t && y >= p.Low + (p.LowRight - p.Low) * t - 1e-3f && y <= p.Left + (p.Right - p.Left) * t) return true;
        return false;
    }

    public void Build(MeshBuilder b, Skin outside, Skin inside, Skin core, bool ends = true)
    {
        Vector3 right = _wall.Right, out_ = _wall.Out, up = Vector3.UnitY;
        var back = _wall.At(0, 0, -_thickness);
        for (int i = 0; i < _columns.Count; i++)
        {
            var (x0, x1, _, parts) = _columns[i];
            foreach (var p in parts)
            {
                outside(b, _wall.Origin, right, up, Shape(new(x0, p.Low), new(x1, p.LowRight), new(x1, p.Right), new(x0, p.Left)));
                inside(b, back, -right, up, Shape(new(-x1, p.LowRight), new(-x0, p.Low), new(-x0, p.Left), new(-x1, p.Right)));
                var along = _wall.At(x1, p.Right) - _wall.At(x0, p.Left);
                float length = along.Length();
                if (length > 0.004f)
                    using (b.Shade(0.9f)) core(b, _wall.At(x0, p.Left) - along / length * x0, along / length, -out_, [new(x0, 0), new(x0 + length, 0), new(x0 + length, _thickness), new(x0, _thickness)]);
                if (p.Low <= 0.01f || _far) continue;
                var under = _wall.At(x1, p.LowRight) - _wall.At(x0, p.Low);
                float span = under.Length();
                using (b.Shade(0.6f)) core(b, _wall.At(x0, p.Low, -_thickness) - under / span * x0, under / span, out_, [new(x0, 0), new(x0 + span, 0), new(x0 + span, _thickness), new(x0, _thickness)]);
            }
            if (i == 0 && ends) Side([], parts, x0);
            if (i < _columns.Count - 1) { if (!_far || !Whole) Side(parts, _columns[i + 1].Parts, x1); } else if (ends) Side(parts, [], x1);
        }

        // Where one side of a line is solid and the other is not.
        void Side(List<Part> before, List<Part> after, float x)
        {
            var a = before.Select(p => (Low: p.LowRight, High: p.Right)).ToList();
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

    /// <summary>
    /// What masons made of it: loose blocks along the broken top and in the broken edges, stones around arches, and ivy that hangs from where the wall ends.
    /// </summary>
    /// <param name="blocks">Whether it is a wall of blocks at all, or only something for ivy to hang from.</param>
    /// <param name="ivy">Strands in a metre.</param>
    /// <param name="hollow">Whether its inner face can be seen.</param>
    public void Dress(MeshBuilder b, Stonework stones, bool blocks, float ivy, bool hollow = true)
    {
        var way = new Matrix4x4(_wall.Right.X, _wall.Right.Y, _wall.Right.Z, 0, 0, 1, 0, 0, _wall.Out.X, _wall.Out.Y, _wall.Out.Z, 0, 0, 0, 0, 1) { Translation = _wall.At(0, 0, -_thickness / 2) };
        using var _ = b.Push(way);
        if (blocks && !_far)
        {
            if (!Whole) Loosened(b, stones);
            foreach (var h in _holes.Where(h => h.Point > 0))
            {
                var a = h.Arch;
                stones.Voussoirs(a, _thickness, Math.Clamp(a.Half * 0.5f, 0.2f, 0.32f), p => Inside(p.X, p.Y), h.Y0 < 0.1f && a.Half > 0.6f, Rng.Key(_seed, 400 + (int)(h.X0 * 10)));
            }
        }
        if (Whole || _far || ivy <= 0 || _columns.Count == 0) return;
        float high = _columns.Max(c => c.Parts.Count == 0 ? 0 : MathF.Max(c.Parts[^1].Left, c.Parts[^1].Right)), half = _wall.Width / 2;
        stones.Vines(-half, half, 1, ivy, _seed + 61, high, _thickness, p => Inside(p.X, p.Y));
        if (_lod == 0 && hollow) stones.Vines(-half, half, -1, ivy * 0.5f, _seed + 62, high, _thickness, p => Inside(p.X, p.Y));
    }

    private void Loosened(MeshBuilder b, Stonework stones)
    {
        float Top(int i) => i < 0 || i >= _columns.Count || _columns[i].Parts.Count == 0 ? 0 : (_columns[i].Parts[^1].Left + _columns[i].Parts[^1].Right) / 2;
        // Something is on top of a wall that stands to its full height, and a window sill is no broken edge.
        bool Broken(int i) => i < _columns.Count && Top(i) > 0.12f && Top(i) < _columns[i].Limit - 0.1f && !_holes.Any(h => MathF.Abs(h.Y0 - Top(i)) < 0.01f && (_columns[i].X0 + _columns[i].X1) / 2 is var x && x > h.X0 && x < h.X1);
        for (int i = 0; i < _columns.Count; i++)
        {
            if (!Broken(i)) continue;
            int first = i;
            // Slivers between the edges of windows share a block.
            while (_columns[i].X1 - _columns[first].X0 < 0.36f && Broken(i + 1) && MathF.Abs(Top(i + 1) - Top(first)) < 0.35f) i++;
            var seed = Rng.Key(_seed, 700 + first);
            float x0 = _columns[first].X0, x1 = _columns[i].X1, low = Enumerable.Range(first, i - first + 1).Min(Top), limit = Enumerable.Range(first, i - first + 1).Min(k => _columns[k].Limit);
            if (x1 - x0 < 0.16f) continue;
            float top = Enumerable.Range(first, i - first + 1).Max(Top);
            // Thick walls take more than one stone from front to back.
            int deep = Math.Max(1, (int)MathF.Round(_thickness / (_lod == 0 ? 0.95f : 1.8f)));
            for (int k = 0; k < deep; k++)
            {
                float high = MathF.Min(limit - 0.03f, top + 0.13f + 0.17f * Noise.Hash(1 + k * 4, first, _seed)), over = 0.05f + 0.05f * Noise.Hash(2 + k * 4, first, _seed), tilt = MathF.Min(limit - high, 0.05f * (Noise.Hash(3 + k * 4, first, _seed) - 0.5f));
                using (b.Push(Matrix4x4.CreateTranslation(0, 0, _thickness * ((k + 0.5f) / deep - 0.5f))))
                    stones.Through(x0 - (first > 0 ? 0.02f : 0), x1 + (i < _columns.Count - 1 ? 0.02f : 0), low - 0.14f, high, _thickness / deep + (deep == 1 ? over : over - 0.06f), tilt, Rng.Key(seed, k));
            }
        }
        if (_lod > 0) return;
        // Every other stone still sticks out where the wall broke off.
        for (int i = 0; i < _columns.Count - 1; i++)
        {
            float x = _columns[i].X1, a = Top(i), c = Top(i + 1), low = MathF.Min(a, c), high = MathF.Max(a, c);
            int side = a > c ? 1 : -1;
            if (_holes.Any(h => MathF.Abs(h.X0 - x) < 0.3f || MathF.Abs(h.X1 - x) < 0.3f)) continue;
            int n = 0;
            for (float y = low + 0.42f; y < high - 0.45f; y += 0.62f, n++)
            {
                float reach = 0.1f + 0.13f * Noise.Hash(i, n, _seed + 6), tall = 0.26f + 0.08f * Noise.Hash(i, n, _seed + 7);
                // Under what is left of a lintel there is a way through, and nothing to stick out from.
                if (!Inside(x - side * 0.1f, y) || !Inside(x - side * 0.1f, y + tall)) continue;
                stones.Through(side > 0 ? x - 0.3f : x - reach, side > 0 ? x + reach : x + 0.3f, y, y + tall, _thickness + 0.05f, 0, Rng.Key(_seed, 800 + i * 20 + n));
            }
        }
    }

    /// <summary>Leaves that climb a face, thickest near the ground.</summary>
    public void Ivy(MeshBuilder b, Vector3 tint, ulong seed, float amount, int lod, float ground = 0)
    {
        if (amount <= 0) return;
        float cell = lod == 0 ? 0.48f : lod == 1 ? 0.8f : 1.5f, half = _wall.Width / 2;
        var right = _wall.Right;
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
                Vector3 p = Corner(i, k), q = Corner(i + 1, k), r = Corner(i + 1, k + 1), s = Corner(i, k + 1);
                float u = i * cell, v = Noise.Hash(i, k, seed + 13) * 0.6f;
                using var _ = b.Shade(tint * (0.78f + 0.4f * Noise.Hash(i, k, seed + 14)));
                var leaf = Atlas.Leaf;
                if (lod > 0) { b.Triangle(p, q, r, leaf.Uv(u, v), leaf.Uv(u + cell, v), leaf.Uv(u + cell, v + 0.3f)); b.Triangle(p, r, s, leaf.Uv(u, v), leaf.Uv(u + cell, v + 0.3f), leaf.Uv(u, v + 0.3f)); continue; }
                // Leaves over their own shadow.
                using (b.Shade(0.65f)) { b.Triangle(p, q, r, leaf.Uv(u, v), leaf.Uv(u + cell, v), leaf.Uv(u + cell, v + 0.3f)); b.Triangle(p, r, s, leaf.Uv(u, v), leaf.Uv(u + cell, v + 0.3f), leaf.Uv(u, v + 0.3f)); }
                for (int n = 0; n < 3; n++)
                {
                    var one = Rng.Key(seed, (i * 512 + k) * 4 + n);
                    float x = Noise.Hash(n, 1, one), y = Noise.Hash(n, 2, one);
                    var at = Vector3.Lerp(Vector3.Lerp(p, q, x), Vector3.Lerp(s, r, x), 0.15f + 0.85f * y);
                    at.Y = MathF.Max(at.Y, _wall.Origin.Y + ground + 0.42f);
                    // Leaves are large, and those beside a door must not close it.
                    if (_holes.Any(h => h.Y0 < 0.1f && Vector3.Dot(at - _wall.Origin, right) is var a && a > h.X0 - 0.18f && a < h.X1 + 0.18f && at.Y - _wall.Origin.Y < h.Y1 + 0.3f)) continue;
                    Stonework.Leaf(b, Vector3.One, at + _wall.Out * (0.07f + 0.06f * y), _wall.Out, one, 1.6f);
                }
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
