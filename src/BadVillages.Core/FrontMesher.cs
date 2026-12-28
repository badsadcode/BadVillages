using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>
/// What some styles add around a hall: verandas, balconies, false fronts, a roof between the storeys, flat roofs and other ways out for the smoke.
/// Closed and enterable models share all of it. Whether a building has them is decided in <see cref="BuildingPlan.Finish"/>.
/// </summary>
internal static class FrontMesher
{
    private const float Margin = BuildingPlan.PlinthMargin;
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;

    /// <summary>The veranda's floor, a part of the foundation.</summary>
    public static void Deck(MeshBuilder b, HallPlan h, int lod)
    {
        if (h.Veranda <= 0) return;
        float x = h.Width / 2 + Margin, back = h.Depth / 2 + Margin, front = back + h.Veranda;
        b.Box(Atlas.Stone, new(-x, -BuildingPlan.FoundationDepth, back), new(x, 0, front), Sides.Front | Sides.Left | Sides.Right);
        bool boards = h.Style.Walls is not (WallKind.Clay or WallKind.Stone);
        if (boards && lod == 0) b.Box(Atlas.PlainWood, new(-x - 0.03f, -0.14f, front - 0.02f), new(x + 0.03f, 0.005f, front + 0.04f), Sides.Front | Sides.Left | Sides.Right);
        b.Panel(boards ? Atlas.Boards : Atlas.Stone, new(-x, 0, front), X, -Z, x * 2, front - back);
    }

    public static void Dress(MeshBuilder b, HallPlan h, RoofShape roof, int lod)
    {
        if (h.Veranda > 0) Veranda(b, h, lod);
        if (h.Style.Skirt && h.Storeys > 1) Skirt(b, h, lod);
        if (h.Balcony) Balcony(b, h, lod);
        if (h.FalseFront) FalseFront(b, h, lod);
        if (h.Style.RoofStones && lod == 0) RoofStones(b, h, roof, lod);
    }

    /// <summary>Where lower roofs meet the front wall.</summary>
    private static float Under(HallPlan h) => MathF.Max(2.4f, h.Storeys > 1 ? h.WallHeight - 0.14f : h.Style.Flat ? h.WallHeight - 0.35f : h.WallHeight - h.Style.Overhang * h.Pitch - 0.05f);

    private static void Veranda(MeshBuilder b, HallPlan h, int lod)
    {
        const float thick = 0.1f, past = 0.32f;
        // Flat houses put reeds or whatever covers their sheds over it.
        var strip = Atlas.Roof(h.Style.Flat ? 1 - h.Style.Roof : h.Style.Roof);
        float top = Under(h), slope = Math.Clamp((top - 2.25f) / h.Veranda, 0.03f, 0.42f), wall = h.Depth / 2 - 0.02f, front = h.Depth / 2 + h.Veranda + past, half = h.Width / 2 + MathF.Min(0.28f, MathF.Max(0.05f, h.Style.GableOverhang));
        float At(float z) => top - slope * (z - wall);
        float low = At(front), reach = MathF.Min(1, (front - wall) / strip.Height);
        Vector3 up = Y * thick, a = new(-half, low, front), c = new(half, low, front), d = new(half, top, wall), e = new(-half, top, wall);
        using (b.Shade(h.Facade.Roof))
        {
            b.Quad(a + up, c + up, d + up, e + up, strip.Uv(-half, 0), strip.Uv(half, 0), strip.Uv(half, reach), strip.Uv(-half, reach));
            if (lod == 0)
                using (b.Shade(0.75f))
                {
                    b.Quad(a, c, c + up, a + up, strip.Uv(-half, 0), strip.Uv(half, 0), strip.Uv(half, 0.05f), strip.Uv(-half, 0.05f));
                    b.Quad(c, d, d + up, c + up, strip.Uv(0, 0.02f), strip.Uv(2, 0.02f), strip.Uv(2, 0.07f), strip.Uv(0, 0.07f));
                    b.Quad(e, a, a + up, e + up, strip.Uv(0, 0.02f), strip.Uv(2, 0.02f), strip.Uv(2, 0.07f), strip.Uv(0, 0.07f));
                }
        }
        if (lod == 0) using (b.Shade(0.6f)) b.Quad(c, a, e, d, Atlas.Boards.Uv(half, 0), Atlas.Boards.Uv(-half, 0), Atlas.Boards.Uv(-half, 0.6f), Atlas.Boards.Uv(half, 0.6f));

        // Posts along the edge, none of them in front of the door.
        float line = h.Depth / 2 + h.Veranda - 0.08f, beam = At(line) - 0.07f, last = h.Width / 2 - 0.02f, door = h.Openings.Count > 0 ? h.Openings[0].Along : 0;
        int n = lod == 2 ? 1 : Math.Max(2, (int)MathF.Round(h.Width / 2.3f));
        var posts = Enumerable.Range(0, n + 1).Select(i => -last + 2 * last * i / n).Select(x => MathF.Abs(x - door) < 0.85f && MathF.Abs(x) < last - 0.1f ? door + (x < door ? -0.85f : 0.85f) : x).ToArray();
        b.Beam(new(-last - 0.15f, beam, line), new(last + 0.15f, beam, line), Y, 0.15f, 0.13f, lod == 0);
        for (int i = 0; i < posts.Length; i++)
        {
            float x = posts[i];
            b.Beam(new(x, 0, line), new(x, beam, line), X, 0.14f, 0.14f, false);
            if (lod > 0) continue;
            foreach (int s in (int[])[1, -1])
                if (MathF.Abs(x + s * 0.45f) < last + 0.1f) b.Beam(new(x, beam - 0.5f, line), new(x + s * 0.42f, beam - 0.04f, line), Z, 0.07f, 0.08f, false);
            // Rails between them, but not across the way in.
            if (h.Style.Walls != WallKind.Boards || i == 0 || door > posts[i - 1] - 0.3f && door < x + 0.3f) continue;
            foreach (float y in (float[])[0.42f, 0.85f]) b.Beam(new(posts[i - 1], y, line), new(x, y, line), Y, 0.08f, 0.05f, false);
        }
    }

