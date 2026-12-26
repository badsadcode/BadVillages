using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>An opening under an arch.</summary>
/// <param name="X">Its middle along the wall.</param>
/// <param name="Half">Half its width.</param>
/// <param name="Sill">Where it begins, 0 for a way through.</param>
/// <param name="Spring">Where its sides end and the arch begins.</param>
/// <param name="Point">1 for a round arch, and up to about 2 for a pointed one.</param>
internal readonly record struct Arch(float X, float Half, float Sill, float Spring, float Point = 1.6f)
{
    /// <summary>How wide the stones are that make the arch.</summary>
    public const float Ring = 0.36f;
    public float Radius => Half * Point;

    /// <summary>How high the arch rises over <see cref="Spring"/>, on a line that runs <paramref name="out_"/> outside the opening.</summary>
    public float Rise(float out_ = 0) => MathF.Sqrt((Radius + out_) * (Radius + out_) - (Radius - Half) * (Radius - Half));

    /// <summary>Half the width at a height above <see cref="Spring"/>.</summary>
    public float HalfAt(float y, float out_ = 0)
    {
        float up = y - Spring, r = Radius + out_;
        return up >= Rise(out_) ? 0 : MathF.Sqrt(r * r - up * up) - (Radius - Half);
    }

    /// <summary>A point on one side of the arch; <paramref name="t"/> runs from where it springs (0) to its top (1).</summary>
    public Vector2 On(int side, float t, float out_ = 0)
    {
        float r = Radius + out_, a = MathF.Acos((Radius - Half) / r) * t;
        return new(X + side * (r * MathF.Cos(a) - (Radius - Half)), Spring + r * MathF.Sin(a));
    }
}

/// <summary>
/// Old masonry in which every stone is there: blocks with worn edges, arches with stones of their own, tracery, and what grows on it.
/// Walls stand along X with their front at +Z, on y = 0. Close up a block has bevelled edges, from further away it is flat,
/// and from very far the blocks are twice as large.
/// </summary>
/// <param name="stone">Its colour, as a tint for the pale swatch in the atlas; see <see cref="Match"/>.</param>
internal sealed class Stonework(MeshBuilder b, Vector3 leaf, int lod, Vector3? stone = null)
{
    private readonly Vector3 _stone = stone ?? Stone;
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;
    private static readonly Vector3 Stone = new(0.36f, 0.335f, 0.275f), Moss = new(0.62f, 0.78f, 0.36f);
    private const float Bevel = 0.035f;

    /// <summary>The wall that was built last, course by course, for whatever grows on it.</summary>
    private List<List<Vector2[]>> _blocks = [];
    private List<float> _lines = [];
    private float _thick;

    /// <summary>The tint for stones that lie in a wall painted in an sRGB colour. Joints make a wall darker than its stones.</summary>
    public static Vector3 Match(Vector3 color)
    {
        static float Part(float c, float swatch) => MathF.Pow(c / swatch, 2.2f) * 1.05f;
        return new(Part(color.X, 0.88f), Part(color.Y, 0.86f), Part(color.Z, 0.80f));
    }

    // ---------------------------------------------------------------- walls

    /// <param name="top">How high it still stands at a place.</param>
    public void Wall(float x0, float x1, float thick, Func<float, float> top, ulong seed, params Arch[] arches)
    {
        _thick = thick;
        float high = 0;
        for (float x = x0; x <= x1; x += 0.2f) high = MathF.Max(high, top(x));
        _lines = Courses(high + 0.3f, seed, arches);
        _blocks = [];
        for (int c = 0; c < _lines.Count - 1; c++)
        {
            float y0 = _lines[c], y1 = _lines[c + 1], mid = (y0 + y1) / 2;
            var row = new List<Vector2[]>();
            _blocks.Add(row);
            int n = 0;
            for (float x = x0; x < x1 - 1e-3f; n++)
            {
                float length = (0.46f + 0.52f * Noise.Hash(c, n, seed)) * (n == 0 && c % 2 == 1 ? 0.55f : 1) * (lod == 2 ? 2 : 1), end = x1 - x - length < 0.34f ? x1 : x + length;
                // Ends are never quite straight.
                float from0 = x > x0 ? x : x0 + 0.08f * Noise.Hash(c, 1, seed + 2), to0 = end < x1 ? end : x1 - 0.08f * Noise.Hash(c, 2, seed + 2);
                foreach (var shape in Cut(from0, to0, y0, y1, arches))
                {
                    float at = shape.Average(p => p.X);
                    if (mid + 0.26f * (Noise.Hash(c, n, seed + 1) - 0.5f) > top(at)) continue;
                    // Nothing floats.
                    float from = shape.Min(p => p.X), to = shape.Max(p => p.X);
                    if (c > 0 && !new[] { 0.2f, 0.5f, 0.8f }.Any(s => new Vector2(from + (to - from) * s, y0 - 0.03f) is var p && (Covered(p) || arches.Any(a => InRing(a, p, top))))) continue;
                    row.Add(shape);
                }
                x = end;
            }
        }
        int salt = 0;
        foreach (var shape in _blocks.SelectMany(r => r))
        {
            Prism(shape, thick / 2, Rng.Key(seed, ++salt), Bare);
            bool Bare(Vector2 p, Vector2 q)
            {
                var d = q - p;
                var out_ = new Vector2(d.Y, -d.X) / MathF.Max(1e-4f, d.Length()) * 0.03f;
                if (p.Y < 0.01f && q.Y < 0.01f) return false;
                return new[] { 0.015f, 0.12f, 0.5f, 0.88f, 0.985f }.Any(s => p + d * s + out_ is var o && !Covered(o) && !arches.Any(a => InRing(a, o, top)));
            }
        }
        foreach (var a in arches) Ring(a, top, seed);
    }

