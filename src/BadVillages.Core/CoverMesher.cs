using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>Timber laid on the ground: log streets, and the stakes of a breakwater.</summary>
internal static class CoverMesher
{
    public const float LogRoadLength = 2, BreakwaterLength = 2.6f;

    /// <summary>A piece of street, its logs lying along X and people walking along Z. y = 0 is the ground.</summary>
    public static void LogRoad(MeshBuilder b, float width, int lod)
    {
        const float half = LogRoadLength / 2, top = 0.11f, deep = -0.12f;
        float x = width / 2;
        if (lod == 2)
        {
            Lying(b, -x, x, new(top * 0.8f, half), new(top * 0.8f, -half), 0, 1, 0.9f);
            return;
        }
        int count = lod == 0 ? 8 : 4;
        float step = LogRoadLength / count;
        for (int i = 0; i < count; i++)
        {
            ulong key = 33;
            float z = -half + step * (i + 0.5f), r = step / 2, rise = top + (lod == 0 ? 0.035f * (Noise.Hash(i, 1, key) - 0.5f) : 0), left = -x + 0.12f * Noise.Hash(i, 2, key), right = x - 0.12f * Noise.Hash(i, 3, key), tone = 0.80f + 0.55f * Noise.Hash(i, 4, key), u = Noise.Hash(i, 5, key) * 5;
            using var _ = b.Shade(tone);
            if (lod == 1) { Lying(b, left, right, new(rise, z + r), new(rise, z - r), u, i % 2 * 0.5f, i % 2 * 0.5f + 0.5f); continue; }
            // Worn flat on top, with a groove to the next one.
            using (b.Shade(0.55f)) Lying(b, left, right, new(rise - 0.06f, z + r), new(rise, z + r * 0.74f), u, 0, 0.15f);
            Lying(b, left, right, new(rise, z + r * 0.74f), new(rise, z - r * 0.74f), u, 0.15f, 0.85f);
            using (b.Shade(0.55f)) Lying(b, left, right, new(rise, z - r * 0.74f), new(rise - 0.06f, z - r), u, 0.85f, 1);
        }
        // Long timbers keep the ends together.
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * x - 0.09f, deep, -half), new(s * x + 0.09f, top + 0.03f, half), Sides.Left | Sides.Right | Sides.Top);

        // Seen from above; each edge is a height and a z.
        static void Lying(MeshBuilder b, float left, float right, Vector2 near, Vector2 far, float u, float v0, float v1) =>
            b.Quad(new(left, near.X, near.Y), new(right, near.X, near.Y), new(right, far.X, far.Y), new(left, far.X, far.Y), Atlas.Wood.Uv(u, v0), Atlas.Wood.Uv(u + right - left, v0), Atlas.Wood.Uv(u + right - left, v1), Atlas.Wood.Uv(u, v1));
    }

    /// <summary>Stakes that lean out over the water, towards +Z. y = 0 is the bed.</summary>
    public static void Breakwater(MeshBuilder b, int lod)
    {
        int rows = lod == 0 ? 3 : 2, count = lod == 0 ? 6 : 4;
        for (int row = 0; row < rows; row++)
            for (int i = 0; i < count; i++)
            {
                ulong key = 61;
                int n = row * 10 + i;
                float x = BreakwaterLength * ((i + 0.25f + 0.5f * (row % 2)) / count - 0.5f), lean = 0.72f + 0.22f * Noise.Hash(n, 1, key), turn = 0.35f * (Noise.Hash(n, 2, key) - 0.5f);
                using (b.Push(Matrix4x4.CreateRotationX(lean) * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(x, 0, -0.9f + row * 0.75f)))
                    RampartMesher.Log(b, 0, 0, -0.7f, 1.7f + 0.5f * Noise.Hash(n, 3, key), 0.1f, 1);
            }
    }
}
