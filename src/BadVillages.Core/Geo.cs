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

    public Polyline(IReadOnlyList<Vector2> points)
    {
        Points = [.. points];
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
        var tangent = Points[Math.Min(i + 1, Points.Length - 1)] - Points[Math.Max(i - 2, 0)];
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

public static class Curve
{
    public static float Smooth(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