    /// <summary>Lines between the courses. Where an opening begins, or an arch begins or ends, there has to be one.</summary>
    private List<float> Courses(float high, ulong seed, Arch[] arches)
    {
        var marks = arches.SelectMany(a => new[] { a.Sill, a.Spring, a.Spring + a.Rise(Arch.Ring / 2) }).Append(high).Where(y => y > 0.1f && y <= high).Order().ToList();
        var lines = new List<float> { 0 };
        int k = 0;
        foreach (float mark in marks)
        {
            float from = lines[^1];
            if (mark - from < 0.02f) continue;
            int n = Math.Max(1, (int)MathF.Round((mark - from) / (lod == 2 ? 0.84f : 0.42f)));
            for (int i = 1; i <= n; i++) lines.Add(from + (mark - from) * (i + (i < n ? 0.22f * (Noise.Hash(++k, 3, seed) - 0.5f) : 0)) / n);
        }
        return lines;
    }

    /// <summary>What openings leave of a block.</summary>
    private static List<Vector2[]> Cut(float x0, float x1, float y0, float y1, Arch[] arches)
    {
        float mid = (y0 + y1) / 2;
        var parts = new List<Vector2[]> { new Vector2[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) } };
        foreach (var a in arches)
        {
            if (mid < a.Sill || mid > a.Spring + a.Rise(Arch.Ring / 2)) continue;
            // The stones of the arch hide that its curve is cut straight here.
            float W(float y) => mid < a.Spring ? a.Half : a.HalfAt(y, Arch.Ring / 2);
            float low = W(y0), high = W(y1);
            var left = new List<Vector2[]>();
            foreach (var p in parts)
            {
                float l0 = MathF.Min(p[1].X, a.X - low), l1 = MathF.Min(p[^2].X, a.X - high), r0 = MathF.Max(p[0].X, a.X + low), r1 = MathF.Max(p[^1].X, a.X + high);
                Keep([p[0], new(MathF.Max(l0, p[0].X), y0), new(MathF.Max(l1, p[^1].X), y1), p[^1]]);
                Keep([new(MathF.Min(r0, p[1].X), y0), p[1], p[^2], new(MathF.Min(r1, p[^2].X), y1)]);
            }
            parts = left;
            void Keep(Vector2[] s) { if ((s[1].X - s[0].X + s[2].X - s[3].X) / 2 > 0.03f) left.Add(s); }
        }
        return parts;
    }

    private bool Covered(Vector2 p)
    {
        int c = _lines.BinarySearch(p.Y);
        if (c < 0) c = ~c - 1;
        if (c < 0 || c >= _blocks.Count) return false;
        foreach (var s in _blocks[c])
        {
            bool inside = true;
            for (int i = 0; i < 4 && inside; i++) { Vector2 a = s[i], d = s[(i + 1) % 4] - a; inside = d.X * (p.Y - a.Y) - d.Y * (p.X - a.X) >= -1e-5f; }
            if (inside) return true;
        }
        return false;
    }

    /// <summary>Whether a stone of the arch is there.</summary>
    private static bool Holds(Arch a, int side, float t, Func<float, float> top)
    {
        for (float s = 0.1f; s <= t; s += 0.1f) if (a.On(side, s) is var p && p.Y > top(p.X) + 0.1f) return false;
        return top(a.X + side * (a.Half + 0.2f)) > a.Spring - 0.1f;
    }

    private static bool InRing(Arch a, Vector2 p, Func<float, float> top)
    {
        if (p.Y < a.Spring || p.Y > a.Spring + a.Rise(Arch.Ring)) return false;
        float x = MathF.Abs(p.X - a.X);
        return x <= a.HalfAt(p.Y, Arch.Ring) && x >= a.HalfAt(p.Y) - 0.05f && Holds(a, p.X > a.X ? 1 : -1, MathF.Min(1, (p.Y - a.Spring) / a.Rise()), top);
    }

    private void Ring(Arch a, Func<float, float> top, ulong seed)
    {
        float swept = MathF.Acos((a.Radius - a.Half) / a.Radius) * a.Radius;
        int n = Math.Max(2, (int)MathF.Round(swept / (lod == 2 ? 0.9f : 0.42f)));
        foreach (int side in (int[])[1, -1])
        {
            for (int i = 0; i < n; i++)
            {
                if (!Holds(a, side, (i + 0.5f) / n, top)) break;
                Vector2 p = a.On(side, i / (float)n), q = a.On(side, i / (float)n, Arch.Ring), r = a.On(side, (i + 1f) / n, Arch.Ring), s = a.On(side, (i + 1f) / n);
                Prism(side > 0 ? [p, q, r, s] : [q, p, s, r], _thick / 2 + 0.085f, Rng.Key(seed, 5000 + side * 40 + i), (_, _) => true);
            }
            if (lod == 2 || top(a.X + side * (a.Half + 0.2f)) < a.Spring) continue;
            // Slender columns on both sides, under the arch.
            foreach (int front in (int[])[1, -1])
                Shaft(a, side, front, seed);
        }
        if (a.Sill < 0.1f) return;
        Slab(new(a.X - a.Half - 0.28f, a.Sill - 0.2f, -_thick / 2 - 0.11f), new(a.X + a.Half + 0.28f, a.Sill, _thick / 2 + 0.11f), Rng.Key(seed, 6100));
    }

    private void Shaft(Arch a, int side, int front, ulong seed)
    {
        using var _ = b.Push(Matrix4x4.CreateTranslation(a.X + side * (a.Half - 0.02f), 0, front * (_thick / 2 - 0.02f)));
        using var __ = Tone(Rng.Key(seed, 6000 + side));
        int sides = lod == 0 ? 8 : 5;
        float low = a.Sill, cap = a.Spring;
        if (lod == 0) b.Lathe([new(0.17f, low), new(0.17f, low + 0.1f), new(0.1f, low + 0.2f), new(0.1f, cap - 0.3f), new(0.19f, cap - 0.08f), new(0.19f, cap)], sides, Atlas.Lime); else b.Lathe([new(0.12f, low), new(0.12f, cap)], sides, Atlas.Lime);
    }

    /// <summary>The stones of an arch, set into a wall that something else has built.</summary>
    /// <param name="wide">Of the stones, outwards from the opening.</param>
    /// <param name="holds">Whether the wall still carries a place.</param>
    public void Voussoirs(Arch a, float thick, float wide, Func<Vector2, bool> holds, bool shafts, ulong seed)
    {
        _thick = thick;
        float swept = MathF.Acos((a.Radius - a.Half) / a.Radius) * a.Radius;
        int n = Math.Max(2, (int)MathF.Round(swept / (lod == 0 ? 0.42f : 0.7f)));
        foreach (int side in (int[])[1, -1])
        {
            if (!holds(new(a.X + side * (a.Half + wide / 2), a.Spring - 0.05f))) continue;
            for (int i = 0; i < n; i++)
            {
                if (!holds(a.On(side, (i + 0.5f) / n, wide * 0.7f))) break;
                Vector2 p = a.On(side, i / (float)n, -0.015f), q = a.On(side, i / (float)n, wide), r = a.On(side, (i + 1f) / n, wide), s = a.On(side, (i + 1f) / n, -0.015f);
                Prism(side > 0 ? [p, q, r, s] : [q, p, s, r], thick / 2 + 0.05f, Rng.Key(seed, 5000 + side * 40 + i), (_, _) => true);
            }
            if (shafts && lod == 0) foreach (int front in (int[])[1, -1]) Shaft(a, side, front, seed);
        }
        if (a.Sill > 0.1f && holds(new(a.X, a.Sill - 0.1f)) && holds(new(a.X - a.Half - 0.1f, a.Sill - 0.1f)) && holds(new(a.X + a.Half + 0.1f, a.Sill - 0.1f))) Slab(new(a.X - a.Half - 0.14f, a.Sill - 0.14f, -thick / 2 - 0.08f), new(a.X + a.Half + 0.14f, a.Sill + 0.02f, thick / 2 + 0.08f), Rng.Key(seed, 6100));
    }

    /// <summary>A block through a wall, from its front to its back.</summary>
    public void Through(float x0, float x1, float y0, float y1, float thick, float tilt, ulong seed) =>
        Prism([new(x0, y0), new(x1, y0), new(x1, y1 - tilt), new(x0, y1 + tilt)], thick / 2, seed, (p, q) => p.Y > y0 + 0.01f || q.Y > y0 + 0.01f);

    /// <summary>Two lights under a round window with four leaves.</summary>
    public void Tracery(Arch a, ulong seed)
    {
        const float wide = 0.13f, deep = 0.24f;
        float h = a.Half / 2, r = a.Radius, rs = r / 2, off = r - a.Half;
        int n = lod == 0 ? 6 : lod == 1 ? 4 : 2;
        using var _ = Tone(seed);
        Rib([new(a.X, a.Sill), new(a.X, a.Spring)], wide * 1.25f, deep, false);
        foreach (int light in (int[])[1, -1])
        {
            var small = new Arch(a.X + light * h, h, a.Sill, a.Spring, a.Point);
            Rib([.. Enumerable.Range(0, n + 1).Select(i => small.On(1, i / (float)n)), .. Enumerable.Range(0, n).Reverse().Select(i => small.On(-1, i / (float)n))], wide, deep, false);
        }
        // The circle touches both small arches and the large one.
        float low = 0, high = a.Rise();
        for (int i = 0; i < 30; i++)
        {
            float y = (low + high) / 2;
            if (r - MathF.Sqrt(off * off + y * y) > MathF.Sqrt(rs * rs + y * y) - rs) low = y; else high = y;
        }
        float round = r - MathF.Sqrt(off * off + low * low);
        var middle = new Vector2(a.X, a.Spring + low);
        int m = lod == 0 ? 16 : lod == 1 ? 10 : 6;
        Rib([.. Enumerable.Range(0, m).Select(i => middle + Turn(MathF.Tau * i / m) * (round - 0.02f))], wide, deep, true);
        if (lod == 2) return;
        m = lod == 0 ? 32 : 16;
        Rib([.. Enumerable.Range(0, m).Select(i => MathF.Tau * i / m).Select(t => middle + Turn(t) * (round * (0.42f + 0.42f * MathF.Abs(MathF.Cos(t * 2)))))], wide * 0.6f, deep * 0.7f, true);

        static Vector2 Turn(float t) => new(MathF.Cos(t), MathF.Sin(t));
    }

    /// <summary>A bar of stone along a line, square in section. Lines that close run counter-clockwise.</summary>
    private void Rib(Vector2[] path, float wide, float deep, bool closed)
    {
        int n = path.Length;
        Vector2 Off(int i)
        {
            Vector2 before = path[closed ? (i + n - 1) % n : Math.Max(0, i - 1)], after = path[closed ? (i + 1) % n : Math.Min(n - 1, i + 1)], d = Vector2.Normalize(after - before);
            return new Vector2(d.Y, -d.X) * wide / 2;
        }
        float z = deep / 2;
        for (int i = 0; i < (closed ? n : n - 1); i++)
        {
            int k = (i + 1) % n;
            Vector2 o0 = path[i] + Off(i), o1 = path[k] + Off(k), i0 = path[i] - Off(i), i1 = path[k] - Off(k);
            Face(new(i0, z), new(o0, z), new(o1, z), new(i1, z)); Face(new(o0, -z), new(i0, -z), new(i1, -z), new(o1, -z));
            Face(new(o0, z), new(o0, -z), new(o1, -z), new(o1, z)); Face(new(i0, -z), new(i0, z), new(i1, z), new(i1, -z));
        }
    }

    // ---------------------------------------------------------------- single stones

    private static float Wear(ulong seed, int n) => Noise.Hash(n, 77, seed);

    private IDisposable Tone(ulong seed) => b.Shade(_stone * (0.66f + 0.62f * Wear(seed, 1)) * new Vector3(1, 0.97f + 0.05f * Wear(seed, 2), 0.88f + 0.2f * Wear(seed, 3)));

    private void Face(Vector3 p, Vector3 q, Vector3 r, Vector3 s, float u = 0.1f, float v = 0.1f)
    {
        Vector2 Uv(float x, float y) => Atlas.Lime.Uv(u + x * 0.5f, v + y * 0.4f);
        b.Quad(p, q, r, s, Uv(0, 0), Uv(1, 0), Uv(1, 1), Uv(0, 1));
    }

    /// <summary>A stone with four corners given in front, going through to the back.</summary>
    /// <param name="bare">Whether the side from one corner to the next can be seen.</param>
    private void Prism(Vector2[] s, float z, ulong seed, Func<Vector2, Vector2, bool> bare)
    {
        using var _ = Tone(seed);
        float u = Wear(seed, 4) * 0.5f, v = Wear(seed, 5) * 0.6f;
        foreach (int side in (int[])[1, -1])
        {
            Vector2[] c = side > 0 ? s : [s[1], s[0], s[3], s[2]];
            float push = 0.012f + 0.045f * Wear(seed, side + 8);
            if (lod > 0 || Inset(c) is not { } inner) { Face(new(c[0], side * z), new(c[1], side * z), new(c[2], side * z), new(c[3], side * z), u, v); continue; }
            Vector3 In(int i) => new(inner[i % 4], side * (z + push));
            Vector3 Out(int i) => new(c[i % 4], side * z);
            Face(In(0), In(1), In(2), In(3), u, v);
            for (int i = 0; i < 4; i++) using (b.Shade(i == 2 ? 0.92f : 0.7f)) Face(Out(i), Out(i + 1), In(i + 1), In(i), u, v);
        }
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = s[i], q = s[(i + 1) % 4];
            if (Vector2.Distance(p, q) < 0.01f || !bare(p, q)) continue;
            // Moss grows where rain stays.
            bool lying = q.X < p.X && MathF.Abs(q.Y - p.Y) < 0.5f * (p.X - q.X);
            using (b.Shade(lying ? Vector3.Lerp(Vector3.One, Moss, 0.2f + 0.8f * Wear(seed, 12)) : new Vector3(0.9f))) Face(new(p, z), new(p, -z), new(q, -z), new(q, z), u, v);
        }

        static Vector2[]? Inset(Vector2[] c)
        {
            var result = new Vector2[4];
            // Seen from behind, the corners run the other way in these coordinates.
            float turn = MathF.Sign((c[1].X - c[0].X) * (c[3].Y - c[0].Y) - (c[1].Y - c[0].Y) * (c[3].X - c[0].X));
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = c[i] - c[(i + 3) % 4], d = c[(i + 1) % 4] - c[i];
                if (a.Length() < 0.13f || d.Length() < 0.13f) return null;
                Vector2 n = new Vector2(-a.Y, a.X) / a.Length() * turn, m = new Vector2(-d.Y, d.X) / d.Length() * turn;
                result[i] = c[i] + (n + m) * Bevel / MathF.Max(0.5f, 1 + Vector2.Dot(n, m));
            }
            return result;
        }
    }

    /// <summary>A straight stone between two corners.</summary>
    public void Slab(Vector3 min, Vector3 max, ulong seed)
    {
        using (b.Push(Matrix4x4.CreateTranslation(0, 0, (min.Z + max.Z) / 2)))
            Prism([new(min.X, min.Y), new(max.X, min.Y), new(max.X, max.Y), new(min.X, max.Y)], (max.Z - min.Z) / 2, seed, (p, q) => min.Y > 0.02f || p.Y > min.Y + 0.01f || q.Y > min.Y + 0.01f);
    }

    /// <summary>A stone that lies where it fell. <paramref name="at"/> is the middle of its underside.</summary>
    public void Loose(Vector3 at, Vector3 size, ulong seed, float tilt = 0.12f)
    {
        float r(int n) => Wear(seed, n) - 0.5f;
        using (b.Push(Matrix4x4.CreateFromYawPitchRoll(Wear(seed, 20) * MathF.Tau, r(21) * tilt * 2, r(22) * tilt * 2) * Matrix4x4.CreateTranslation(at)))
        {
            float x = size.X / 2, y = size.Y, c = 0.16f * MathF.Min(x, y);
            Prism([new(-x + c * r(23), -0.04f), new(x + c * r(24), -0.04f), new(x - c * Wear(seed, 25), y - c * Wear(seed, 26)), new(-x + c * Wear(seed, 27), y + c * r(28))], size.Z / 2, seed, (p, q) => p.Y > 0 || q.Y > 0);
        }
    }

    // ---------------------------------------------------------------- things made of stones

    /// <summary>A square pillar on a wider foot.</summary>
    public void Pier(float half, float high, bool whole, ulong seed)
    {
        Slab(new(-half - 0.14f, 0, -half - 0.14f), new(half + 0.14f, 0.36f, half + 0.14f), Rng.Key(seed, 1));
        Slab(new(-half - 0.06f, 0.36f, -half - 0.06f), new(half + 0.06f, 0.52f, half + 0.06f), Rng.Key(seed, 2));
        float y = 0.52f;
        for (int i = 0; y < high - 0.2f; i++)
        {
            float next = MathF.Min(high, y + (lod == 2 ? 1.6f : 0.36f + 0.16f * Wear(seed, i + 30))), h = half + 0.03f * (Wear(seed, i + 60) - 0.5f);
            // Bevels are in front and behind, so every other stone is turned.
            using (b.Push(Matrix4x4.CreateRotationY((i & 1) * MathF.PI / 2 + 0.05f * (Wear(seed, i + 90) - 0.5f))))
            {
                bool last = next > high - 0.2f && !whole;
                Slab(new(-h, y, -h), new(last ? h * 0.1f : h, next, h), Rng.Key(seed, 100 + i));
            }
            y = next;
        }
        if (whole) { Slab(new(-half - 0.09f, y, -half - 0.09f), new(half + 0.09f, y + 0.2f, half + 0.09f), Rng.Key(seed, 3)); Slab(new(-half * 0.8f, y + 0.2f, -half * 0.8f), new(half * 0.8f, y + 0.42f, half * 0.8f), Rng.Key(seed, 4)); }
    }

    /// <summary>A round column with eight faces that has a foot and, if it is whole, a head.</summary>
    public void Column(float r, float high, bool whole, ulong seed)
    {
        int sides = lod == 2 ? 6 : 8;
        using var _ = Tone(seed);
        Slabby(-r * 1.6f, 0, 0.22f);
        b.Lathe([new(r * 1.5f, 0.22f), new(r * 1.5f, 0.32f), new(r * 1.15f, 0.46f)], sides, Atlas.Lime);
        float top = whole ? high - 0.6f : high;
        int drums = lod == 0 ? Math.Max(1, (int)MathF.Round((top - 0.46f) / 0.8f)) : 1, mark = b.Mark;
        for (int i = 0; i < drums; i++)
        {
            float y0 = 0.46f + (top - 0.46f) * i / drums, y1 = 0.46f + (top - 0.46f) * (i + 1) / drums;
            using (b.Shade(0.88f + 0.24f * Wear(seed, i + 40)))
                if (lod == 0) b.Lathe([new(r - 0.035f, y0), new(r, y0 + 0.04f), new(r, y1 - 0.04f), new(r - 0.035f, y1)], sides, Atlas.Lime); else b.Lathe([new(r, y0), new(r, y1)], sides, Atlas.Lime);
        }
        if (!whole)
        {
            b.Lathe([new(r - (lod == 0 ? 0.035f : 0), top), new(0, top)], sides, Atlas.Lime);
            float edge = top - 0.3f;
            b.Reshape(mark, p => p.Y <= edge ? p : p with { Y = p.Y + p.X / r * 0.22f * (p.Y - edge) / 0.3f });
            return;
        }
        b.Lathe([new(r, top), new(r * 1.12f, top + 0.08f), new(r * 1.05f, top + 0.14f), new(r * 1.55f, top + 0.42f)], sides, Atlas.Lime);
        Slabby(-r * 1.65f, top + 0.42f, high);

        void Slabby(float x, float y0, float y1) => b.Box(Atlas.Lime, new(x, y0, x), new(-x, y1, -x), y0 > 0 ? Sides.All : Sides.NoBottom);
    }

    /// <summary>A length of column on its side, with the ring that held it.</summary>
    public void Fallen(float r, float length, ulong seed)
    {
        using var _ = Tone(seed);
        using (b.Push(Matrix4x4.CreateTranslation(0, -length / 2, 0) * Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, r * 0.9f, 0)))
            b.Lathe(lod == 0 ? [new(0, 0), new(r * 1.3f, 0), new(r * 1.3f, 0.16f), new(r, 0.3f), new(r, length * 0.6f), new(r * 0.95f, length * 0.6f + 0.03f), new(r, length * 0.6f + 0.06f), new(r * 0.97f, length), new(0, length - 0.1f)] : [new(0, 0), new(r * 1.1f, 0), new(r, length), new(0, length)], lod == 2 ? 6 : 8, Atlas.Lime);
    }

    /// <summary>Steps up to the back, with the first one at z = 0.</summary>
    public void Stairs(float half, int count, float rise, float tread, ulong seed)
    {
        for (int i = 0; i < count; i++)
        {
            int n = lod == 2 ? 1 : Math.Max(1, (int)MathF.Round(half * 2 / 1.1f));
            float shift = n > 1 ? 0.3f * (Wear(seed, i) - 0.5f) : 0;
            for (int k = 0; k < n; k++)
            {
                float x0 = k == 0 ? -half : -half + 2 * half * k / n + shift, x1 = k == n - 1 ? half : -half + 2 * half * (k + 1) / n + shift;
                Slab(new(x0, 0, -tread * (i + 1) - (i < count - 1 ? 0.1f : 0)), new(x1, rise * (i + 1), -tread * i), Rng.Key(seed, 10 + i * 8 + k));
            }
        }
    }

    /// <summary>Slabs over earth and grass. Some are gone.</summary>
    /// <param name="gone">0 to 1.</param>
    public void Paving(float x0, float x1, float z0, float z1, float y, float gone, ulong seed)
    {
        using (b.Shade(0.75f)) b.Box(Atlas.Grass, new(x0, y - 0.3f, z0), new(x1, y - 0.03f, z1), Sides.Top);
        float size = lod == 2 ? 2.4f : 0.95f;
        int rows = Math.Max(1, (int)MathF.Round((z1 - z0) / size));
        for (int k = 0; k < rows; k++)
        {
            float a = z0 + (z1 - z0) * k / rows, c = z0 + (z1 - z0) * (k + 1) / rows, x = x0;
            for (int i = 0; x < x1 - 0.01f; i++)
            {
                float length = size * (0.75f + 0.8f * Noise.Hash(i, k, seed)), end = x1 - x - length < 0.45f ? x1 : x + length;
                var stone = Rng.Key(seed, 100 + k * 64 + i);
                float away = 0.5f + 0.6f * Noise.Value((x + end) * 0.35f, (a + c) * 0.35f, seed + 3) + 0.3f * (Wear(stone, 30) - 0.5f);
                if (away > gone) Paver(new(x, a), new(end, c), y, stone);
                x = end;
            }
        }
    }

    private void Paver(Vector2 min, Vector2 max, float y, ulong seed)
    {
        const float gap = 0.03f, slope = 0.05f;
        float up = y + 0.035f * (Wear(seed, 31) - 0.3f), tip = 0.03f * (Wear(seed, 32) - 0.5f);
        using var _ = Tone(seed);
        Vector3 P(float x, float z, float h) => new(x, h, z);
        Vector3 a = P(min.X + gap, max.Y - gap, y - 0.05f), c = P(max.X - gap, max.Y - gap, y - 0.05f), d = P(max.X - gap, min.Y + gap, y - 0.05f), e = P(min.X + gap, min.Y + gap, y - 0.05f);
        Vector3 a1 = P(min.X + gap + slope, max.Y - gap - slope, up + tip), c1 = P(max.X - gap - slope, max.Y - gap - slope, up - tip), d1 = P(max.X - gap - slope, min.Y + gap + slope, up - tip), e1 = P(min.X + gap + slope, min.Y + gap + slope, up + tip);
        float u = Wear(seed, 4) * 0.5f, v = Wear(seed, 5) * 0.6f;
        using (b.Shade(Vector3.Lerp(Vector3.One, Moss, 0.5f * Wear(seed, 33)))) Face(a1, c1, d1, e1, u, v);
        if (lod > 0) return;
        using (b.Shade(0.7f)) { Face(a, c, c1, a1, u, v); Face(c, d, d1, c1, u, v); Face(d, e, e1, d1, u, v); Face(e, a, a1, e1, u, v); }
    }

    /// <summary>What came down, thickest in the middle.</summary>
    public void Rubble(float radius, int count, ulong seed)
    {
        if (lod == 2) count = Math.Max(1, count / 5); else if (lod == 1) count = Math.Max(1, count / 2);
        for (int i = 0; i < count; i++)
        {
            float a = Wear(seed, i * 5) * MathF.Tau, far = MathF.Sqrt((i + 0.4f) / count), big = (1.15f - 0.7f * far) * (0.7f + 0.5f * Wear(seed, i * 5 + 1)) * (lod == 0 ? 1 : lod == 1 ? 1.2f : 1.8f);
            Loose(new(MathF.Sin(a) * radius * far, MathF.Max(0, 0.55f * (0.6f - far)) * MathF.Min(1, radius), MathF.Cos(a) * radius * far), new(0.62f * big, 0.38f * big, 0.44f * big), Rng.Key(seed, 900 + i), 0.3f);
        }
    }

    // ---------------------------------------------------------------- what grows

    /// <summary>Ivy that hangs from the top of the last wall, on one of its faces.</summary>
    public void Vines(float x0, float x1, int side, float amount, ulong seed) => Vines(x0, x1, side, amount, seed, _lines[^1], _thick, Covered);

    /// <param name="high">Not lower than the highest place of the wall.</param>
    /// <param name="covered">Whether there is wall behind a place.</param>
    public void Vines(float x0, float x1, int side, float amount, ulong seed, float high, float thick, Func<Vector2, bool> covered)
    {
        int strands = (int)MathF.Round((x1 - x0) * amount);
        for (int i = 0; i < strands; i++)
        {
            float x = x0 + (x1 - x0) * (i + 0.15f + 0.7f * Wear(seed, i * 9)) / strands, y = high;
            while (y > 0.2f && !covered(new(x, y))) y -= 0.1f;
            if (y <= 0.2f) continue;
            float length = MathF.Min(y, 0.8f + 3.6f * Wear(seed, i * 9 + 1) * Wear(seed, i * 9 + 2) + 0.4f), step = lod == 0 ? 0.13f : lod == 1 ? 0.3f : 0.75f, sway = Wear(seed, i * 9 + 3) * 6;
            for (float down = -0.12f; down < length; down += step)
            {
                float share = MathF.Max(0, down) / length, wide = 0.42f * (1 - 0.72f * share);
                for (int k = 0; k < 2; k++)
                {
                    var leafy = Rng.Key(seed, i * 4096 + (int)((down + 0.2f) * 100) * 2 + k);
                    var at = new Vector2(x + (Wear(leafy, 1) - 0.5f) * 2 * wide + 0.12f * MathF.Sin(down * 1.7f + sway), y - down - 0.1f * Wear(leafy, 2));
                    if (!covered(down > 0.1f ? at : at with { Y = MathF.Min(at.Y, y) - 0.12f })) continue;
                    at.Y = MathF.Max(at.Y, lod == 0 ? 0.2f : lod == 1 ? 0.4f : 0.65f); // leaves grow with the distance, and must not reach into the ground
                    Leaf(new Vector3(at, side * (thick / 2 + 0.07f + 0.09f * Wear(leafy, 3))), new Vector3(0, 0, side), leafy);
                }
            }
        }
    }

    private void Leaf(Vector3 at, Vector3 out_, ulong seed) => Leaf(b, leaf, at, out_, seed, lod == 0 ? 1 : lod == 1 ? 1.7f : 2.8f);

    public static void Leaf(MeshBuilder b, Vector3 leaf, Vector3 at, Vector3 out_, ulong seed, float scale)
    {
        float s = scale * (0.13f + 0.09f * Wear(seed, 5)), roll = (Wear(seed, 6) - 0.5f) * 1.7f;
        var right = Vector3.Normalize(Vector3.Cross(Y, out_));
        Vector3 up = Y * MathF.Cos(roll) + right * MathF.Sin(roll), across = right * MathF.Cos(roll) - Y * MathF.Sin(roll);
        up += out_ * (0.35f * (Wear(seed, 7) - 0.75f));
        Vector3 top = at + up * s, tip = at - up * s * 1.15f, left = at - across * s * 0.8f - out_ * s * 0.25f, other = at + across * s * 0.8f - out_ * s * 0.25f;
        float u = Wear(seed, 8) * 4, v = Wear(seed, 9) * 0.6f;
        var strip = Atlas.Leaf;
        using (b.Shade(leaf * (0.75f + 0.75f * Wear(seed, 10)) * new Vector3(1 + 0.25f * Wear(seed, 11), 1.05f, 0.8f)))
        {
            b.Triangle(top, left, tip, strip.Uv(u, v + 0.2f), strip.Uv(u + 0.2f, v + 0.1f), strip.Uv(u, v));
            using (b.Shade(1.18f)) b.Triangle(top, tip, other, strip.Uv(u, v + 0.2f), strip.Uv(u, v), strip.Uv(u + 0.2f, v + 0.1f));
        }
    }

    /// <summary>Grass that comes up between stones. Blades can be seen from both sides.</summary>
    public void Tuft(Vector3 at, ulong seed)
    {
        if (lod > 0) return;
        using var _ = b.Shade(leaf * 1.5f * new Vector3(1.1f, 1, 0.7f));
        for (int i = 0; i < 5; i++)
        {
            float a = MathF.Tau * (i + Wear(seed, i)) / 5, high = 0.16f + 0.2f * Wear(seed, i + 10);
            Vector3 way = new(MathF.Sin(a), 0, MathF.Cos(a)), side = new Vector3(way.Z, 0, -way.X) * 0.035f, foot = at + way * 0.05f, tip = foot + way * high * 0.5f + Y * high;
            var uv = Atlas.Grass.Uv(0.5f, 0.5f);
            b.Triangle(foot - side, foot + side, tip, uv, uv, uv); b.Triangle(foot + side, foot - side, tip, uv, uv, uv);
        }
    }
}
