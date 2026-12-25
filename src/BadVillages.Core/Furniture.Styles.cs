using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>
/// Pieces that only some styles have. Each stands in for a common one; which style uses which is in the "furniture" of its file,
/// see <see cref="FurnitureSet"/>.
/// </summary>
public static partial class Furniture
{
    private static readonly Vector3 Straw = new(0.92f, 0.86f, 0.70f), Indigo = new(0.20f, 0.27f, 0.42f), Teal = new(0.22f, 0.42f, 0.40f), Cream = new(0.94f, 0.86f, 0.68f), Ochre = new(0.80f, 0.56f, 0.24f),
        Glaze = new(0.30f, 0.24f, 0.20f), Paper = new(0.97f, 0.94f, 0.84f);

    // Not a field: the order in which two files set up theirs is not certain.
    private static FurnitureKind[] OfStyles =>
    [
        new("Futon", new(0.55f, 1.0f), 0.3f, Futon, "Bed"), new("PlankBed", new(0.55f, 1.0f), 0.55f, PlankBed, "Bed"), new("RopeBed", new(0.52f, 0.98f), 0.6f, RopeBed, "Bed"), new("FurBed", new(0.55f, 1.0f), 0.8f, FurBed, "Bed"),
        new("QuiltBed", new(0.55f, 1.0f), 0.94f, QuiltBed, "Bed"), new("BoxBed", new(1.06f, 0.52f), 1.95f, BoxBed, "Bed"), new("CanopyBed", new(0.64f, 1.03f), 2.0f, CanopyBed, "Bed"),
        new("FloorTable", new(0.8f, 0.8f), 0.55f, FloorTable, "TableSet"), new("TrayTable", new(0.8f, 0.8f), 0.7f, TrayTable, "TableSet"), new("ChairTable", new(0.8f, 0.86f), 0.94f, ChairTable, "TableSet"), new("FoodMat", new(0.66f, 0.66f), 0.4f, FoodMat, "TableSet"),
        new("Cushion", new(0.26f, 0.26f), 0.15f, b => Pillow(b, Vector3.Zero, 0.24f, Red), "Stool"), new("CarvedStool", new(0.24f, 0.18f), 0.4f, CarvedStool, "Stool"), new("RockingChair", new(0.3f, 0.44f), 1.1f, RockingChair, "Stool"),
        new("Settle", new(0.78f, 0.26f), 1.3f, Settle, "Bench"), new("CushionBench", new(0.9f, 0.36f), 0.75f, CushionBench, "Bench"),
        new("DrawerChest", new(0.52f, 0.24f), 1.2f, DrawerChest, "Cupboard"), new("PaintedCupboard", new(0.55f, 0.27f), 1.95f, PaintedCupboard, "Cupboard"), new("PaintedChest", new(0.5f, 0.28f), 0.55f, PaintedChest, "Chest"),
        new("Washstand", new(0.36f, 0.24f), 0.94f, Washstand, "Bucket"), new("Jars", new(0.48f, 0.36f), 0.85f, Jars, "Barrel"), new("Baskets", new(0.45f, 0.34f), 0.6f, Baskets, "Crate"),
        new("Loom", new(0.72f, 0.3f), 1.85f, Loom, "SpinningWheel"), new("Quern", new(0.32f, 0.32f), 0.4f, Quern, "SpinningWheel"), new("FoldingScreen", new(0.8f, 0.17f), 1.6f, FoldingScreen, "Shelf"), new("Piano", new(0.78f, 0.36f), 1.4f, Piano, "Bench"),
    ];

    // ---------------------------------------------------------------- beds, with the head at the back

    private static void Futon(MeshBuilder b)
    {
        Cloth(b, Straw * new Vector3(0.92f, 0.95f, 0.8f), new(-0.55f, 0, -1), new(0.55f, 0.03f, 1));
        foreach (int s in (int[])[1, -1]) Cloth(b, Glaze, new(s * 0.525f - 0.025f, 0, -1), new(s * 0.525f + 0.025f, 0.035f, 1));
        Cloth(b, Linen, new(-0.45f, 0.03f, -0.92f), new(0.45f, 0.13f, 0.92f));
        Cloth(b, Indigo, new(-0.49f, 0.04f, -0.42f), new(0.49f, 0.2f, 0.95f));
        Cloth(b, Linen, new(-0.49f, 0.05f, -0.55f), new(0.49f, 0.205f, -0.41f));
        for (int i = 0; i < 3; i++) Cloth(b, Linen, new(-0.3f + i * 0.24f, 0.2f, -0.1f + i * 0.34f), new(-0.18f + i * 0.24f, 0.205f, 0.02f + i * 0.34f));
        Roll(b, new(-0.26f, 0.19f, -0.74f), new(0.26f, 0.19f, -0.74f), 0.075f, Cream);
    }

