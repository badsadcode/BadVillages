using System.Numerics;
using System.Runtime.InteropServices;

namespace BadVillages.Core;

/// <param name="Color">Linear RGBA8, multiplied with the texture.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector2 Uv, uint Color);

public sealed class MeshData(Vertex[] vertices, int[] indices)
{
    public Vertex[] Vertices { get; } = vertices;
    public int[] Indices { get; } = indices;
    public int TriangleCount => Indices.Length / 3;
    public (Vector3 Min, Vector3 Max) Bounds { get; } = vertices.Length == 0 ? (Vector3.Zero, Vector3.Zero)
        : vertices.Aggregate((Min: new Vector3(float.MaxValue), Max: new Vector3(float.MinValue)), (b, v) => (Vector3.Min(b.Min, v.Position), Vector3.Max(b.Max, v.Position)));
}

/// <summary>Collects flat faces. Corners go counter-clockwise seen from outside. Faces too small to see are dropped.</summary>
public sealed class MeshBuilder
{
    private readonly List<Vertex> _vertices = [];
    private readonly List<int> _indices = [];
    private bool _round;

    public Matrix4x4 Transform { get; set; } = Matrix4x4.Identity;
    /// <summary>Set for buildings that are modelled in more detail than usual.</summary>
    public Detailing? Detail { get; init; }
    /// <summary>Brightness and hue of the next faces, on top of the texture.</summary>
    public Vector3 Tint { get; set; } = Vector3.One;

    /// <summary>Where the next corner goes; see <see cref="Reshape"/>.</summary>
    public int Mark => _vertices.Count;

    /// <summary>Moves every corner added since <paramref name="mark"/>, in the coordinates that are current now. Light falls as if nothing had moved, so only small changes look right.</summary>
    public void Reshape(int mark, Func<Vector3, Vector3> move)
    {
        if (!Matrix4x4.Invert(Transform, out var back)) return;
        for (int i = mark; i < _vertices.Count; i++) _vertices[i] = _vertices[i] with { Position = Vector3.Transform(move(Vector3.Transform(_vertices[i].Position, back)), Transform) };
    }

    public MeshData Build() => new([.. _vertices], [.. _indices]);

    public IDisposable Push(Matrix4x4 local)
    {
        var before = Transform;
        Transform = local * Transform;
        return new Restore(() => Transform = before);
    }

    public IDisposable Shade(float brightness) => Shade(new Vector3(brightness));

    public IDisposable Shade(Vector3 tint)
    {
        var before = Tint;
        Tint *= tint;
        return new Restore(() => Tint = before);
    }

    /// <summary>Shades the next faces as parts of a round shape around the Y axis: each corner looks away from the axis, or towards it if its face does.</summary>
    public IDisposable Round()
    {
        bool before = _round;
        _round = true;
        return new Restore(() => _round = before);
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
    {
        if (Vector3.DistanceSquared(a, d) < 1e-6f || Vector3.DistanceSquared(a, b) < 1e-6f) Triangle(b, c, Vector3.DistanceSquared(a, d) < 1e-6f ? a : d, ub, uc, Vector3.DistanceSquared(a, d) < 1e-6f ? ua : ud);
        else if (Vector3.DistanceSquared(b, c) < 1e-6f || Vector3.DistanceSquared(c, d) < 1e-6f) Triangle(a, b, d, ua, ub, ud);
        else if (Detail is not null && Twisted(a, b, c, d)) { Triangle(a, b, c, ua, ub, uc); Triangle(a, c, d, ua, uc, ud); }
        else Polygon([a, b, c, d], [ua, ub, uc, ud]);
    }

    /// <summary>Whether the two halves of a quad look in such different directions that they cannot share a normal.</summary>
    internal static bool Twisted(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Vector3 one = Vector3.Cross(b - a, c - a), two = Vector3.Cross(c - a, d - a), both = one + two;
        return Vector3.Dot(one, both) <= 0.3f * one.Length() * both.Length() || Vector3.Dot(two, both) <= 0.3f * two.Length() * both.Length();
    }

    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc) => Polygon([a, b, c], [ua, ub, uc]);

