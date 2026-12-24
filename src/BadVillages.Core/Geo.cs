using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// A rotated rectangle on the ground. 2D points are (world X, world Z).
/// Local +Z is the front: the side with the door, or the side of a plot that touches the street.
/// </summary>
public readonly record struct Obb(Vector2 Center, Vector2 Half, float Yaw)
{
    public Vector2 AxisX => new(MathF.Cos(Yaw), -MathF.Sin(Yaw));
    public Vector2 AxisZ => new(MathF.Sin(Yaw), MathF.Cos(Yaw));

    public Vector2 ToWorld(float x, float z) => Center + AxisX * x + AxisZ * z;
    public Vector2 ToLocal(Vector2 p) => new(Vector2.Dot(p - Center, AxisX), Vector2.Dot(p - Center, AxisZ));
    public Obb Grow(float margin) => this with { Half = Half + new Vector2(margin) };
    public Vector2[] Corners() => [ToWorld(-Half.X, -Half.Y), ToWorld(Half.X, -Half.Y), ToWorld(Half.X, Half.Y), ToWorld(-Half.X, Half.Y)];
    public float Radius => Half.Length();

    public bool Contains(Vector2 p)
    {
        var l = ToLocal(p);
        return MathF.Abs(l.X) <= Half.X && MathF.Abs(l.Y) <= Half.Y;
    }

    /// <summary>Distance from a point to the rectangle; 0 inside.</summary>
    public float Distance(Vector2 p) => Vector2.Max(Vector2.Abs(ToLocal(p)) - Half, Vector2.Zero).Length();

    public bool Overlaps(in Obb other)
    {
        var d = other.Center - Center;
        foreach (var axis in (ReadOnlySpan<Vector2>)[AxisX, AxisZ, other.AxisX, other.AxisZ])
            if (MathF.Abs(Vector2.Dot(d, axis)) >= Reach(this, axis) + Reach(other, axis)) return false;
        return true;

        static float Reach(in Obb o, Vector2 axis) =>
            o.Half.X * MathF.Abs(Vector2.Dot(o.AxisX, axis)) + o.Half.Y * MathF.Abs(Vector2.Dot(o.AxisZ, axis));
    }

    /// <summary>Points covering the rectangle, edges included, no more than <paramref name="step"/> apart.</summary>
    public IEnumerable<Vector2> Samples(float step)
    {
        int nx = Math.Max(1, (int)MathF.Ceiling(Half.X * 2 / step)), nz = Math.Max(1, (int)MathF.Ceiling(Half.Y * 2 / step));
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
                yield return ToWorld(Half.X * (2f * i / nx - 1), Half.Y * (2f * j / nz - 1));
    }
}

/// <summary>A path on the ground, measured in metres along its length.</summary>
public sealed class Polyline
{
    private readonly float[] _along;

    public Vector2[] Points { get; }
    public float Length => _along[^1];
    /// <summary>Whether it ends where it starts.</summary>
    public bool IsLoop { get; }

    public Polyline(IReadOnlyList<Vector2> points)
    {
        Points = [.. points];
        IsLoop = Points.Length > 3 && Points[0] == Points[^1];
        _along = new float[Points.Length];
        for (int i = 1; i < Points.Length; i++) _along[i] = _along[i - 1] + Vector2.Distance(Points[i - 1], Points[i]);
    }

    public (Vector2 Position, Vector2 Tangent) At(float distance)
    {
        distance = Math.Clamp(distance, 0, Length);
        int i = Array.BinarySearch(_along, distance);
        if (i < 0) i = ~i;
        i = Math.Clamp(i, 1, Points.Length - 1);
        Vector2 a = Points[i - 1], b = Points[i];
        float t = (distance - _along[i - 1]) / MathF.Max(_along[i] - _along[i - 1], 1e-6f);
        // A central difference turns smoothly from one segment to the next.
        int last = Points.Length - 1;
        var tangent = Points[i + 1 > last ? IsLoop ? 1 : last : i + 1] - Points[i - 2 < 0 ? IsLoop ? last - 1 : 0 : i - 2];
        return (Vector2.Lerp(a, b, t), Vector2.Normalize(tangent));
    }