    private static void Skirt(MeshBuilder b, HallPlan h, int lod)
    {
        const float deep = 0.85f, fall = 0.42f, thick = 0.09f;
        var strip = Atlas.Roof(h.Style.Roof);
        float top = Under(h) - 0.02f;
        foreach (var face in Enum.GetValues<Face>())
        {
            // Houses in a row have neighbours instead of eaves at their sides.
            bool row = h.Style.GableOverhang < 0.2f;
            if (face == Face.Front && h.Veranda > 0 || h.Wings.Any(w => w.Box is null && w.Side == face) || h.Wings.Any(w => w.Box is not null) && BlockMesher.Free(h, 0, face, h.Style.Overhang + 0.4f) is not [{ Corners: 0 }] || row && face is Face.Left or Face.Right) continue;
            var wall = BuildingMesher.WallOf(face, h.Width, h.Depth, 0);
            float half = wall.Width / 2, aside = row ? 0 : deep;
            Vector3 a = wall.At(-half - aside, top - fall, deep), c = wall.At(half + aside, top - fall, deep), d = wall.At(half, top), e = wall.At(-half, top), up = Y * thick;
            using (b.Shade(h.Facade.Roof))
            {
                b.Quad(a + up, c + up, d + up, e + up, strip.Uv(-half - deep, 0), strip.Uv(half + deep, 0), strip.Uv(half, 0.24f), strip.Uv(-half, 0.24f));
                if (lod > 0) continue;
                using (b.Shade(0.75f)) b.Quad(a, c, c + up, a + up, strip.Uv(-half - deep, 0), strip.Uv(half + deep, 0), strip.Uv(half + deep, 0.05f), strip.Uv(-half - deep, 0.05f));
            }
            if (lod == 0) using (b.Shade(0.55f)) b.Quad(c, a, e, d, Atlas.Boards.Uv(half, 0), Atlas.Boards.Uv(-half, 0), Atlas.Boards.Uv(-half, 0.35f), Atlas.Boards.Uv(half, 0.35f));
        }
    }

