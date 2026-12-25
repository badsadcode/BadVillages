using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>What soldiers practise on.</summary>
internal static class DrillMesher
{
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY;

    /// <summary>A man of straw on a post, with arms, a shield and an iron hat.</summary>
    public static void Dummy(MeshBuilder b, Strip straw, int lod)
    {
        int sides = lod == 0 ? 8 : lod == 1 ? 5 : 3;
        b.Beam(new(0, -0.3f, 0), new(0, 1.75f, 0), X, 0.1f, 0.1f, false);
        b.Beam(new(-0.62f, 1.28f, 0), new(0.62f, 1.28f, 0), Y, 0.08f, 0.08f);
        b.Lathe([new(0.12f, 0.62f), new(0.24f, 0.75f), new(0.27f, 1.2f), new(0.17f, 1.42f), new(0, 1.45f)], sides, straw);
        b.Lathe([new(0.05f, 1.45f), new(0.16f, 1.56f), new(0.15f, 1.75f), new(0, 1.86f)], sides, straw);
        b.Lathe([new(0.21f, 1.72f), new(0.16f, 1.76f), new(0, 1.96f)], sides, Atlas.Iron);
        if (lod > 0) return;
        foreach (int s in (int[])[1, -1]) using (b.Push(Matrix4x4.CreateRotationZ(-s * MathF.PI / 2) * Matrix4x4.CreateTranslation(s * 0.3f, 1.28f, 0))) b.Lathe([new(0.07f, 0), new(0.1f, 0.12f), new(0, 0.26f)], 6, straw);
        // The shield hangs from its left arm.
        using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0.42f, 1.08f, 0.1f)))
        {
            b.Lathe([new(0.27f, 0), new(0.27f, 0.04f), new(0, 0.07f)], 10, Atlas.Boards);
            b.Lathe([new(0.07f, 0.055f), new(0, 0.12f)], 6, Atlas.Iron);
        }
    }

    /// <summary>A round target of straw rope on three legs, its face towards +Z.</summary>
    public static void Target(MeshBuilder b, Strip straw, int lod)
    {
        int sides = lod == 0 ? 14 : lod == 1 ? 8 : 5;
        foreach (int s in (int[])[1, -1]) b.Beam(new(s * 0.5f, -0.25f, 0.22f), new(s * 0.16f, 1.75f, -0.12f), X, 0.08f, 0.08f, lod == 0);
        b.Beam(new(0, -0.25f, -0.6f), new(0, 1.72f, -0.14f), X, 0.08f, 0.08f, lod == 0);
        using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2 - 0.17f) * Matrix4x4.CreateTranslation(0, 1.12f, 0.08f)))
        {
            b.Lathe([new(0.55f, 0), new(0.55f, 0.14f), new(0.36f, 0.17f)], sides, straw);
            b.Lathe([new(0.36f, 0.17f), new(0.16f, 0.175f)], sides, Atlas.Accent);
            b.Lathe([new(0.16f, 0.175f), new(0, 0.18f)], sides, straw);
            if (lod > 0) return;
            foreach (var (x, z, tilt) in ((float, float, float)[])[(0.08f, 0.05f, 0.1f), (-0.2f, 0.16f, -0.12f), (0.24f, -0.12f, 0.05f)])
                b.Beam(new(x, 0.12f, z), new(x + tilt * 0.5f, 0.72f, z + 0.03f), X, 0.022f, 0.022f, false);
        }
    }
}