    /// <summary>Distance to the path and how far along it the closest point is.</summary>
    public (float Distance, float Along) Closest(Vector2 p)
    {
        float best = float.MaxValue, along = 0;
        for (int i = 1; i < Points.Length; i++)
        {
            Vector2 a = Points[i - 1], ab = Points[i] - a;
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-9f), 0, 1);
            float d = Vector2.DistanceSquared(p, a + ab * t);
            if (d < best) (best, along) = (d, _along[i - 1] + t * (_along[i] - _along[i - 1]));
        }
        return (MathF.Sqrt(best), along);
    }

    /// <summary>A curve that passes through every point (Catmull-Rom), resampled at an even spacing. Ends where it starts if the points do.</summary>
    public static Polyline Through(IReadOnlyList<Vector2> points, float spacing)
    {
        int last = points.Count - 1;
        bool loop = points.Count > 3 && points[0] == points[last];
        Vector2 P(int i) => i < 0 ? loop ? points[last - 1] : 2 * points[0] - points[1] : i > last ? loop ? points[1] : 2 * points[last] - points[last - 1] : points[i];
        var fine = new List<Vector2> { points[0] };
        for (int i = 0; i < last; i++)
        {
            Vector2 a = P(i - 1), b = P(i), c = P(i + 1), d = P(i + 2);
            // Centripetal spacing: no loops or overshoot where points are uneven.
            float t1 = Knot(a, b), t2 = t1 + Knot(b, c), t3 = t2 + Knot(c, d);
            int steps = Math.Max(2, (int)(Vector2.Distance(b, c) / spacing * 3));
            for (int k = 1; k <= steps; k++)
            {
                float t = t1 + (t2 - t1) * k / steps;
                Vector2 ab = Mix(a, b, 0, t1, t), bc = Mix(b, c, t1, t2, t), cd = Mix(c, d, t2, t3, t);
                fine.Add(k == steps ? c : Mix(Mix(ab, bc, 0, t2, t), Mix(bc, cd, t1, t3, t), t1, t2, t));
            }
        }
        var raw = new Polyline(fine);
        int n = Math.Max(loop ? 4 : 2, (int)MathF.Round(raw.Length / spacing));
        var even = Enumerable.Range(0, n + 1).Select(i => raw.At(raw.Length * i / n).Position).ToArray();
        (even[0], even[^1]) = (points[0], points[last]);
        return new Polyline(even);

        static float Knot(Vector2 p, Vector2 q) => MathF.Max(MathF.Sqrt(Vector2.Distance(p, q)), 1e-3f);
        static Vector2 Mix(Vector2 p, Vector2 q, float from, float to, float t) => p + (q - p) * ((t - from) / (to - from));
    }

    /// <summary>A uniform cubic B-spline that keeps the end points, resampled at an even spacing.</summary>
    public static Polyline Smooth(IReadOnlyList<Vector2> control, float spacing)
    {
        var fine = new List<Vector2>();
        Vector2 C(int i) => i < 0 ? 2 * control[0] - control[Math.Min(-i, control.Count - 1)]
            : i >= control.Count ? 2 * control[^1] - control[Math.Max(2 * control.Count - 2 - i, 0)] : control[i];
        for (int i = 0; i < control.Count - 1; i++)
            for (int k = 0; k < 12; k++)
            {
                float t = k / 12f, s = 1 - t;
                fine.Add((s * s * s * C(i - 1) + (3 * t * t * t - 6 * t * t + 4) * C(i) + (3 * s * s * s - 6 * s * s + 4) * C(i + 1) + t * t * t * C(i + 2)) / 6);
            }
        fine.Add(control[^1]);
        var raw = new Polyline(fine);
        int n = Math.Max(2, (int)MathF.Round(raw.Length / spacing));
        return new Polyline([.. Enumerable.Range(0, n + 1).Select(i => raw.At(raw.Length * i / n).Position)]);
    }
}

/// <summary>An area on the ground. The last point connects back to the first.</summary>
public sealed class Polygon
{
    private readonly Vector2 _min, _max;

    public Vector2[] Points { get; }
    public float Area { get; }
    public Vector2 Centre { get; }