    private static void Balcony(MeshBuilder b, HallPlan h, int lod)
    {
        const float deep = 0.95f, rail = 0.92f;
        float y = h.WallHeight + 0.04f, wall = h.RoofDepth / 2, front = wall + deep, half = h.RoofWidth / 2 - 0.08f;
        b.Box(Atlas.PlainWood, new(-half, y - 0.14f, wall), new(half, y, front), Sides.All);
        // Boards all along, with a rail on top.
        b.Box(Atlas.Boards, new(-half, y, front - 0.06f), new(half, y + rail, front), Sides.Front | Sides.Back);
        foreach (int s in (int[])[1, -1])
        {
            float x = s * (half - 0.03f);
            b.Box(Atlas.Boards, new(x - 0.03f, y, wall), new(x + 0.03f, y + rail, front), Sides.Left | Sides.Right);
            if (lod < 2) b.Beam(new(x, y + rail + 0.03f, wall), new(x, y + rail + 0.03f, front), X, 0.12f, 0.07f, false);
            b.Beam(new(x, y, front - 0.05f), new(x, h.TopHeight - MathF.Min(deep, h.Style.Overhang) * h.Pitch - 0.02f, front - 0.05f), X, 0.12f, 0.12f, false);
        }
        if (lod > 0) return;
        b.Beam(new(-half - 0.05f, y + rail + 0.03f, front - 0.03f), new(half + 0.05f, y + rail + 0.03f, front - 0.03f), Z, 0.13f, 0.07f);
        int brackets = Math.Max(2, (int)(half * 2 / 1.7f));
        for (int i = 0; i <= brackets; i++)
        {
            float x = -half + 0.1f + (half * 2 - 0.2f) * i / brackets;
            b.Beam(new(x, y - 0.75f, h.Depth / 2), new(x, y - 0.16f, front - 0.2f), X, 0.12f, 0.13f, false);
        }
        if (!h.Facade.FlowerBoxes) return;
        // Geraniums, all along.
        int boxes = (int)(half * 2 / 1.3f);
        for (int i = 0; i < boxes; i++)
        {
            float x = -half + half * 2 * (i + 0.5f) / boxes;
            b.Box(Atlas.PlainWood, new(x - 0.5f, y + rail - 0.18f, front), new(x + 0.5f, y + rail, front + 0.2f), Sides.Front | Sides.Left | Sides.Right | Sides.Bottom);
            using (b.Shade(new Vector3(0.15f, 0.29f, 0.09f))) b.Box(Atlas.Lime, new(x - 0.48f, y + rail - 0.02f, front), new(x + 0.48f, y + rail + 0.1f, front + 0.24f));
            using (b.Shade(i % 3 == 1 ? new Vector3(0.80f, 0.30f, 0.38f) : new Vector3(0.72f, 0.08f, 0.06f)))
                for (int k = 0; k < 4; k++)
                {
                    using var _ = b.Push(Place(x - 0.36f + k * 0.24f, y + rail + 0.06f, front + 0.08f + k % 2 * 0.1f, k));
                    b.Lathe([new(0.09f, 0), new(0.07f, 0.1f), new(0, 0.15f)], 4, Atlas.Lime);
                }
        }
    }

    /// <summary>A board wall in front of the roof, so a shed looks like a bank.</summary>
    private static void FalseFront(MeshBuilder b, HallPlan h, int lod)
    {
        float half = h.RoofWidth / 2 + h.Style.GableOverhang, z = h.RoofDepth / 2 + h.Style.Overhang + 0.04f, low = h.TopHeight - h.Style.Overhang * h.Pitch - 0.1f, high = h.RidgeHeight + h.Style.RoofThickness + 0.2f;
        // Not every one ends in the same line.
        int kind = (int)(h.Width * 100) % 3;
        using (b.Shade(h.Style.Walls == WallKind.Boards ? h.Facade.Walls : Vector3.One))
        {
            b.Box(Atlas.Boards, new(-half, low, z), new(half, high, z + 0.09f), Sides.Around | Sides.Bottom);
            if (kind > 0) b.Box(Atlas.Boards, new(-half * 0.5f, high, z), new(half * 0.5f, high + 0.45f, z + 0.09f), Sides.Around);
        }
        void Cornice(float x0, float x1, float y) => b.Box(Atlas.PlainWood, new(x0 - 0.08f, y, z - 0.05f), new(x1 + 0.08f, y + 0.12f, z + 0.2f), Sides.All);
        if (kind > 0) { Cornice(-half * 0.5f, half * 0.5f, high + 0.45f); Cornice(-half, -half * 0.5f - 0.08f, high); Cornice(half * 0.5f + 0.08f, half, high); }
        else Cornice(-half, half, high);
        if (lod == 2) return;
        // The painted board a shop would have its name on.
        var paint = h.Facade.Paint ?? new Vector3(0.32f, 0.10f, 0.06f);
        float middle = (low + high) / 2 + (kind > 0 ? 0.1f : 0), tall = MathF.Min(0.32f, (high - low) * 0.26f);
        using (b.Shade(paint)) b.Box(Atlas.Lime, new(-half * 0.62f, middle - tall, z + 0.09f), new(half * 0.62f, middle + tall, z + 0.12f), Sides.All);
        if (lod == 0)
        {
            foreach (int s in (int[])[1, -1]) b.Beam(new(-half * 0.64f, middle + s * tall, z + 0.12f), new(half * 0.64f, middle + s * tall, z + 0.12f), Y, 0.07f, 0.06f);
            // Braces behind it, seen from the side.
            foreach (int s in (int[])[1, -1]) b.Beam(new(s * half * 0.9f, high - 0.15f, z), new(s * half * 0.9f, h.TopHeight + 0.55f * (high - low), z - 0.7f), X, 0.08f, 0.08f, false);
        }
    }

