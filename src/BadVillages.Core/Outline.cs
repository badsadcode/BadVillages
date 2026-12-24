using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// Draws one line around a set of places. It leaves out bays too narrow to be worth following, the way somebody who pays
/// for a wall by the metre would.
/// </summary>
internal sealed class Outline
{
    private const float Cell = 1, Bay = 26;
    private readonly int _side;
    private readonly float _origin, _reach;
    private readonly bool[] _core;

    public Outline(float size)
    {
        // Room around the land for lines that swing out over its border before they are pulled back in.
        _side = (int)MathF.Ceiling((size + 2 * Bay + 40) / Cell);
        _origin = -_side * Cell / 2;
        _reach = size / 2 - 6;
        _core = new bool[_side * _side];
    }

    private Outline(Outline other) => (_side, _origin, _reach, _core) = (other._side, other._origin, other._reach, [.. other._core]);
    public Outline Copy() => new(this);

    public void Add(Vector2 p)
    {
        int x = (int)((p.X - _origin) / Cell), z = (int)((p.Y - _origin) / Cell);
        if (x >= 0 && z >= 0 && x < _side && z < _side) _core[z * _side + x] = true;
    }

    public void Add(in Obb area) { foreach (var p in area.Samples(Cell * 0.9f)) Add(p); }

    public void Add(Vector2 centre, float radius)
    {
        for (float z = -radius; z <= radius; z += Cell) for (float x = -radius; x <= radius; x += Cell) if (x * x + z * z <= radius * radius) Add(centre + new Vector2(x, z));
    }

    /// <summary>The corners of a line about <paramref name="margin"/> metres away from everything but never closer to the end of the land than a wall can stand, once around the piece with the most in it. Null if there is nothing.</summary>
    public List<Vector2>? Trace(float margin)
    {
        // Grown by a lot and shrunk again by nearly as much: narrow bays fill up and stay filled.
        var far = Distances(_core);
        var wide = new bool[far.Length];
        for (int i = 0; i < wide.Length; i++) wide[i] = far[i] > Bay * Bay;
        var back = Distances(wide);
        var inside = new bool[far.Length];
        for (int i = 0; i < inside.Length; i++) inside[i] = back[i] > (Bay - margin) * (Bay - margin) && MathF.Abs(_origin + (i % _side + 0.5f) * Cell) < _reach && MathF.Abs(_origin + (i / _side + 0.5f) * Cell) < _reach;
        if (Largest(inside) is not { } start) return null;

        // Along the edges of the squares, with the inside always on the same hand.
        bool In(int x, int z) => x >= 0 && z >= 0 && x < _side && z < _side && inside[z * _side + x];
        var line = new List<Vector2>();
        int cx = start % _side, cz = start / _side, dx = 1, dz = 0, sx = cx, sz = cz;
        do
        {
            line.Add(new Vector2(_origin + cx * Cell, _origin + cz * Cell));
            (cx, cz) = (cx + dx, cz + dz);
            // The two squares ahead of this corner. The inside is on the hand (-dz, dx).
            bool inner = In(cx + (dx - dz - 1) / 2, cz + (dz + dx - 1) / 2), outer = In(cx + (dx + dz - 1) / 2, cz + (dz - dx - 1) / 2);
            if (!inner) (dx, dz) = (-dz, dx);
            else if (outer) (dx, dz) = (dz, -dx);
        }
        while ((cx, cz) != (sx, sz) && line.Count < inside.Length);

        int n = line.Count;
        var even = Enumerable.Range(0, n).Select(i => Enumerable.Range(i - 4, 9).Aggregate(Vector2.Zero, (sum, k) => sum + line[((k % n) + n) % n]) / 9).ToList();
        return Simplify(even, 1.7f);
    }

    /// <summary>A square on the border of the largest patch, with nothing above it.</summary>
    private int? Largest(bool[] inside)
    {
        var seen = new bool[inside.Length];
        int? best = null;
        int most = 0;
        for (int i = 0; i < inside.Length; i++)
        {
            if (!inside[i] || seen[i]) continue;
            int count = 0;
            var open = new Stack<int>([i]);
            seen[i] = true;
            while (open.TryPop(out int k))
            {
                if (_core[k]) count++;
                foreach (int j in (int[])[k - 1, k + 1, k - _side, k + _side])
                    if (j >= 0 && j < inside.Length && inside[j] && !seen[j]) { seen[j] = true; open.Push(j); }
            }
            if (count > most) (best, most) = (i, count);
        }
        return best;
    }

    /// <summary>Drops corners as long as the line stays within so many metres of all of them.</summary>
    private static List<Vector2> Simplify(List<Vector2> ring, float tolerance)
    {
        int a = 0, b = Enumerable.Range(0, ring.Count).MaxBy(i => Vector2.DistanceSquared(ring[0], ring[i]));
        a = Enumerable.Range(0, ring.Count).MaxBy(i => Vector2.DistanceSquared(ring[b], ring[i]));
        List<Vector2> turned = [.. ring[a..], .. ring[..a], ring[a]];
        int far = (b - a + ring.Count) % ring.Count;
        var keep = new SortedSet<int> { 0, far };
        Cut(0, far);
        Cut(far, turned.Count - 1);
        return [.. keep.Select(i => turned[i])];

        void Cut(int from, int to)
        {
            float worst = tolerance; int at = -1;
            var d = turned[to] - turned[from];
            for (int i = from + 1; i < to; i++)
            {
                float t = Math.Clamp(Vector2.Dot(turned[i] - turned[from], d) / MathF.Max(d.LengthSquared(), 1e-6f), 0, 1), off = Vector2.Distance(turned[i], turned[from] + d * t);
                if (off > worst) (worst, at) = (off, i);
            }
            if (at < 0) return;
            keep.Add(at);
            Cut(from, at);
            Cut(at, to);
        }
    }

    /// <summary>Square of the distance to the nearest marked square, in metres (Felzenszwalb and Huttenlocher's transform).</summary>
    private float[] Distances(bool[] marked)
    {
        const float none = 1e8f;
        var map = new float[marked.Length];
        for (int i = 0; i < map.Length; i++) map[i] = marked[i] ? 0 : none;
        Parallel.For(0, _side, x => Pass(x, _side));
        Parallel.For(0, _side, z => Pass(z * _side, 1));
        for (int i = 0; i < map.Length; i++) map[i] *= Cell * Cell;
        return map;

        void Pass(int first, int step)
        {
            var f = new float[_side];
            for (int i = 0; i < _side; i++) f[i] = map[first + i * step];
            var parabola = new int[_side];
            var from = new float[_side + 1];
            int k = 0;
            (from[0], from[1]) = (float.NegativeInfinity, float.PositiveInfinity);
            for (int q = 1; q < _side; q++)
            {
                float s;
                while ((s = (f[q] + (float)q * q - f[parabola[k]] - (float)parabola[k] * parabola[k]) / (2 * q - 2 * parabola[k])) <= from[k]) k--;
                parabola[++k] = q;
                (from[k], from[k + 1]) = (s, float.PositiveInfinity);
            }
            k = 0;
            for (int q = 0; q < _side; q++)
            {
                while (from[k + 1] < q) k++;
                map[first + q * step] = (q - parabola[k]) * (float)(q - parabola[k]) + f[parabola[k]];
            }
        }
    }
}
