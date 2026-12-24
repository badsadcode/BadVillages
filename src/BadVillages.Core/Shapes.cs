using System.Numerics;

namespace BadVillages.Core;

/// <summary>Boxes, beams and panels in atlas materials, shared by buildings and props.</summary>
public static class Shapes
{
    /// <summary>An upright rectangle with its lower left corner at <paramref name="origin"/>, seen from outside. Tall ones repeat the band, mirrored.</summary>
    public static void Panel(this MeshBuilder b, Strip s, Vector3 origin, Vector3 right, Vector3 up, float width, float height, float offset = 0)
    {
        int rows = Math.Max(1, (int)MathF.Round(height / s.Height / 1.15f));
        for (int i = 0; i < rows; i++)
        {
            Vector3 low = origin + up * (height * i / rows), high = origin + up * (height * (i + 1) / rows);
            // Low faces show only part of the band, so stones and boards keep their proportions.
            float full = height < s.Height * 0.6f ? height / s.Height : 1;
            var (v0, v1) = i % 2 == 0 ? (0f, full) : (full, 0f);
            b.Quad(low, low + right * width, high + right * width, high, s.Uv(offset, v0), s.Uv(offset + width, v0), s.Uv(offset + width, v1), s.Uv(offset, v1));
        }
    }

    public static void Picture(this MeshBuilder b, Tile t, Vector3 origin, Vector3 right, Vector3 up) =>
        b.Quad(origin, origin + right, origin + right + up, origin + up, t.Uv(0, 0), t.Uv(1, 0), t.Uv(1, 1), t.Uv(0, 1));

    [Flags]
    public enum Sides { Front = 1, Back = 2, Right = 4, Left = 8, Top = 16, Bottom = 32, Around = 15, NoBottom = 31, All = 63 }

    /// <summary>A box between two corners in one swatch.</summary>
    public static void Box(this MeshBuilder b, Tile t, Vector3 min, Vector3 max, Sides sides = Sides.NoBottom) =>
        Box(min, max, sides, (o, r, u) => b.Picture(t, o, r, u));

    /// <summary>A box between two corners with a band wrapped around it.</summary>
    public static void Box(this MeshBuilder b, Strip s, Vector3 min, Vector3 max, Sides sides = Sides.NoBottom) =>
        Box(min, max, sides, (o, r, u) => b.Panel(s, o, Vector3.Normalize(r), Vector3.Normalize(u), r.Length(), u.Length()));

    internal static void Box(Vector3 min, Vector3 max, Sides sides, Action<Vector3, Vector3, Vector3> face)
    {
        var d = max - min;
        Vector3 x = new(d.X, 0, 0), y = new(0, d.Y, 0), z = new(0, 0, d.Z);
        if (sides.HasFlag(Sides.Front)) face(new(min.X, min.Y, max.Z), x, y);
        if (sides.HasFlag(Sides.Back)) face(new(max.X, min.Y, min.Z), -x, y);
        if (sides.HasFlag(Sides.Right)) face(max with { Y = min.Y }, -z, y);
        if (sides.HasFlag(Sides.Left)) face(min, z, y);
        if (sides.HasFlag(Sides.Top)) face(new(min.X, max.Y, max.Z), x, -z);
        if (sides.HasFlag(Sides.Bottom)) face(min, x, z);
    }

    /// <summary>A square timber from <paramref name="from"/> to <paramref name="to"/>, grain running along it.</summary>
    /// <param name="side">Direction of <paramref name="width"/>; the other way is <paramref name="thickness"/>.</param>
    public static void Beam(this MeshBuilder b, Vector3 from, Vector3 to, Vector3 side, float width, float thickness, bool caps = true)
    {
        var d = Vector3.Normalize(to - from);
        side = Vector3.Normalize(side - d * Vector3.Dot(side, d));
        var other = Vector3.Cross(d, side);
        float length = Vector3.Distance(from, to);
        Long(other, thickness / 2, width); Long(-other, thickness / 2, width); Long(side, width / 2, thickness); Long(-side, width / 2, thickness);
        if (!caps) return;
        Vector3 s = side * width / 2, o = other * thickness / 2;
        b.Picture(Atlas.PlainWood, to - s - o, s * 2, o * 2);
        b.Picture(Atlas.PlainWood, from + s - o, -s * 2, o * 2);

        void Long(Vector3 normal, float out_, float across)
        {
            var t = Vector3.Cross(normal, d) * across / 2;
            Vector3 a = from + normal * out_, e = to + normal * out_;
            b.Quad(a - t, e - t, e + t, a + t, Atlas.Wood.Uv(0, 0), Atlas.Wood.Uv(length, 0), Atlas.Wood.Uv(length, 1), Atlas.Wood.Uv(0, 1));
        }
    }

    public static Matrix4x4 Place(float x, float y, float z, float yaw = 0) => Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(x, y, z);
}