    private static void RoofStones(MeshBuilder b, HallPlan h, RoofShape roof, int lod)
    {
        float span = roof.HalfSpan, reach = roof.HalfLength - h.Hip * span - 0.25f;
        foreach (int side in (int[])[1, -1])
            foreach (float t in lod == 0 ? (float[])[0.12f, 0.45f, 0.78f] : [0.12f, 0.6f])
            {
                float Up(float x) => roof.EaveY + t * (roof.RidgeY - roof.EaveY) - h.Sag * (1 - x * x / (roof.HalfLength * roof.HalfLength)) * t + roof.Thickness + 0.05f;
                float z = side * span * (1 - t);
                if (h.Wings.Any(w => w.Side == (side > 0 ? Face.Front : Face.Back))) continue;
                for (int i = 0; i < 2; i++) b.Beam(new(i == 0 ? -reach : 0, Up(i == 0 ? reach : 0), z), new(i == 0 ? 0 : reach, Up(i == 0 ? 0 : reach), z), Y, 0.09f, 0.09f, lod == 0);
                if (lod > 0) continue;
                int n = (int)(reach * 2 / 1.25f);
                for (int i = 0; i < n; i++)
                {
                    float x = -reach + reach * 2 * (i + 0.2f + 0.6f * Noise.Hash(i, side + 3, 71)) / n, r = 0.13f + 0.07f * Noise.Hash(i, side + 5, 72);
                    if (h.ChimneyX is { } c && MathF.Abs(x - c) < 0.7f && t > 0.6f) continue;
                    using var _ = b.Push(Place(x, Up(x) - 0.04f, z - side * 0.14f, i * 1.7f));
                    using var __ = b.Shade(0.8f + 0.3f * Noise.Hash(i, 8, 73));
                    b.Lathe([new(r, 0), new(r * 0.85f, r * 0.8f), new(0, r * 1.1f)], 5, Atlas.Stone);
                }
            }
    }

    // ---------------------------------------------------------------- flat roofs

    private const float Parapet = 0.55f;

    /// <summary>A deck of earth behind a parapet, with the ends of its beams sticking out of the walls.</summary>
    /// <param name="wing">Leans against the hall with its left end, which has no parapet.</param>
    /// <param name="covered">Where another block stands, so no beam may stick out.</param>
    public static void FlatRoof(MeshBuilder b, HallPlan h, int lod, bool wing = false, Func<Face, float, bool>? covered = null)
    {
        const float thick = 0.26f;
        float x = h.RoofWidth / 2, z = h.RoofDepth / 2, top = h.TopHeight, rim = top + Parapet;
        var deck = Atlas.Roof(h.Style.Roof);
        var wall = Atlas.For(h.Style.Walls);
        float left = wing ? -x : -x + thick;
        using (b.Shade(0.96f)) b.Quad(new(left, top + 0.06f, z - thick), new(x - thick, top + 0.06f, z - thick), new(x - thick, top + 0.06f, thick - z), new(left, top + 0.06f, thick - z), deck.Uv(left, 0.1f), deck.Uv(x - thick, 0.1f), deck.Uv(x - thick, 0.95f), deck.Uv(left, 0.95f));
        using (b.Shade(BuildingMesher.OuterTint(h, h.Storeys - 1)))
        {
            foreach (var face in Enum.GetValues<Face>())
            {
                if (wing && face == Face.Left) continue;
                var w = BuildingMesher.WallOf(face, h.RoofWidth, h.RoofDepth, top);
                float half = w.Width / 2, l = wing && face == Face.Back ? half : half - thick, r = wing && face == Face.Front ? half : half - thick;
                // Taken from the middle of the band: its foot may be painted.
                void Upright(float x0, float x1, float y0, float y1, float out_, bool outside)
                {
                    float v0 = 0.45f, v1 = 0.45f + (y1 - y0) / wall.Height;
                    Vector3 p = w.At(x0, y0, out_), q = w.At(x1, y0, out_), up = Y * (y1 - y0);
                    if (outside) b.Quad(p, q, q + up, p + up, wall.Uv(x0, v0), wall.Uv(x1, v0), wall.Uv(x1, v1), wall.Uv(x0, v1));
                    else b.Quad(q, p, p + up, q + up, wall.Uv(x1, v0), wall.Uv(x0, v0), wall.Uv(x0, v1), wall.Uv(x1, v1));
                }
                Upright(-half, half, 0, Parapet, 0, true);
                if (lod < 2) using (b.Shade(0.85f)) Upright(-r, l, 0.06f, Parapet, -thick, false);
                b.Quad(w.At(-half, Parapet), w.At(half, Parapet), w.At(l, Parapet, -thick), w.At(-r, Parapet, -thick), wall.Uv(-half, 0.5f), wall.Uv(half, 0.5f), wall.Uv(l, 0.6f), wall.Uv(-r, 0.6f));
                if (lod == 2) continue;
                // Beam ends along the front and the back.
                if (face is not (Face.Front or Face.Back)) continue;
                int n = lod == 0 ? Math.Max(2, (int)(w.Width / 0.85f)) : 3;
                for (int i = 0; i < n; i++)
                {
                    float at = w.Width * ((i + 0.5f) / n - 0.5f);
                    if (covered?.Invoke(face, at) == true) continue;
                    b.Beam(w.At(at, -0.2f), w.At(at, -0.2f, 0.34f), X, 0.13f, 0.13f, lod == 0);
                }
            }
            // The corners stand a little higher.
            foreach (int sx in (int[])[1, -1])
                foreach (int sz in (int[])[1, -1])
                {
                    if (wing && sx < 0) continue;
                    using var _ = b.Push(Place(sx * (x - 0.2f), rim, sz * (z - 0.2f)));
                    b.Lathe([new(0.28f, 0), new(0.24f, 0.22f), new(0, 0.46f)], 4, wall, MathF.PI / 4);
                }
        }
        if (h.Style.Dome) Dome(b, MathF.Min(x, z) * 0.72f, top, lod);
    }

