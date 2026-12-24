using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

public enum BridgeKind { Timber, Stone }

/// <summary>Bridges, made to measure. The road runs along Z at y = 0; <c>drop</c> is how far the foundations reach below it.</summary>
public static class BridgeMesher
{
    /// <summary>Length of the solid part at each end.</summary>
    private const float Abutment = 0.7f;

    public static void Build(MeshBuilder b, BridgeKind kind, float width, float length, float drop, int lod)
    {
        if (kind == BridgeKind.Stone) Stone(b, width, length, drop, lod); else Timber(b, width, length, drop, lod);
    }

    private static void Timber(MeshBuilder b, float width, float length, float drop, int lod)
    {
        const float top = 0.07f, thick = 0.16f;
        float x = width / 2, z = length / 2;
        // Planks lie across the road.
        b.Panel(Atlas.Boards, new(-x, top, -z), Vector3.UnitZ, Vector3.UnitX, length, width);
        b.Box(Atlas.PlainWood, new(-x, top - thick, -z), new(x, top, z), Sides.Around | (lod == 0 ? Sides.Bottom : 0));
        foreach (int s in (int[])[1, -1])
            b.Box(Atlas.Stone, new(-x, -drop, s > 0 ? z - Abutment : -z), new(x, top - thick, s > 0 ? z : -z + Abutment), Sides.Around);
        if (lod < 2)
            foreach (float at in (float[])[-0.8f, 0, 0.8f])
                b.Beam(new(at * x, top - thick - 0.15f, -z), new(at * x, top - thick - 0.15f, z), Vector3.UnitX, 0.24f, 0.3f, false);

        int spans = Math.Max(1, (int)MathF.Round(length / 5));
        for (int i = 1; i < spans; i++)
        {
            float at = -z + length * i / spans;
            foreach (int s in (int[])[1, -1]) b.Beam(new(s * x * 0.85f, -drop, at), new(s * x * 0.7f, top - thick, at), Vector3.UnitX, 0.28f, 0.28f, false);
            if (lod < 2) b.Beam(new(-x * 0.95f, top - thick - 0.42f, at), new(x * 0.95f, top - thick - 0.42f, at), Vector3.UnitY, 0.26f, 0.26f, lod == 0);
        }

        int posts = Math.Max(2, (int)MathF.Round(length / 2.4f));
        foreach (int s in (int[])[1, -1])
        {
            float side = s * (x - 0.1f);
            for (int i = 0; i <= posts; i++)
                if (lod < 2 || i == 0 || i == posts)
                {
                    float at = -z + 0.12f + (length - 0.24f) * i / posts;
                    b.Beam(new(side, top - thick, at), new(side, 1.12f, at), Vector3.UnitX, 0.14f, 0.14f, lod == 0);
                }
            foreach (float y in lod == 2 ? (float[])[1.0f] : [0.55f, 1.02f]) b.Beam(new(side, y, -z), new(side, y, z), Vector3.UnitY, 0.13f, 0.07f, lod == 0);
        }
    }