    public Polygon(IReadOnlyList<Vector2> points)
    {
        Points = [.. points];
        (_min, _max) = (Points.Aggregate(Vector2.Min), Points.Aggregate(Vector2.Max));
        float twice = 0;
        var sum = Vector2.Zero;
        foreach (var (a, b) in Edges())
        {
            float cross = (a.X - _min.X) * (b.Y - _min.Y) - (b.X - _min.X) * (a.Y - _min.Y);
            twice += cross;
            sum += (a + b - 2 * _min) * cross;
        }
        Area = MathF.Abs(twice) / 2;
        Centre = Area > 0.01f ? _min + sum / (3 * twice) : (_min + _max) / 2;
    }

    private IEnumerable<(Vector2 From, Vector2 To)> Edges()
    {
        for (int i = 0; i < Points.Length; i++) yield return (Points[i], Points[(i + 1) % Points.Length]);
    }

    public bool Contains(Vector2 p)
    {
        if (p.X < _min.X || p.Y < _min.Y || p.X > _max.X || p.Y > _max.Y) return false;
        bool inside = false;
        for (int i = 0, j = Points.Length - 1; i < Points.Length; j = i++)
        {
            Vector2 a = Points[i], b = Points[j];
            if (a.Y > p.Y != b.Y > p.Y && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    /// <summary>Metres to the edge, negative inside. Beyond <paramref name="care"/> metres only roughly right.</summary>
    public float Distance(Vector2 p, float care = 1000)
    {
        float box = Vector2.Max(Vector2.Max(_min - p, p - _max), Vector2.Zero).Length();
        if (box > care) return box;
        float best = float.MaxValue;
        for (int i = 0, j = Points.Length - 1; i < Points.Length; j = i++)
        {
            Vector2 a = Points[j], ab = Points[i] - a;
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-9f), 0, 1);
            best = MathF.Min(best, Vector2.DistanceSquared(p, a + ab * t));
        }
        return Contains(p) ? -MathF.Sqrt(best) : MathF.Sqrt(best);
    }

    /// <summary>Whether a rectangle comes closer than <paramref name="margin"/> metres.</summary>
    public bool Touches(in Obb area, float margin)
    {
        if (Distance(area.Center, area.Radius + margin) > area.Radius + margin) return false;
        foreach (var p in Points) if (area.Distance(p) < margin) return true;
        foreach (var p in area.Samples(3)) if (Distance(p) < margin) return true;
        return false;
    }

    /// <summary>Whether a rectangle lies inside, at least <paramref name="margin"/> metres from the edge.</summary>
    public bool Holds(in Obb area, float margin)
    {
        foreach (var p in area.Samples(3)) if (Distance(p) > -margin) return false;
        return true;
    }

    /// <summary>Corner indices of triangles that fill it, by cutting off ears. Seen from above, so that they face +Y.</summary>
    public List<int> Triangulate()
    {
        float turn = Edges().Sum(e => (e.To.X - e.From.X) * (e.To.Y + e.From.Y));
        var left = Enumerable.Range(0, Points.Length).ToList();
        if (turn < 0) left.Reverse(); // now every convex corner has a negative cross product in (x, z)
        var result = new List<int>();
        while (left.Count > 2)
        {
            int ear = -1;
            float widest = float.MaxValue;
            for (int i = 0; i < left.Count && ear < 0; i++)
            {
                Vector2 a = Points[left[(i + left.Count - 1) % left.Count]], b = Points[left[i]], c = Points[left[(i + 1) % left.Count]];
                if (Cross(a, b, c) < 0 && !left.Any(k => Points[k] != a && Points[k] != b && Points[k] != c && Inside(Points[k], a, b, c))) ear = i;
            }
            // Only a line that crosses itself has no ear. Cut its sharpest corner and carry on.
            if (ear < 0)
                for (int i = 0; i < left.Count; i++)
                    if (Cross(Points[left[(i + left.Count - 1) % left.Count]], Points[left[i]], Points[left[(i + 1) % left.Count]]) is var cross && cross < widest) (ear, widest) = (i, cross);
            result.AddRange([left[(ear + left.Count - 1) % left.Count], left[ear], left[(ear + 1) % left.Count]]);
            left.RemoveAt(ear);
        }
        return result;

        static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c) => Cross(a, b, p) <= 0 && Cross(b, c, p) <= 0 && Cross(c, a, p) <= 0;
    }
}

public static class Curve
{
    public static float Smooth(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