    private static void PlankBed(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1]) foreach (int t in (int[])[1, -1]) b.Box(Atlas.Wood, new(s * 0.46f - 0.05f, 0, t * 0.88f - 0.05f), new(s * 0.46f + 0.05f, 0.34f, t * 0.88f + 0.05f), Sides.Around);
        b.Box(Atlas.Wood, new(-0.55f, 0.32f, -1), new(0.55f, 0.42f, 1), Sides.All);
        Weave(b, new(-0.5f, 0.42f, -0.96f), new(0.5f, 0.44f, 0.96f), Straw);
        Cloth(b, Red, new(-0.22f, 0.44f, -0.86f), new(0.22f, 0.55f, -0.66f));
        Cloth(b, Teal, new(-0.42f, 0.44f, 0.5f), new(0.42f, 0.53f, 0.88f));
        Cloth(b, Cream, new(-0.42f, 0.53f, 0.62f), new(0.42f, 0.536f, 0.7f));
    }

    private static void RopeBed(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1])
        {
            foreach (int t in (int[])[1, -1]) using (b.Push(Matrix4x4.CreateTranslation(s * 0.46f, 0, t * 0.92f))) b.Lathe([new(0.035f, 0), new(0.055f, 0.1f), new(0.035f, 0.2f), new(0.055f, 0.36f), new(0.05f, 0.48f), new(0, 0.52f)], 6, Atlas.Wood);
            b.Beam(new(s * 0.46f, 0.38f, -0.92f), new(s * 0.46f, 0.38f, 0.92f), Vector3.UnitX, 0.07f, 0.07f, false);
            b.Beam(new(-0.46f, 0.38f, s * 0.92f), new(0.46f, 0.38f, s * 0.92f), Vector3.UnitY, 0.07f, 0.07f, false);
        }
        Weave(b, new(-0.43f, 0.35f, -0.9f), new(0.43f, 0.4f, 0.9f), new(1.05f, 0.9f, 0.66f));
        Cloth(b, Ochre, new(-0.45f, 0.36f, -0.1f), new(0.45f, 0.45f, 0.86f));
        foreach (float z in (float[])[0.02f, 0.4f, 0.74f]) Cloth(b, Red, new(-0.453f, 0.36f, z), new(0.453f, 0.454f, z + 0.07f));
        Roll(b, new(-0.3f, 0.48f, -0.72f), new(0.3f, 0.48f, -0.72f), 0.09f, Cream);
    }

    /// <summary>Of thick logs, under furs.</summary>
    private static void FurBed(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1])
        {
            foreach (int t in (int[])[1, -1]) using (b.Push(Matrix4x4.CreateTranslation(s * 0.47f, 0, t * 0.92f))) b.Lathe([new(0.075f, 0), new(0.075f, t < 0 ? 0.78f : 0.52f), new(0, t < 0 ? 0.8f : 0.54f)], 7, Atlas.Wood);
            Log(new(s * 0.47f, 0.3f, -0.9f), new(s * 0.47f, 0.3f, 0.9f), 0.065f);
        }
        foreach (var (y, z) in ((float, float)[])[(0.3f, 0.92f), (0.3f, -0.92f), (0.5f, -0.92f), (0.68f, -0.92f)]) Log(new(-0.45f, y, z), new(0.45f, y, z), 0.06f);
        Cloth(b, Sack, new(-0.42f, 0.24f, -0.88f), new(0.42f, 0.42f, 0.88f));
        // Two hides with ragged edges.
        foreach (var (z0, z1, tint, y) in ((float, float, Vector3, float)[])[(-0.4f, 0.4f, new(0.44f, 0.43f, 0.9f), 0.45f), (0.22f, 0.92f, new(0.25f, 0.24f, 0.5f), 0.47f)])
            for (int i = 0; i < 4; i++)
            {
                float x = -0.52f + i * 0.26f, ragged = 0.07f * Noise.Hash(i, (int)(y * 100), 3);
                using (b.Shade(tint * (0.9f + 0.2f * Noise.Hash(i, 5, 9)))) b.Box(Atlas.Hay, new(x, i is 0 or 3 ? 0.27f + ragged : 0.4f, z0 + ragged), new(x + 0.26f, y, z1 - 0.07f + ragged));
            }
        Cloth(b, Linen, new(-0.32f, 0.4f, -0.84f), new(0.32f, 0.54f, -0.52f));

        void Log(Vector3 from, Vector3 to, float r) { b.Beam(from, to, Vector3.UnitY, r * 2, r * 2); }
    }

    /// <summary>An iron bedstead under a patchwork quilt.</summary>
    private static void QuiltBed(MeshBuilder b)
    {
        foreach (int t in (int[])[1, -1])
        {
            float high = t < 0 ? 0.92f : 0.66f, z = t * 0.96f;
            foreach (int s in (int[])[1, -1])
            {
                b.Box(Atlas.Iron, new(s * 0.51f - 0.02f, 0, z - 0.02f), new(s * 0.51f + 0.02f, high, z + 0.02f));
                using (b.Push(Matrix4x4.CreateTranslation(s * 0.51f, high, z))) b.Lathe([new(0.02f, 0), new(0.032f, 0.02f), new(0, 0.05f)], 6, Atlas.Gold);
            }
            foreach (float y in (float[])[0.34f, high - 0.06f]) b.Box(Atlas.Iron, new(-0.51f, y, z - 0.013f), new(0.51f, y + 0.03f, z + 0.013f), Sides.All);
            for (int i = 0; i < 5; i++) b.Box(Atlas.Iron, new(-0.34f + i * 0.17f - 0.009f, 0.36f, z - 0.009f), new(-0.34f + i * 0.17f + 0.009f, high - 0.05f, z + 0.009f), Sides.Around);
        }
        Cloth(b, Linen, new(-0.49f, 0.3f, -0.93f), new(0.49f, 0.5f, 0.93f));
        Cloth(b, Cream, new(-0.51f, 0.34f, -0.42f), new(0.51f, 0.53f, 0.94f));
        Vector3[] patches = [Red, Indigo * 1.6f, Ochre, Teal, Cream * 0.75f];
        for (int x = 0; x < 4; x++) for (int z = 0; z < 5; z++) Patch(patches[(x + z * 2) % 5], new(-0.49f + x * 0.25f, 0.535f, -0.39f + z * 0.262f), 0.23f, 0.242f);
        Cloth(b, Linen, new(-0.38f, 0.5f, -0.88f), new(0.38f, 0.63f, -0.55f));

        void Patch(Vector3 color, Vector3 at, float w, float d)
        {
            using var _ = b.Shade(color);
            b.Picture(Atlas.Lime, at + new Vector3(0, 0, d), new(w, 0, 0), new(0, 0, -d));
        }
    }

    /// <summary>A bed in a cupboard along the wall, warm even when the fire is out. One door stands open.</summary>
    private static void BoxBed(MeshBuilder b)
    {
        const float w = 1.04f, z = 0.44f, back = -0.5f, high = 1.88f;
        b.Box(Atlas.Boards, new(-w, 0, back), new(w, high, z), Sides.Left | Sides.Right | Sides.Top);
        b.Box(Atlas.Boards, new(-w, 0, z - 0.03f), new(w, 0.5f, z), Sides.Front | Sides.Top);
        using (b.Shade(0.5f)) b.Box(Atlas.Boards, new(-w, 0.4f, back), new(w, high, back + 0.03f), Sides.Front);
        foreach (int s in (int[])[1, -1]) using (b.Shade(0.6f)) b.Box(Atlas.Boards, new(s * (w - 0.02f) - 0.02f, 0.4f, back + 0.02f), new(s * (w - 0.02f) + 0.02f, high, z - 0.02f), s > 0 ? Sides.Left : Sides.Right);
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.Wood, new(s * (w - 0.05f) - 0.06f, 0, z - 0.02f), new(s * (w - 0.05f) + 0.06f, high, z + 0.03f), Sides.Around);
        b.Box(Atlas.Wood, new(-w, 0.46f, z - 0.02f), new(w, 0.55f, z + 0.045f), Sides.All);
        b.Box(Atlas.Wood, new(-w - 0.02f, high - 0.12f, back), new(w + 0.02f, high + 0.05f, z + 0.06f), Sides.All);
        Cloth(b, Sack, new(-w + 0.04f, 0.4f, back + 0.03f), new(w - 0.04f, 0.6f, z - 0.03f));
        Cloth(b, Red, new(-0.45f, 0.45f, back + 0.05f), new(w - 0.05f, 0.67f, z - 0.035f));
        Cloth(b, Linen, new(-w + 0.08f, 0.55f, back + 0.12f), new(-0.6f, 0.76f, z - 0.1f));
        // The closed door, and a curtain where the other one would be.
        b.Box(Atlas.PlainWood, new(0.03f, 0.55f, z - 0.015f), new(w - 0.1f, high - 0.12f, z + 0.015f), Sides.Front | Sides.Left | Sides.Back);
        foreach (var (y0, y1) in ((float, float)[])[(0.64f, 1.12f), (1.2f, 1.67f)]) using (b.Shade(1.2f)) b.Box(Atlas.Wood, new(0.12f, y0, z + 0.01f), new(w - 0.19f, y1, z + 0.028f));
        for (int i = 0; i < 3; i++) Cloth(b, Blue * (1 - 0.12f * (i % 2)), new(-w + 0.11f + i * 0.075f, 0.6f, z - 0.05f - 0.02f * (i % 2)), new(-w + 0.185f + i * 0.075f, high - 0.12f, z - 0.02f * (i % 2)));
    }

    private static void CanopyBed(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1])
        {
            foreach (int t in (int[])[1, -1]) using (b.Push(Matrix4x4.CreateTranslation(s * 0.57f, 0, t * 0.95f))) b.Lathe([new(0.055f, 0), new(0.055f, 0.55f), new(0.03f, 0.62f), new(0.045f, 1.2f), new(0.03f, 1.8f), new(0.05f, 1.9f)], 6, Atlas.Wood);
            b.Box(Atlas.Wood, new(s * 0.55f - 0.03f, 0.2f, -0.95f), new(s * 0.55f + 0.03f, 0.46f, 0.95f));
            // Curtains gathered at the posts by the head.
            for (int i = 0; i < 3; i++) Cloth(b, Red * (1 - 0.14f * (i % 2)), new(s * 0.58f - 0.02f - 0.008f * (i % 2), 0.4f, -0.89f + i * 0.09f), new(s * 0.58f + 0.02f + 0.008f * (i % 2), 1.84f, -0.8f + i * 0.09f));
        }
        b.Box(Atlas.Wood, new(-0.55f, 0.2f, -0.98f), new(0.55f, 1.15f, -0.92f));
        b.Box(Atlas.Wood, new(-0.55f, 0.2f, 0.92f), new(0.55f, 0.6f, 0.98f));
        Cloth(b, Sack, new(-0.51f, 0.3f, -0.92f), new(0.51f, 0.52f, 0.92f));
        Cloth(b, Red, new(-0.53f, 0.36f, -0.35f), new(0.53f, 0.58f, 0.92f));
        Cloth(b, Linen, new(-0.53f, 0.36f, -0.5f), new(0.53f, 0.585f, -0.34f));
        Cloth(b, Linen, new(-0.42f, 0.5f, -0.88f), new(0.42f, 0.68f, -0.56f));
        // The roof, with a border hanging down.
        using (b.Shade(Red)) b.Box(Atlas.Lime, new(-0.63f, 1.86f, -1.01f), new(0.63f, 1.96f, 1.01f), Sides.All);
        for (int i = 0; i < 5; i++) Cloth(b, i % 2 == 0 ? Cream : Red, new(-0.63f + i * 0.252f, 1.74f, 1), new(-0.378f + i * 0.252f, 1.87f, 1.02f));
    }

    // ---------------------------------------------------------------- where people sit and eat

    /// <summary>A low table with tea, between four cushions.</summary>
    private static void FloorTable(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.44f, 0.27f, -0.34f), new(0.44f, 0.32f, 0.34f), Sides.All);
        foreach (int s in (int[])[1, -1])
        {
            foreach (int t in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * 0.38f - 0.03f, 0, t * 0.28f - 0.03f), new(s * 0.38f + 0.03f, 0.27f, t * 0.28f + 0.03f), Sides.Around);
            Pillow(b, new(0, 0, s * 0.57f), 0.21f, Indigo);
            Pillow(b, new(s * 0.62f, 0, 0), 0.17f, Red);
        }
        Teapot(b, new(0.06f, 0.32f, 0), 1);
        foreach (var (x, z) in ((float, float)[])[(-0.12f, 0.2f), (0.14f, -0.2f), (-0.3f, -0.05f), (0.32f, 0.08f)]) Cup(b, new(x, 0.32f, z));
        Bowl(b, new(-0.26f, 0.32f, 0.2f));
    }

    /// <summary>A brass tray on a folding stand, on a rug with cushions.</summary>
    private static void TrayTable(MeshBuilder b)
    {
        Cloth(b, Red, new(-0.8f, 0, -0.8f), new(0.8f, 0.02f, 0.8f));
        foreach (int s in (int[])[1, -1])
        {
            Cloth(b, Cream, new(-0.72f, 0, s * 0.7f - 0.025f), new(0.72f, 0.024f, s * 0.7f + 0.025f));
            Cloth(b, Cream, new(s * 0.7f - 0.025f, 0, -0.67f), new(s * 0.7f + 0.025f, 0.024f, 0.67f));
            b.Beam(new(s * 0.2f, 0.02f, -0.2f), new(-s * 0.2f, 0.33f, -0.2f), Vector3.UnitZ, 0.035f, 0.035f, false);
            b.Beam(new(s * 0.2f, 0.02f, 0.2f), new(-s * 0.2f, 0.33f, 0.2f), Vector3.UnitZ, 0.035f, 0.035f, false);
            Pillow(b, new(s * 0.5f, 0.02f, s * 0.48f), 0.18f, Teal);
            Pillow(b, new(-s * 0.5f, 0.02f, s * 0.48f), 0.18f, Ochre);
        }
        b.Lathe([new(0, 0.32f), new(0.34f, 0.33f), new(0.38f, 0.375f), new(0.355f, 0.36f), new(0, 0.35f)], 12, Atlas.Gold);
        Teapot(b, new(0, 0.355f, -0.05f), 1.25f);
        for (int i = 0; i < 4; i++) Cup(b, new(0.24f * MathF.Sin(i * 1.5f + 0.4f), 0.355f, 0.24f * MathF.Cos(i * 1.5f + 0.4f)));
        Bowl(b, new(-0.14f, 0.355f, 0.1f));
    }

    private static void ChairTable(MeshBuilder b)
    {
        Table(b, 0.78f, 0.36f);
        foreach (int s in (int[])[1, -1]) foreach (float x in (float[])[-0.36f, 0.36f]) using (b.Push(Place(x, 0, s * 0.6f, s > 0 ? MathF.PI : 0))) Chair(b);
    }

    /// <summary>It looks along +Z.</summary>
    private static void Chair(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.19f, 0.42f, -0.18f), new(0.19f, 0.46f, 0.19f), Sides.All);
        foreach (int s in (int[])[1, -1])
        {
            b.Box(Atlas.PlainWood, new(s * 0.165f - 0.02f, 0, 0.13f), new(s * 0.165f + 0.02f, 0.42f, 0.17f), Sides.Around);
            b.Box(Atlas.PlainWood, new(s * 0.165f - 0.02f, 0, -0.2f), new(s * 0.165f + 0.02f, 0.92f, -0.16f));
        }
        foreach (float y in (float[])[0.62f, 0.8f]) b.Box(Atlas.Wood, new(-0.15f, y, -0.19f), new(0.15f, y + 0.08f, -0.17f), Sides.Front | Sides.Back | Sides.Top | Sides.Bottom);
    }

    /// <summary>A large bowl for everybody on a woven mat, with low stools around it.</summary>
    private static void FoodMat(MeshBuilder b)
    {
        Weave(b, new(-0.62f, 0, -0.62f), new(0.62f, 0.02f, 0.62f), Straw);
        using (b.Push(Matrix4x4.CreateTranslation(0, 0.02f, 0)))
        {
            b.Lathe([new(0.1f, 0), new(0.24f, 0.13f), new(0.22f, 0.135f)], 10, Atlas.Wood);
            using (b.Shade(Cream)) b.Lathe([new(0.22f, 0.12f), new(0.1f, 0.17f), new(0, 0.18f)], 10, Atlas.Lime);
        }
        foreach (var (x, z) in ((float, float)[])[(0.36f, 0.14f), (-0.34f, 0.2f), (0.05f, -0.4f)]) Gourd(b, new(x, 0.02f, z), 0.09f);
        for (int i = 0; i < 4; i++) using (b.Push(Matrix4x4.CreateScale(0.8f) * Place(0.6f * MathF.Sin(i * MathF.PI / 2 + 0.785f), 0, 0.6f * MathF.Cos(i * MathF.PI / 2 + 0.785f), i * MathF.PI / 2 + 0.785f))) CarvedStool(b);
    }

    /// <summary>From one block: a dished seat on a foot like an hourglass.</summary>
    private static void CarvedStool(MeshBuilder b)
    {
        b.Lathe([new(0.15f, 0), new(0.14f, 0.05f), new(0.06f, 0.14f), new(0.06f, 0.2f), new(0.13f, 0.29f)], 8, Atlas.Wood);
        Vector3 z = new(0, 0, 0.14f);
        Vector2[] top = [new(-0.24f, 0.38f), new(-0.13f, 0.33f), new(0, 0.315f), new(0.13f, 0.33f), new(0.24f, 0.38f)];
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = new(top[i], 0), q = new(top[i + 1], 0), under = new(0, -0.045f, 0);
            b.Quad(p + z, q + z, q - z, p - z, Atlas.Wood.Uv(p.X, 0), Atlas.Wood.Uv(q.X, 0), Atlas.Wood.Uv(q.X, 0.6f), Atlas.Wood.Uv(p.X, 0.6f));
            b.Quad(p - z + under, q - z + under, q + z + under, p + z + under, Atlas.Wood.Uv(p.X, 0), Atlas.Wood.Uv(q.X, 0), Atlas.Wood.Uv(q.X, 0.6f), Atlas.Wood.Uv(p.X, 0.6f));
            b.Quad(p + z + under, q + z + under, q + z, p + z, Atlas.Wood.Uv(p.X, 0), Atlas.Wood.Uv(q.X, 0), Atlas.Wood.Uv(q.X, 0.1f), Atlas.Wood.Uv(p.X, 0.1f));
            b.Quad(q - z + under, p - z + under, p - z, q - z, Atlas.Wood.Uv(q.X, 0), Atlas.Wood.Uv(p.X, 0), Atlas.Wood.Uv(p.X, 0.1f), Atlas.Wood.Uv(q.X, 0.1f));
        }
        foreach (int s in (int[])[1, -1]) b.Box(Atlas.Wood, new(s * 0.235f - 0.005f, 0.335f, -0.14f), new(s * 0.235f + 0.005f, 0.38f, 0.14f), s > 0 ? Sides.Right : Sides.Left);
    }

    private static void RockingChair(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1])
        {
            float x = s * 0.24f;
            Vector2[] rocker = [new(-0.42f, 0.09f), new(-0.2f, 0.03f), new(0.05f, 0.02f), new(0.3f, 0.07f), new(0.4f, 0.12f)];
            for (int i = 0; i < 4; i++) b.Beam(new(x, rocker[i].Y, rocker[i].X), new(x, rocker[i + 1].Y, rocker[i + 1].X), Vector3.UnitX, 0.04f, 0.045f, i is 0 or 3);
            b.Beam(new(x, 0.04f, 0.2f), new(x, 0.64f, 0.22f), Vector3.UnitX, 0.04f, 0.04f, false);
            b.Beam(new(x, 0.04f, -0.18f), new(x, 1.08f, -0.36f), Vector3.UnitX, 0.04f, 0.04f);
            b.Beam(new(x, 0.65f, 0.28f), new(x, 0.67f, -0.27f), Vector3.UnitX, 0.06f, 0.03f);
        }
        b.Box(Atlas.Wood, new(-0.25f, 0.4f, -0.24f), new(0.25f, 0.44f, 0.24f), Sides.All);
        Cloth(b, Blue, new(-0.2f, 0.44f, -0.2f), new(0.2f, 0.48f, 0.2f));
        foreach (float x in (float[])[-0.14f, -0.05f, 0.05f, 0.14f]) b.Beam(new(x, 0.44f, -0.25f), new(x, 1.0f, -0.35f), Vector3.UnitX, 0.03f, 0.02f, false);
        b.Beam(new(-0.24f, 1.02f, -0.35f), new(0.24f, 1.02f, -0.35f), Vector3.UnitY, 0.12f, 0.03f);
    }

    /// <summary>A bench whose high back keeps the draught off.</summary>
    private static void Settle(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.74f, 0.38f, -0.24f), new(0.74f, 0.45f, 0.24f), Sides.All);
        b.Box(Atlas.Boards, new(-0.74f, 0, 0.16f), new(0.74f, 0.38f, 0.2f), Sides.Front);
        b.Box(Atlas.Boards, new(-0.74f, 0.1f, -0.25f), new(0.74f, 1.24f, -0.2f), Sides.All);
        b.Box(Atlas.Wood, new(-0.78f, 1.22f, -0.26f), new(0.78f, 1.3f, -0.16f), Sides.All);
        foreach (int s in (int[])[1, -1])
        {
            float x = s * 0.755f;
            b.Box(Atlas.Wood, new(x - 0.025f, 0, -0.25f), new(x + 0.025f, 0.45f, 0.24f));
            b.Box(Atlas.Wood, new(x - 0.025f, 0.45f, -0.25f), new(x + 0.025f, 1.22f, -0.1f), Sides.Around);
            b.Box(Atlas.Wood, new(x - 0.025f, 0.66f, -0.1f), new(x + 0.025f, 0.72f, 0.22f), Sides.All);
            b.Box(Atlas.PlainWood, new(x - 0.02f, 0.45f, 0.15f), new(x + 0.02f, 0.66f, 0.2f), Sides.Around);
        }
        Pillow(b, new(-0.48f, 0.45f, 0.02f), 0.19f, Red);
    }

    /// <summary>A ledge of plastered earth under long cushions.</summary>
    private static void CushionBench(MeshBuilder b)
    {
        using (b.Shade(new Vector3(0.93f, 0.82f, 0.64f))) b.Box(Atlas.Lime, new(-0.9f, 0, -0.36f), new(0.9f, 0.26f, 0.34f));
        Cloth(b, Red, new(-0.88f, 0.26f, -0.34f), new(0.88f, 0.4f, 0.32f));
        foreach (float x in (float[])[-0.6f, -0.2f, 0.2f, 0.6f]) Cloth(b, Ochre, new(x - 0.03f, 0.26f, -0.342f), new(x + 0.03f, 0.404f, 0.324f));
        for (int i = 0; i < 3; i++)
        {
            float x = -0.58f + i * 0.58f;
            Cloth(b, i == 1 ? Teal : Cream, new(x - 0.27f, 0.4f, -0.35f), new(x + 0.27f, 0.74f, -0.17f));
            Cloth(b, i == 1 ? Cream : Teal, new(x - 0.05f, 0.4f, -0.352f), new(x + 0.05f, 0.744f, -0.166f));
        }
        foreach (int s in (int[])[1, -1]) Roll(b, new(s * 0.8f, 0.48f, -0.14f), new(s * 0.8f, 0.48f, 0.28f), 0.08f, Red);
    }

    // ---------------------------------------------------------------- where things are kept

    /// <summary>Drawers of all sizes with iron corners.</summary>
    private static void DrawerChest(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.5f, 0, -0.23f), new(0.5f, 1.14f, 0.2f));
        b.Box(Atlas.PlainWood, new(-0.52f, 1.14f, -0.24f), new(0.52f, 1.18f, 0.23f), Sides.All);
        foreach (var (x0, x1, y0, y1) in ((float, float, float, float)[])[(-0.46f, 0.46f, 0.06f, 0.32f), (-0.46f, 0.1f, 0.36f, 0.6f), (0.14f, 0.46f, 0.36f, 0.6f), (-0.46f, -0.18f, 0.64f, 0.84f), (-0.14f, 0.14f, 0.64f, 0.84f), (0.18f, 0.46f, 0.64f, 0.84f), (-0.46f, 0f, 0.88f, 1.1f), (0.04f, 0.46f, 0.88f, 1.1f)])
        {
            using (b.Shade(1.15f)) b.Box(Atlas.PlainWood, new(x0, y0, 0.18f), new(x1, y1, 0.215f));
            float x = (x0 + x1) / 2, y = (y0 + y1) / 2;
            b.Box(Atlas.Iron, new(x - 0.05f, y - 0.02f, 0.21f), new(x + 0.05f, y + 0.01f, 0.232f), Sides.All);
        }
        foreach (int s in (int[])[1, -1]) foreach (float y in (float[])[0, 1.06f]) b.Box(Atlas.Iron, new(s * 0.46f - 0.045f, y, -0.235f), new(s * 0.46f + 0.045f, y + 0.08f, 0.207f), Sides.Front | (s > 0 ? Sides.Right : Sides.Left));
        using (b.Push(Matrix4x4.CreateTranslation(-0.26f, 1.18f, -0.02f))) using (b.Shade(Paper)) b.Lathe([new(0.05f, 0), new(0.08f, 0.1f), new(0.03f, 0.2f), new(0.045f, 0.24f)], 7, Atlas.Lime);
    }

    /// <summary>Painted with flowers, as in farmhouses from the Alps to the Tatras.</summary>
    private static void PaintedCupboard(MeshBuilder b)
    {
        Cloth(b, Teal, new(-0.52f, 0.1f, -0.25f), new(0.52f, 1.8f, 0.2f));
        b.Box(Atlas.PlainWood, new(-0.54f, 0, -0.26f), new(0.54f, 0.12f, 0.23f));
        b.Box(Atlas.PlainWood, new(-0.55f, 1.78f, -0.27f), new(0.55f, 1.86f, 0.25f), Sides.All);
        Cloth(b, Red, new(-0.35f, 1.86f, -0.1f), new(0.35f, 1.94f, 0.2f));
        foreach (int s in (int[])[1, -1])
        {
            foreach (var (y0, y1) in ((float, float)[])[(0.2f, 0.9f), (1.0f, 1.7f)])
            {
                Cloth(b, Teal * 1.25f, new(s * 0.25f - 0.22f, y0 - 0.03f, 0.19f), new(s * 0.25f + 0.22f, y1 + 0.03f, 0.218f));
                Cloth(b, Cream, new(s * 0.25f - 0.17f, y0 + 0.02f, 0.2f), new(s * 0.25f + 0.17f, y1 - 0.02f, 0.23f));
                Flower(b, new(s * 0.25f, (y0 + y1) / 2 + 0.08f, 0.232f), 0.11f);
            }
            b.Box(Atlas.Iron, new(s * 0.05f - 0.012f, 0.9f, 0.2f), new(s * 0.05f + 0.012f, 0.99f, 0.25f), Sides.All);
        }
    }

    private static void PaintedChest(MeshBuilder b)
    {
        Cloth(b, Teal, new(-0.48f, 0.05f, -0.26f), new(0.48f, 0.4f, 0.24f));
        b.Box(Atlas.PlainWood, new(-0.5f, 0, -0.27f), new(0.5f, 0.07f, 0.26f));
        b.Box(Atlas.PlainWood, new(-0.5f, 0.4f, -0.28f), new(0.5f, 0.45f, 0.26f), Sides.All);
        Cloth(b, Teal * 1.2f, new(-0.46f, 0.45f, -0.24f), new(0.46f, 0.52f, 0.22f));
        foreach (float x in (float[])[-0.27f, 0.27f])
        {
            Cloth(b, Cream, new(x - 0.16f, 0.11f, 0.23f), new(x + 0.16f, 0.36f, 0.25f));
            Flower(b, new(x, 0.25f, 0.252f), 0.07f);
        }
        b.Box(Atlas.Iron, new(-0.04f, 0.29f, 0.24f), new(0.04f, 0.42f, 0.27f));
    }

    private static void Washstand(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.34f, 0.7f, -0.23f), new(0.34f, 0.75f, 0.22f), Sides.All);
        foreach (int s in (int[])[1, -1]) foreach (int t in (int[])[1, -1]) b.Box(Atlas.PlainWood, new(s * 0.3f - 0.02f, 0, t * 0.18f - 0.02f), new(s * 0.3f + 0.02f, 0.7f, t * 0.18f + 0.02f), Sides.Around);
        b.Box(Atlas.Wood, new(-0.3f, 0.2f, -0.19f), new(0.3f, 0.23f, 0.19f), Sides.All);
        b.Box(Atlas.Wood, new(-0.34f, 0.75f, -0.24f), new(0.34f, 0.92f, -0.21f));
        using (b.Shade(Paper))
        {
            using (b.Push(Matrix4x4.CreateTranslation(-0.08f, 0.75f, 0.01f))) b.Lathe([new(0.08f, 0), new(0.18f, 0.1f), new(0.2f, 0.11f), new(0.17f, 0.1f), new(0.1f, 0.05f)], 10, Atlas.Lime);
            using (b.Push(Matrix4x4.CreateTranslation(0.23f, 0.75f, -0.04f))) b.Lathe([new(0.05f, 0), new(0.08f, 0.08f), new(0.04f, 0.17f), new(0.055f, 0.22f), new(0, 0.2f)], 8, Atlas.Lime);
        }
        using (b.Push(Matrix4x4.CreateTranslation(-0.08f, 0.75f, 0.01f))) b.Lathe([new(0.15f, 0.08f), new(0, 0.081f)], 10, Atlas.Water);
        Cloth(b, Linen, new(0.16f, 0.36f, 0.2f), new(0.3f, 0.71f, 0.235f));
    }

    /// <summary>For water, oil, grain and whatever is pickled.</summary>
    private static void Jars(MeshBuilder b)
    {
        foreach (var (x, z, size, tint, lid) in ((float, float, float, Vector3, bool)[])[(-0.22f, -0.1f, 1, Clay, true), (0.23f, -0.1f, 0.88f, Glaze * 1.3f, true), (0.02f, 0.2f, 0.6f, Clay * 1.25f, false)])
            using (b.Push(Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(x, 0, z)))
            {
                using (b.Shade(tint)) b.Lathe([new(0.12f, 0), new(0.23f, 0.24f), new(0.24f, 0.42f), new(0.13f, 0.62f), new(0.12f, 0.68f), new(0.155f, 0.72f)], 10, Atlas.Lime);
                if (lid) { b.Lathe([new(0.165f, 0.72f), new(0.165f, 0.75f), new(0, 0.76f)], 10, Atlas.PlainWood); b.Box(Atlas.Wood, new(-0.03f, 0.755f, -0.03f), new(0.03f, 0.8f, 0.03f)); }
                else b.Lathe([new(0.14f, 0.7f), new(0, 0.66f)], 10, Atlas.Dark);
            }
    }

    private static void Baskets(MeshBuilder b)
    {
        foreach (var (x, z, r, high, fill) in ((float, float, float, float, Vector3)[])[(-0.2f, -0.08f, 0.2f, 0.36f, Ochre), (0.23f, -0.08f, 0.18f, 0.24f, new(0.55f, 0.62f, 0.26f)), (0.06f, 0.2f, 0.12f, 0.17f, Red)])
            using (b.Push(Matrix4x4.CreateTranslation(x, 0, z)))
            {
                using (b.Shade(new Vector3(1.15f, 1, 0.75f))) b.Lathe([new(r * 0.75f, 0), new(r, high * 0.6f), new(r * 0.94f, high)], 10, Atlas.Wattle);
                b.Lathe([new(r * 0.96f, high), new(r * 1.06f, high + 0.015f), new(r * 0.96f, high + 0.035f), new(r * 0.86f, high)], 10, Atlas.PlainWood);
                for (int i = 0; i < 5; i++) using (b.Push(Matrix4x4.CreateTranslation(r * 0.48f * MathF.Sin(i * 1.257f), high - 0.07f, r * 0.48f * MathF.Cos(i * 1.257f)))) using (b.Shade(fill * (0.85f + 0.3f * Noise.Hash(i, 3, 7)))) b.Lathe([new(r * 0.3f, 0), new(r * 0.44f, 0.05f), new(0, 0.11f)], 6, Atlas.Lime);
            }
    }

    // ---------------------------------------------------------------- work and play

    /// <summary>It leans against the wall. Stones keep the threads tight, and the cloth grows from the top down.</summary>
    private static void Loom(MeshBuilder b)
    {
        foreach (int s in (int[])[1, -1])
        {
            b.Beam(new(s * 0.62f, 0, 0.14f), new(s * 0.62f, 1.82f, -0.2f), Vector3.UnitX, 0.07f, 0.06f);
            b.Beam(new(s * 0.62f, 0.95f, -0.04f), new(s * 0.62f, 0.95f, 0.26f), Vector3.UnitX, 0.04f, 0.05f);
        }
        b.Beam(new(-0.7f, 1.74f, -0.16f), new(0.7f, 1.74f, -0.16f), Vector3.UnitY, 0.09f, 0.09f);
        b.Beam(new(-0.68f, 0.97f, 0.22f), new(0.68f, 0.97f, 0.22f), Vector3.UnitY, 0.04f, 0.04f);
        b.Beam(new(-0.62f, 0.4f, 0.07f), new(0.62f, 0.4f, 0.07f), Vector3.UnitY, 0.05f, 0.05f, false);
        for (int i = 0; i < 4; i++) Cloth(b, i % 2 == 0 ? Red : Cream, new(-0.48f, 1.62f - i * 0.12f, -0.13f + i * 0.022f), new(0.48f, 1.74f - i * 0.12f, -0.11f + i * 0.022f));
        for (int i = 0; i < 9; i++)
        {
            float x = -0.44f + i * 0.11f;
            Cloth(b, Linen, new(x - 0.008f, 0.3f, 0.1f), new(x + 0.008f, 1.27f, 0.112f));
            using (b.Push(Matrix4x4.CreateTranslation(x, 0.2f, 0.106f))) using (b.Shade(Clay)) b.Lathe([new(0.02f, 0), new(0.045f, 0.05f), new(0, 0.12f)], 5, Atlas.Lime);
        }
    }

    /// <summary>Two stones that grind flour, on a cloth that catches it.</summary>
    private static void Quern(MeshBuilder b)
    {
        Cloth(b, Linen, new(-0.31f, 0, -0.31f), new(0.31f, 0.012f, 0.31f));
        using (b.Shade(Flour)) b.Lathe([new(0.29f, 0.012f), new(0.2f, 0.05f), new(0, 0.05f)], 10, Atlas.Lime);
        b.Lathe([new(0.22f, 0.01f), new(0.22f, 0.12f), new(0.2f, 0.13f)], 10, Atlas.Stone);
        using (b.Shade(1.1f)) b.Lathe([new(0.2f, 0.13f), new(0.205f, 0.22f), new(0.06f, 0.25f), new(0.05f, 0.2f), new(0, 0.2f)], 10, Atlas.Stone);
        b.Beam(new(0.15f, 0.2f, 0), new(0.17f, 0.4f, 0), Vector3.UnitZ, 0.035f, 0.035f);
        Bowl(b, new(-0.22f, 0.012f, 0.22f));
    }

    /// <summary>Four painted panels standing in a zigzag.</summary>
    private static void FoldingScreen(MeshBuilder b)
    {
        for (int i = 0; i < 4; i++)
        {
            int s = i % 2 == 0 ? 1 : -1;
            using var _ = b.Push(Place(-0.57f + i * 0.38f, 0, 0, s * 0.55f));
            Cloth(b, Paper, new(-0.2f, 0.06f, -0.008f), new(0.2f, 1.56f, 0.008f));
            foreach (int e in (int[])[1, -1]) b.Box(Atlas.Wood, new(e * 0.205f - 0.014f, 0, -0.016f), new(e * 0.205f + 0.014f, 1.6f, 0.016f));
            foreach (float y in (float[])[0.04f, 0.42f, 1.56f]) b.Box(Atlas.Wood, new(-0.2f, y, -0.014f), new(0.2f, y + 0.03f, 0.014f), Sides.All);
            // Hills along the foot, and a red sun over the second.
            using (b.Shade(Indigo * (1.3f + 0.4f * (i % 3)))) b.Triangle(new(-0.18f, 0.5f, 0.011f), new(0.18f, 0.5f, 0.011f), new(0.05f * s, 0.78f + 0.12f * (i % 3), 0.011f), Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(0.5f, 1));
            if (i == 1) using (b.Push(Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0.02f, 1.24f, 0.009f))) using (b.Shade(Red)) b.Lathe([new(0.09f, 0), new(0, 0.003f)], 10, Atlas.Lime);
        }
    }

    /// <summary>Slightly out of tune.</summary>
    private static void Piano(MeshBuilder b)
    {
        b.Box(Atlas.Wood, new(-0.74f, 0, -0.34f), new(0.74f, 1.22f, 0));
        b.Box(Atlas.PlainWood, new(-0.77f, 1.22f, -0.36f), new(0.77f, 1.27f, 0.03f), Sides.All);
        b.Box(Atlas.Wood, new(-0.74f, 0.62f, 0), new(0.74f, 0.7f, 0.32f), Sides.All);
        foreach (int s in (int[])[1, -1])
        {
            b.Box(Atlas.Wood, new(s * 0.72f - 0.03f, 0.7f, 0), new(s * 0.72f + 0.03f, 0.8f, 0.33f));
            b.Box(Atlas.Wood, new(s * 0.69f - 0.04f, 0, 0.22f), new(s * 0.69f + 0.04f, 0.62f, 0.3f), Sides.Around);
            using (b.Shade(1.2f)) b.Box(Atlas.PlainWood, new(s * 0.35f - 0.28f, 0.9f, -0.01f), new(s * 0.35f + 0.28f, 1.16f, 0.015f));
            Candle(b, new(s * 0.6f, 1.27f, -0.14f), 0.16f);
        }
        Cloth(b, Paper, new(-0.68f, 0.7f, 0.08f), new(0.68f, 0.735f, 0.3f));
        for (int i = 0; i < 16; i++) if (i % 7 is not (2 or 6)) b.Box(Atlas.Dark, new(-0.62f + i * 0.08f, 0.73f, 0.08f), new(-0.585f + i * 0.08f, 0.752f, 0.2f));
        Cloth(b, Cream, new(-0.16f, 0.82f, 0.02f), new(0.16f, 1.04f, 0.035f));
        b.Box(Atlas.Gold, new(-0.08f, 0.06f, 0), new(-0.03f, 0.09f, 0.1f)); b.Box(Atlas.Gold, new(0.03f, 0.06f, 0), new(0.08f, 0.09f, 0.1f));
    }

    // ---------------------------------------------------------------- small things

    /// <summary>A mat or a bed of plaited straw or rope.</summary>
    private static void Weave(MeshBuilder b, Vector3 min, Vector3 max, Vector3 tint)
    {
        using var _ = b.Shade(tint * 1.15f);
        b.Box(Atlas.Hay, min, max, Sides.Around);
        // Tiles do not repeat, so a long one takes several.
        int nx = Math.Max(1, (int)MathF.Round((max.X - min.X) / 0.6f)), nz = Math.Max(1, (int)MathF.Round((max.Z - min.Z) / 0.6f));
        float dx = (max.X - min.X) / nx, dz = (max.Z - min.Z) / nz;
        for (int x = 0; x < nx; x++) for (int z = 0; z < nz; z++) b.Picture(Atlas.Wattle, new(min.X + x * dx, max.Y, min.Z + (z + 1) * dz), new(dx, 0, 0), new(0, 0, -dz));
    }

    private static void Pillow(MeshBuilder b, Vector3 at, float half, Vector3 color)
    {
        using var _ = b.Push(Matrix4x4.CreateTranslation(at));
        Vector3[] rim = [new(-half, 0.055f, half), new(half, 0.055f, half), new(half, 0.055f, -half), new(-half, 0.055f, -half)];
        float inner = half * 0.72f;
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = rim[i], q = rim[(i + 1) % 4], scale = new(inner / half, 1, inner / half), up = new(0, 0.055f, 0), down = new(0, -0.055f, 0);
            using (b.Shade(color)) b.Quad(p, q, q * scale + up, p * scale + up, Atlas.Lime.Uv(0, 0), Atlas.Lime.Uv(1, 0), Atlas.Lime.Uv(0.8f, 0.5f), Atlas.Lime.Uv(0.2f, 0.5f));
            using (b.Shade(color * 0.8f)) b.Quad(p * scale + down, q * scale + down, q, p, Atlas.Lime.Uv(0.2f, 0), Atlas.Lime.Uv(0.8f, 0), Atlas.Lime.Uv(1, 0.5f), Atlas.Lime.Uv(0, 0.5f));
        }
        using (b.Shade(color * 1.08f)) b.Picture(Atlas.Lime, new(-inner, 0.11f, inner), new(inner * 2, 0, 0), new(0, 0, -inner * 2));
    }

    /// <summary>A round bolster.</summary>
    private static void Roll(MeshBuilder b, Vector3 from, Vector3 to, float r, Vector3 color)
    {
        var way = to - from;
        float length = way.Length();
        // A lathe stands upright, so it is laid down along X or Z.
        var turn = MathF.Abs(way.X) > MathF.Abs(way.Z) ? Matrix4x4.CreateRotationZ(-MathF.PI / 2 * MathF.Sign(way.X)) : Matrix4x4.CreateRotationX(MathF.PI / 2 * MathF.Sign(way.Z));
        using var _ = b.Push(turn * Matrix4x4.CreateTranslation(from));
        using var tint = b.Shade(color);
        b.Lathe([new(0, 0), new(r * 0.8f, 0.01f), new(r, 0.04f), new(r, length - 0.04f), new(r * 0.8f, length - 0.01f), new(0, length)], 8, Atlas.Lime);
    }

    private static void Teapot(MeshBuilder b, Vector3 at, float size)
    {
        using var _ = b.Push(Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(at));
        b.Lathe([new(0.05f, 0), new(0.085f, 0.05f), new(0.05f, 0.11f), new(0.015f, 0.12f), new(0, 0.145f)], 8, Atlas.Iron);
        b.Beam(new(0.07f, 0.05f, 0), new(0.14f, 0.11f, 0), Vector3.UnitZ, 0.02f, 0.02f);
        b.Beam(new(-0.06f, 0.09f, 0), new(-0.02f, 0.19f, 0), Vector3.UnitZ, 0.012f, 0.012f, false);
        b.Beam(new(-0.02f, 0.19f, 0), new(0.06f, 0.1f, 0), Vector3.UnitZ, 0.012f, 0.012f, false);
    }

    private static void Cup(MeshBuilder b, Vector3 at)
    {
        using var _ = b.Push(Matrix4x4.CreateTranslation(at));
        using (b.Shade(Paper)) b.Lathe([new(0.022f, 0), new(0.036f, 0.045f)], 6, Atlas.Lime);
        using (b.Shade(Bread * 0.7f)) b.Lathe([new(0.036f, 0.045f), new(0, 0.038f)], 6, Atlas.Lime);
    }

    private static void Gourd(MeshBuilder b, Vector3 at, float r)
    {
        using var _ = b.Push(Matrix4x4.CreateTranslation(at));
        using (b.Shade(Ochre)) b.Lathe([new(r * 0.4f, 0), new(r, r * 0.6f), new(r * 0.9f, r)], 8, Atlas.Lime);
        using (b.Shade(Linen)) b.Lathe([new(r * 0.9f, r), new(0, r * 0.7f)], 8, Atlas.Lime);
    }

    /// <summary>Petals, a stem and two leaves, painted on something that faces +Z.</summary>
    private static void Flower(MeshBuilder b, Vector3 at, float size)
    {
        void Leaf(Vector3 color, float angle, float r, float wide, Vector2 from)
        {
            Vector2 d = new(MathF.Sin(angle), MathF.Cos(angle)), n = new(d.Y, -d.X);
            Vector3 P(Vector2 p) => at + new Vector3(from + p, 0);
            using var _ = b.Shade(color);
            // Seen from the front, right comes before left.
            b.Quad(P(Vector2.Zero), P(d * r * 0.55f + n * wide), P(d * r), P(d * r * 0.55f - n * wide), Atlas.Lime.Uv(0.5f, 0), Atlas.Lime.Uv(1, 0.5f), Atlas.Lime.Uv(0.5f, 1), Atlas.Lime.Uv(0, 0.5f));
        }
        for (int i = 0; i < 5; i++) Leaf(i % 2 == 0 ? Red : Ochre, i * MathF.Tau / 5, size, size * 0.28f, Vector2.Zero);
        Vector3 green = new(0.36f, 0.48f, 0.22f);
        Leaf(green, MathF.PI, size * 1.9f, size * 0.07f, new(0, -size * 0.5f));
        foreach (int s in (int[])[1, -1]) Leaf(green, s * 2.0f, size * 0.9f, size * 0.2f, new(0, -size * 1.5f));
    }
}