    /// <summary>One arch, a gentle hump and a parapet on both sides.</summary>
    private static void Stone(MeshBuilder b, float width, float length, float drop, int lod)
    {
        const float wall = 0.3f, parapet = 0.8f, crown = 0.4f;
        float x = width / 2, z = length / 2, hump = MathF.Min(0.05f * length, 0.45f), open = z - Abutment;
        float Road(float at) => 0.07f + hump * (1 - at * at / (z * z));
        // Half an ellipse, standing on straight walls.
        float foot = -MathF.Min(drop - 0.3f, 1.7f);
        float Arch(float at) => foot + (Road(0) - crown - foot) * MathF.Sqrt(MathF.Max(0, 1 - at * at / (open * open)));

        int n = lod == 0 ? 10 : lod == 1 ? 6 : 4;
        // Closer together where the arch is steep.
        var cuts = Enumerable.Range(0, n + 1).Select(i => -open * MathF.Cos(MathF.PI * i / n)).ToArray();
        for (int i = 0; i < n; i++) Slice(cuts[i], cuts[i + 1], Arch(cuts[i]), Arch(cuts[i + 1]), true);
        Slice(-z, -open, -drop, -drop, false);
        Slice(open, z, -drop, -drop, false);
        foreach (int s in (int[])[1, -1])
        {
            // The abutments' faces towards the water, and the ends of the bridge.
            b.Panel(Atlas.Stone, new(s * x, -drop, s * open), new(-s, 0, 0), Vector3.UnitY, width, foot + drop);
            b.Panel(Atlas.Stone, new(-s * x, -drop, s * z), new(s, 0, 0), Vector3.UnitY, width, drop + Road(z));
            foreach (int t in (int[])[1, -1])
            {
                float outer = t * x, inner = t * (x - wall);
                b.Panel(Atlas.Stone, new(s > 0 ? MathF.Min(outer, inner) : MathF.Max(outer, inner), Road(z), s * z), new(s, 0, 0), Vector3.UnitY, wall, parapet);
            }
        }

        void Slice(float z0, float z1, float low0, float low1, bool arch)
        {
            float r0 = Road(z0), r1 = Road(z1), across = Atlas.Stone.Height;
            foreach (int s in (int[])[1, -1])
            {
                Face(s, x, z0, z1, low0, low1, r0 + parapet, r1 + parapet);
                Face(-s, -(x - wall), z0, z1, r0, r1, r0 + parapet, r1 + parapet);
                using (b.Shade(1.12f)) Flat(s > 0 ? x - wall : -x, s > 0 ? x : -x + wall, r0 + parapet, r1 + parapet, Atlas.Stone, 0.2f);
            }
            Flat(-x + wall, x - wall, r0, r1, Atlas.Stone, 1);
            if (arch && lod < 2)
                using (b.Shade(0.7f))
                    b.Quad(new(-x, low0, z0), new(x, low0, z0), new(x, low1, z1), new(-x, low1, z1), Atlas.Stone.Uv(0, 0), Atlas.Stone.Uv(width, 0), Atlas.Stone.Uv(width, 0.5f), Atlas.Stone.Uv(0, 0.5f));

            // Seen from above, z0 to z1.
            void Flat(float left, float right, float y0, float y1, Strip strip, float v) =>
                b.Quad(new(left, y0, z0), new(left, y1, z1), new(right, y1, z1), new(right, y0, z0), strip.Uv(z0, 0), strip.Uv(z1, 0), strip.Uv(z1, v), strip.Uv(z0, v));

            // An upright strip facing sideways, in rows no taller than the band of stones.
            void Face(int facing, float at, float from, float to, float a0, float a1, float t0, float t1)
            {
                int rows = Math.Max(1, (int)MathF.Ceiling(MathF.Max(t0 - a0, t1 - a1) / across));
                float px = facing * at;
                for (int k = 0; k < rows; k++)
                {
                    float f = k / (float)rows, g = (k + 1f) / rows;
                    Vector3 lowFrom = new(px, a0 + (t0 - a0) * f, from), lowTo = new(px, a1 + (t1 - a1) * f, to), highFrom = new(px, a0 + (t0 - a0) * g, from), highTo = new(px, a1 + (t1 - a1) * g, to);
                    float v0 = MathF.Min(1, (t0 - a0) / rows / across), v1 = MathF.Min(1, (t1 - a1) / rows / across);
                    if (facing > 0) b.Quad(lowTo, lowFrom, highFrom, highTo, Atlas.Stone.Uv(-to, 0), Atlas.Stone.Uv(-from, 0), Atlas.Stone.Uv(-from, v0), Atlas.Stone.Uv(-to, v1));
                    else b.Quad(lowFrom, lowTo, highTo, highFrom, Atlas.Stone.Uv(from, 0), Atlas.Stone.Uv(to, 0), Atlas.Stone.Uv(to, v1), Atlas.Stone.Uv(from, v0));
                }
            }
        }
    }
}