    public void Polygon(ReadOnlySpan<Vector3> points, ReadOnlySpan<Vector2> uvs)
    {
        var normal = Vector3.Zero;
        for (int i = 1; i < points.Length - 1; i++) normal += Vector3.Cross(points[i] - points[0], points[i + 1] - points[0]);
        if (normal.Length() < 1e-5f) return;
        normal = Vector3.Normalize(normal);
        var middle = Vector3.Zero;
        if (_round) foreach (var p in points) middle += p;
        int first = _vertices.Count;
        for (int i = 0; i < points.Length; i++) Add(points[i], _round ? Bend(points[i], normal, middle) : normal, uvs[i]);
        for (int i = 1; i < points.Length - 1; i++) Face(first, first + i, first + i + 1);
    }

    private static Vector3 Bend(Vector3 p, Vector3 normal, Vector3 middle)
    {
        Vector3 flat = normal with { Y = 0 }, radial = p with { Y = 0 };
        if (flat.Length() < 1e-3f || radial.Length() < 1e-2f) return normal;
        return Vector3.Normalize(radial) * (flat.Length() * MathF.Sign(Vector3.Dot(flat, middle))) + Vector3.UnitY * normal.Y;
    }

    /// <summary>A triangle shaded as part of a ball around the origin with radii <paramref name="ball"/>, darkening towards <paramref name="under"/> at the bottom.</summary>
    public void Soft(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, Vector3 ball, float under)
    {
        if (Vector3.Cross(b - a, c - a).Length() < 1e-4f) return;
        int first = _vertices.Count;
        // Half faceted, half round: leaves should not look like a polished ball.
        var flat = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        foreach (var (p, uv) in new[] { (a, ua), (b, ub), (c, uc) })
            using (Shade(under + (1 - under) * Curve.Smooth(-1, 0.7f, p.Y / ball.Y)))
                Add(p, Vector3.Normalize(flat * 0.45f + Vector3.Normalize(p / (ball * ball))), uv);
        Face(first, first + 1, first + 2);
    }

    /// <summary>A round shape around the Y axis from (radius, height) pairs, bottom to top.</summary>
    public void Lathe(ReadOnlySpan<Vector2> profile, int sides, Strip strip, float turn = 0) =>
        Lathe(profile, sides, turn, (around, circumference, length, end) => strip.Uv(circumference * around, end * MathF.Min(1, length / strip.Height)));

    public void Lathe(ReadOnlySpan<Vector2> profile, int sides, Tile tile) => Lathe(profile, sides, 0, (around, _, _, end) => tile.Uv(around, end));

    private void Lathe(ReadOnlySpan<Vector2> profile, int sides, float turn, Func<float, float, float, float, Vector2> uv)
    {
        for (int r = 0; r < profile.Length - 1; r++)
        {
            Vector2 low = profile[r], high = profile[r + 1], along = high - low;
            if (along.LengthSquared() < 1e-8f) continue;
            var outward = Vector2.Normalize(new Vector2(along.Y, -along.X)); // (radial, up)
            float circumference = MathF.Tau * MathF.Max(low.X, high.X), length = along.Length();
            int first = _vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float angle = turn + MathF.Tau * i / sides;
                Vector3 radial = new(MathF.Sin(angle), 0, MathF.Cos(angle));
                foreach (var (p, end) in new[] { (low, 0f), (high, 1f) })
                    Add(radial * p.X + Vector3.UnitY * p.Y, radial * outward.X + Vector3.UnitY * outward.Y, uv(i / (float)sides, circumference, length, end));
            }
            for (int i = 0; i < sides; i++)
            {
                int a = first + i * 2;
                if (low.X > 1e-4f) Face(a, a + 2, high.X > 1e-4f ? a + 3 : a + 1);
                if (high.X > 1e-4f) Face(a, a + 3, a + 1);
            }
        }
    }

    private void Add(Vector3 position, Vector3 normal, Vector2 uv)
    {
        static uint Byte(float v) => (uint)Math.Clamp((int)MathF.Round(v * 255), 0, 255);
        uint color = Byte(Tint.X) | Byte(Tint.Y) << 8 | Byte(Tint.Z) << 16 | 0xFF000000u;
        _vertices.Add(new Vertex(Vector3.Transform(position, Transform), Vector3.Normalize(Vector3.TransformNormal(normal, Transform)), uv, color));
    }

    private void Face(int a, int b, int c)
    {
        _indices.Add(a); _indices.Add(b); _indices.Add(c);
    }

    private sealed class Restore(Action undo) : IDisposable { public void Dispose() => undo(); }
}