    private static void Dome(MeshBuilder b, float r, float top, int lod)
    {
        int sides = lod == 0 ? 14 : lod == 1 ? 10 : 6, rings = lod == 0 ? 6 : lod == 1 ? 4 : 2;
        using var _ = b.Push(Matrix4x4.CreateTranslation(0, top, 0));
        b.Lathe([new(r * 1.06f, 0), new(r * 1.06f, 0.75f), new(r, 0.8f)], lod == 2 ? 6 : 8, Atlas.Stone);
        var profile = Enumerable.Range(0, rings + 1).Select(i => MathF.PI / 2 * i / rings).Select(a => new Vector2(MathF.Cos(a) * r, 0.75f + MathF.Pow(MathF.Sin(a), 0.92f) * r * 1.05f)).ToArray();
        using (b.Round()) b.Lathe(profile, sides, Atlas.Lime);
        if (lod < 2) using (b.Push(Matrix4x4.CreateTranslation(0, 0.75f + r * 1.05f, 0))) LandmarkMesher.Crescent(b, 0.8f, lod);
    }

    // ---------------------------------------------------------------- smoke

    public static void Flue(MeshBuilder b, HallPlan h, float x, int lod)
    {
        float ridge = h.RidgeHeight + h.Style.RoofThickness - (h.Style.Flat ? 0 : MathF.Max(0, h.Sag));
        switch (h.Style.Flue)
        {
            case FlueKind.Pipe:
                using (b.Push(Matrix4x4.CreateTranslation(x, 0, -0.35f)))
                {
                    b.Lathe([new(0.12f, h.TopHeight + h.RoofDepth * 0.25f * h.Pitch), new(0.12f, ridge + 0.85f)], lod == 0 ? 7 : 4, Atlas.Iron);
                    b.Lathe([new(0.24f, ridge + 0.95f), new(0, ridge + 1.15f)], lod == 0 ? 7 : 4, Atlas.Iron);
                }
                break;
            case FlueKind.Vent:
                b.Box(Atlas.Dark, new(x - 0.6f, ridge - 0.45f, -0.3f), new(x + 0.6f, ridge + 0.2f, 0.3f), Sides.Around);
                using (b.Push(Matrix4x4.CreateTranslation(x, 0, 0)))
                using (b.Shade(h.Facade.Roof)) new RoofShape(1.3f, 0.7f, ridge + 0.2f, MathF.Min(h.Pitch, 0.8f), 0.2f, 0.16f, 0.09f, 0, 0).Build(b, Atlas.Roof(h.Style.Roof), 1, false);
                break;
            default:
                b.Box(Atlas.Wall, new(x - 0.32f, h.TopHeight, -0.32f), new(x + 0.32f, h.TopHeight + 1.15f, 0.32f), Sides.Around);
                b.Picture(Atlas.Dark, new(x - 0.32f, h.TopHeight + 1.15f, 0.32f), X * 0.64f, -Z * 0.64f);
                break;
        }
    }
}
