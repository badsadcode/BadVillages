using System.Numerics;
using static BadVillages.Core.Shapes;

namespace BadVillages.Core;

/// <summary>
/// Panels, posts and gates for every <see cref="FenceKind"/> that is not in <see cref="PropMesher"/>. A panel runs along X,
/// is <see cref="PropMesher.PanelLength"/> long and has to look right leaning up a slope; posts stay upright and hide where panels meet.
/// </summary>
internal static class FenceMesher
{
    private const float Half = PropMesher.PanelLength / 2, Buried = PropMesher.Buried;
    /// <summary>On <see cref="Atlas.Hay"/>, dry cane.</summary>
    internal static readonly Vector3 Cane = new(0.60f, 0.72f, 0.50f);
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;

    public static void Panel(MeshBuilder b, FenceKind kind, BuildingStyle style, int lod)
    {
        switch (kind)
        {
            case FenceKind.Boards:
                b.Box(Atlas.Boards, new(-Half, 0.05f, -0.03f), new(Half, 1.55f, 0.03f), Sides.Front | Sides.Back | (lod == 0 ? Sides.Bottom : 0));
                b.Box(Atlas.PlainWood, new(-Half, 1.55f, -0.08f), new(Half, 1.61f, 0.08f), lod == 0 ? Sides.Front | Sides.Back | Sides.Top | Sides.Bottom : Sides.Front | Sides.Back | Sides.Top);
                if (lod == 0) foreach (float y in (float[])[0.35f, 1.2f]) b.Beam(new(-Half, y, -0.06f), new(Half, y, -0.06f), Y, 0.1f, 0.06f, false);
                break;

            case FenceKind.Stakes:
            {
                // Split stakes rammed in side by side, no two alike.
                int count = lod == 0 ? 11 : lod == 1 ? 8 : 4;
                float step = PropMesher.PanelLength / count;
                for (int i = 0; i < count; i++)
                {
                    float x = -Half + step * (i + 0.5f), top = 1.12f + 0.3f * Noise.Hash(i, 2, 13), lean = 0.05f * (Noise.Hash(i, 3, 13) - 0.5f), wide = step * (lod == 2 ? 0.75f : 0.8f);
                    using var _ = b.Shade(0.8f + 0.4f * Noise.Hash(i, 4, 13));
                    if (lod == 0) Stake(b, new(x, -0.1f, 0), new(x + lean, top, 0.04f * (Noise.Hash(i, 5, 13) - 0.5f)), wide);
                    else b.Box(Atlas.PlainWood, new(x - wide / 2, -0.1f, -0.03f), new(x + wide / 2, top, 0.03f), Sides.Front | Sides.Back);
                }
                if (lod < 2) b.Beam(new(-Half, 0.72f, -0.08f), new(Half, 0.72f, -0.08f), Y, 0.09f, 0.05f, false);
                break;
            }

            case FenceKind.Crossed:
                foreach (float y in (float[])[0.2f, 1.02f]) Bar(new(-Half, y, 0), new(Half, y, 0), 0.1f, 0.06f);
                Bar(new(-Half, 0.24f, 0.012f), new(Half, 0.98f, 0.012f), 0.09f, 0.045f);
                Bar(new(-Half, 0.98f, -0.012f), new(Half, 0.24f, -0.012f), 0.09f, 0.045f);
                break;

            case FenceKind.Zigzag:
            {
                // Split rails stacked crosswise. Every panel goes out and back, so their ends always meet.
                const float bend = 0.4f, past = 0.16f;
                int rails = lod == 2 ? 2 : 4;
                float rise = 0.98f / rails, wide = lod == 2 ? 0.2f : 0.15f;
                var way = Vector3.Normalize(new Vector3(Half, 0, bend));
                for (int i = 0; i < rails; i++)
                    foreach (int s in (int[])[1, -1])
                    {
                        // Left and right rails take turns lying on top.
                        float y = 0.1f + rise * (i + (s > 0 ? 0.5f : 0));
                        Vector3 along = way with { X = way.X * s }, end = new(-s * Half, y, -bend / 2), middle = new(0, y, bend / 2);
                        using var _ = b.Shade(0.82f + 0.36f * Noise.Hash(i, s + 1, 17));
                        if (lod == 2) Bar(end, middle, wide, 0.1f); else b.Beam(end - along * past, middle + along * past, Y, wide, 0.13f, lod == 0);
                    }
                break;
            }

            case FenceKind.Roundpole:
            {
                // Thin poles leaning between pairs of uprights, the way they are still built in Scandinavia.
                int poles = lod == 0 ? 6 : lod == 1 ? 4 : 2;
                float gap = 1.3f / poles, wide = lod == 2 ? 0.13f : 0.075f;
                for (int i = 0; i < poles; i++)
                {
                    float low = -0.32f + gap * i, high = low + 0.62f;
                    using var _ = b.Shade(0.85f + 0.3f * Noise.Hash(i, 6, 19));
                    // A pole that starts below the ground comes out of it further along.
                    float from = MathF.Max(0, (0.02f - low) / 0.62f);
                    Bar(new(-Half + from * 2 * Half, low + from * 0.62f, 0), new(Half, high, 0), wide, 0.07f);
                }
                if (lod < 2) Pair(b, 0, lod);
                break;
            }

            case FenceKind.Hedge:
                Hedge(b, style, -Half, Half, lod);
                break;

            case FenceKind.Iron:
            {
                b.Box(Atlas.Stone, new(-Half, -Buried, -0.13f), new(Half, 0.24f, 0.13f), Sides.Front | Sides.Back | Sides.Top);
                foreach (float y in (float[])[0.36f, 1.12f]) b.Box(Atlas.Iron, new(-Half, y, -0.02f), new(Half, y + 0.045f, 0.02f), lod == 0 ? Sides.Front | Sides.Back | Sides.Top | Sides.Bottom : Sides.Front | Sides.Back);
                int bars = lod == 0 ? 12 : lod == 1 ? 10 : 5;
                float half = lod == 2 ? 0.026f : 0.014f;
                for (int i = 0; i < bars; i++)
                {
                    float x = -Half + PropMesher.PanelLength * (i + 0.5f) / bars, top = i % 2 == 0 || lod == 2 ? 1.3f : 1.2f;
                    b.Box(Atlas.Iron, new(x - half, 0.24f, -half), new(x + half, top, half), lod == 0 ? Sides.Around : Sides.Front | Sides.Back);
                    if (lod == 0)
                        foreach (int s in (int[])[1, -1]) // a spear point
                            b.Triangle(new(x - s * 0.034f, top, 0), new(x + s * 0.034f, top, 0), new(x, top + 0.12f, 0), Atlas.Iron.Uv(0, 0), Atlas.Iron.Uv(1, 0), Atlas.Iron.Uv(0.5f, 1));
                }
                break;
            }

            case FenceKind.Plaster:
                Plastered(b, style, new(-Half, -Buried - 0.2f, -0.16f), new(Half, 1.3f, 0.16f), Sides.Front | Sides.Back);
                if (lod == 0) b.Box(Atlas.Stone, new(-Half, -Buried, -0.2f), new(Half, 0.22f, 0.2f), Sides.Front | Sides.Back | Sides.Top);
                Coping(b, style, -Half, Half, 1.3f, lod);
                break;

            case FenceKind.Bamboo:
                foreach (float y in lod == 2 ? (float[])[0.75f] : [0.25f, 0.75f, 1.2f]) using (b.Shade(Cane * 0.8f)) b.Box(Atlas.Hay, new(-Half, y - 0.03f, -0.045f), new(Half, y + 0.03f, 0.045f), Sides.Front | Sides.Back | Sides.Top);
                int canes = lod == 0 ? 14 : lod == 1 ? 9 : 5;
                for (int i = 0; i < canes; i++)
                {
                    float x = -Half + PropMesher.PanelLength * (i + 0.5f) / canes, wide = PropMesher.PanelLength / canes * 0.38f, top = 1.32f + 0.1f * Noise.Hash(i, 7, 23);
                    using var _ = b.Shade(Cane * (0.85f + 0.15f * Noise.Hash(i, 8, 23)));
                    b.Box(Atlas.Hay, new(x - wide, -0.1f, -0.025f), new(x + wide, top, 0.025f), lod == 0 ? Sides.NoBottom : Sides.Front | Sides.Back);
                }
                break;

            case FenceKind.Thorns:
            {
                // Branches thrown on a heap, every other one leaning the other way.
                int count = lod == 0 ? 12 : lod == 1 ? 8 : 5;
                for (int i = 0; i < count; i++)
                {
                    float x = -Half + PropMesher.PanelLength * (i + 0.5f) / count, lean = (i % 2 == 0 ? 0.6f : -0.6f) * (0.5f + Noise.Hash(i, 1, 29)), top = 0.65f + 0.55f * Noise.Hash(i, 2, 29), deep = 0.3f * (Noise.Hash(i, 3, 29) - 0.5f);
                    using var _ = b.Shade(0.55f + 0.45f * Noise.Hash(i, 4, 29));
                    Vector3 from = new(Math.Clamp(x - lean / 2, -Half, Half), -0.1f, -deep), to = new(Math.Clamp(x + lean / 2, -Half, Half), top, deep);
                    b.Beam(from, to, Z, lod == 2 ? 0.16f : 0.08f, lod == 2 ? 0.16f : 0.07f, false);
                    if (lod == 0 && i % 2 == 0) b.Beam(Vector3.Lerp(from, to, 0.55f), Vector3.Lerp(from, to, 0.55f) + new Vector3(-lean * 0.45f, 0.3f, 0.12f - deep), Z, 0.035f, 0.035f, false);
                }
                using (b.Shade(0.6f)) b.Box(Atlas.Wattle, new(-Half, -Buried, -0.12f), new(Half, 0.42f, 0.12f), Sides.Front | Sides.Back | Sides.Top);
                break;
            }

            case FenceKind.DryStone: DryStoneMesher.Panel(b, lod); break;

            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }

        void Bar(Vector3 from, Vector3 to, float wide, float thick)
        {
            if (lod < 2 && kind != FenceKind.Roundpole || lod == 0) { b.Beam(from, to, Y, wide, thick, false); return; }
            // Both faces of a flat board.
            var up = Y * wide / 2;
            b.Quad(from - up, to - up, to + up, from + up, Atlas.Wood.Uv(0, 0), Atlas.Wood.Uv(1, 0), Atlas.Wood.Uv(1, 1), Atlas.Wood.Uv(0, 1));
            b.Quad(to - up, from - up, from + up, to + up, Atlas.Wood.Uv(1, 0), Atlas.Wood.Uv(0, 0), Atlas.Wood.Uv(0, 1), Atlas.Wood.Uv(1, 1));
        }
    }

    public static void Post(MeshBuilder b, FenceKind kind, BuildingStyle style, int lod)
    {
        switch (kind)
        {
            case FenceKind.Boards: PropMesher.Post(b, 0.16f, 1.7f, lod); break;
            case FenceKind.Stakes: Stake(b, new(0, -Buried, 0), new(0, 1.45f, 0), 0.15f); break;
            case FenceKind.Zigzag: PropMesher.Post(b, 0.11f, 1.2f, lod); break;
            case FenceKind.Bamboo: using (b.Shade(Cane * 0.75f)) b.Box(Atlas.Hay, new(-0.06f, -Buried, -0.06f), new(0.06f, 1.5f, 0.06f)); break;
            case FenceKind.Roundpole: Pair(b, 0, lod); break;
            case FenceKind.Hedge: Bushy(b, style, new(-0.3f, -0.15f, -0.3f), new(0.3f, 1.1f, 0.3f)); break;
            case FenceKind.Iron:
                b.Box(Atlas.Stone, new(-0.14f, -Buried, -0.14f), new(0.14f, 0.26f, 0.14f));
                b.Box(Atlas.Iron, new(-0.03f, 0.26f, -0.03f), new(0.03f, 1.45f, 0.03f));
                break;
            case FenceKind.DryStone: DryStoneMesher.Post(b, lod); break;
            // Only fills corners and steps.
            case FenceKind.Plaster: Plastered(b, style, new(-0.17f, -Buried - 0.2f, -0.17f), new(0.17f, 1.36f, 0.17f), Sides.Around); break;
            default: PropMesher.Post(b, 0.14f, PropMesher.FenceHeight + 0.05f, lod); break;
        }
    }

    /// <summary>Two posts, and one or two leaves standing open into the yard (-Z).</summary>
    public static void Gate(MeshBuilder b, FenceKind kind, BuildingStyle style, int lod)
    {
        const float side = PropMesher.GateWidth / 2;
        foreach (int s in (int[])[1, -1])
            using (b.Push(Place(s * side, 0, 0)))
                switch (kind)
                {
                    case FenceKind.DryStone: DryStoneMesher.Pier(b, lod); break;
                    case FenceKind.Iron: Pillar(b, Atlas.Stone, 0.24f, 1.75f, lod); break;
                    case FenceKind.Plaster:
                        Plastered(b, style, new(-0.26f, -Buried - 0.2f, -0.26f), new(0.26f, 1.85f, 0.26f), Sides.Around);
                        Cap(b, 0.34f, 1.85f, lod);
                        break;
                    case FenceKind.Boards: PropMesher.Post(b, 0.2f, 2, lod); break;
                    case FenceKind.Hedge:
                        PropMesher.Post(b, 0.16f, 1.5f, lod);
                        Bushy(b, style, new(s > 0 ? 0.06f : -0.36f, -0.15f, -0.34f), new(s > 0 ? 0.36f : -0.06f, 1.25f, 0.34f)); // around the post, clear of the way
                        break;
                    default: PropMesher.Post(b, 0.18f, 1.5f, lod); break;
                }
        int less = Math.Max(lod, 1);
        if (kind == FenceKind.Iron)
        {
            foreach (int s in (int[])[1, -1])
                using (b.Push(Place(s * (side - 0.2f), 0, -0.12f, s * (MathF.PI / 2 - 0.2f)))) IronLeaf(b, s, 0.62f, lod);
            return;
        }
        // Woven, hedged and walled yards get a gate of pales or boards.
        var leaf = kind switch { FenceKind.Hedge or FenceKind.Stakes => FenceKind.Picket, FenceKind.Zigzag or FenceKind.Roundpole or FenceKind.Thorns => FenceKind.Rail, FenceKind.Plaster => FenceKind.Boards, FenceKind.DryStone => FenceKind.Crossed, _ => kind };
        using (b.Push(Matrix4x4.CreateScale(0.7f, 1, 1) * Place(-side - 0.02f, 0, -0.78f - (kind is FenceKind.Plaster or FenceKind.DryStone ? 0.24f : 0), MathF.PI / 2 - 0.12f)))
            PropMesher.FencePanel(b, leaf, style, less);
    }

    /// <summary>A light leaf from its hinge at the origin, along X towards the middle of the gate.</summary>
    private static void IronLeaf(MeshBuilder b, int side, float width, int lod)
    {
        float x0 = side > 0 ? -width : 0, x1 = x0 + width;
        foreach (float y in (float[])[0.12f, 1.25f]) b.Box(Atlas.Iron, new(x0, y, -0.02f), new(x1, y + 0.05f, 0.02f), Sides.Front | Sides.Back);
        int bars = lod == 2 ? 3 : 5;
        for (int i = 0; i < bars; i++)
        {
            float x = x0 + 0.02f + (width - 0.04f) * i / (bars - 1);
            b.Box(Atlas.Iron, new(x - 0.016f, 0.1f, -0.016f), new(x + 0.016f, 1.45f, 0.016f), lod == 0 ? Sides.Around : Sides.Front | Sides.Back);
        }
    }

    /// <summary>A stake cut to a point.</summary>
    private static void Stake(MeshBuilder b, Vector3 from, Vector3 to, float wide)
    {
        var d = Vector3.Normalize(to - from);
        var neck = to - d * 0.16f;
        b.Beam(from, neck, X, wide, 0.09f, false);
        Vector3 x = X * wide / 2, z = Z * 0.045f;
        Vector3[] c = [neck - x + z, neck + x + z, neck + x - z, neck - x - z];
        using (b.Shade(1.2f)) for (int i = 0; i < 4; i++) b.Triangle(c[i], c[(i + 1) % 4], to, Atlas.Wood.Uv(0, 0.2f), Atlas.Wood.Uv(0, 0.8f), Atlas.Wood.Uv(0.16f, 0.5f));
    }

    /// <summary>Two thin uprights with the poles between them, tied together.</summary>
    private static void Pair(MeshBuilder b, float x, int lod)
    {
        foreach (int s in (int[])[1, -1])
            if (lod == 0) b.Beam(new(x, -Buried, s * 0.07f), new(x + s * 0.02f, 1.4f - 0.08f * s, s * 0.07f), X, 0.06f, 0.06f);
            else b.Box(Atlas.PlainWood, new(x - 0.035f, -Buried, s * 0.07f - 0.03f), new(x + 0.035f, 1.4f, s * 0.07f + 0.03f), Sides.Front | Sides.Back);
        if (lod == 0) foreach (float y in (float[])[0.45f, 0.95f]) b.Box(Atlas.Hay, new(x - 0.05f, y, -0.115f), new(x + 0.05f, y + 0.05f, 0.115f), Sides.All);
    }

    private static void Pillar(MeshBuilder b, Strip strip, float half, float height, int lod)
    {
        b.Box(strip, new(-half, -Buried - 0.2f, -half), new(half, height, half), lod == 0 ? Sides.Around : Sides.NoBottom);
        if (lod == 0) Cap(b, half + 0.06f, height, lod);
    }

    /// <summary>A slab with a shallow point.</summary>
    private static void Cap(MeshBuilder b, float half, float y, int lod)
    {
        using var _ = b.Shade(1.12f);
        b.Box(Atlas.Stone, new(-half, y, -half), new(half, y + 0.09f, half), lod == 0 ? Sides.Around | Sides.Bottom : Sides.NoBottom);
        if (lod > 0) return;
        Vector3[] c = [new(-half, y + 0.09f, half), new(half, y + 0.09f, half), new(half, y + 0.09f, -half), new(-half, y + 0.09f, -half)];
        for (int i = 0; i < 4; i++) b.Triangle(c[i], c[(i + 1) % 4], new(0, y + 0.23f, 0), Atlas.Stone.Uv(0, 0.1f), Atlas.Stone.Uv(half * 2, 0.1f), Atlas.Stone.Uv(half, 0.35f));
    }

    /// <summary>In what the style's houses are plastered with, or whitewash where they are logs.</summary>
    private static void Plastered(MeshBuilder b, BuildingStyle style, Vector3 min, Vector3 max, Sides sides)
    {
        if (style.House.Walls is WallKind.Logs or WallKind.Turf) b.Box(Atlas.Lime, min, max, sides); else b.Box(Atlas.Wall, min, max, sides);
    }

    /// <summary>A little roof that keeps rain off the wall. Tiled if the style has tiles, slates or shingles.</summary>
    private static void Coping(MeshBuilder b, BuildingStyle style, float x0, float x1, float y, int lod)
    {
        const float reach = 0.27f, rise = 0.17f;
        int roof = Array.FindIndex(style.Roofs, r => r is RoofKind.Tiles or RoofKind.Slate or RoofKind.Shingles);
        var strip = roof < 0 ? Atlas.Stone : Atlas.Roof(roof);
        float v = new Vector2(reach, rise).Length() / strip.Height;
        foreach (int s in (int[])[1, -1])
        {
            Vector3 l = new(s > 0 ? x0 : x1, y - 0.03f, s * reach), r = l with { X = s > 0 ? x1 : x0 }, up = new(0, rise + 0.03f, -s * reach);
            b.Quad(l, r, r + up, l + up, strip.Uv(0, 0), strip.Uv(x1 - x0, 0), strip.Uv(x1 - x0, v), strip.Uv(0, v));
            if (lod < 2) using (b.Shade(0.5f)) b.Quad(r, l, l with { Z = s * 0.1f }, r with { Z = s * 0.1f }, Atlas.PlainWood.Uv(1, 0), Atlas.PlainWood.Uv(0, 0), Atlas.PlainWood.Uv(0, 1), Atlas.PlainWood.Uv(1, 1));
        }
    }

    // ---------------------------------------------------------------- green ones

    /// <summary>A clipped hedge with softened edges, darker at its foot.</summary>
    private static void Hedge(MeshBuilder b, BuildingStyle style, float x0, float x1, int lod)
    {
        // Half of the outline, from the ground up: distance from the middle, height, brightness.
        Vector3[] line = lod == 0 ? [new(0.24f, -0.15f, 0.42f), new(0.31f, 0.25f, 0.62f), new(0.33f, 0.8f, 0.8f), new(0.25f, 1.08f, 0.95f), new(0, 1.16f, 1.02f)]
            : lod == 1 ? [new(0.27f, -0.15f, 0.5f), new(0.33f, 0.75f, 0.75f), new(0.22f, 1.1f, 0.98f), new(0, 1.14f, 1)] : [new(0.3f, -0.1f, 0.68f), new(0.28f, 1.12f, 1), new(0, 1.12f, 1)];
        int parts = lod == 0 ? 3 : 1;
        var leaf = Image.Color(style.Colors["leaf"]);
        foreach (int s in (int[])[1, -1])
        {
            for (int i = 0; i + 1 < line.Length; i++)
                for (int k = 0; k < parts; k++)
                {
                    using var _ = b.Shade(PropMesher.LeafTint(leaf, (line[i].Z + line[i + 1].Z) / 2, -0.04f));
                    float l = s > 0 ? k : parts - k, r = s > 0 ? k + 1 : parts - k - 1;
                    Vector3 lo = At(line[i], l), ro = At(line[i], r), lu = At(line[i + 1], l), ru = At(line[i + 1], r);
                    float u0 = l / parts * 2, u1 = r / parts * 2, v0 = i * 0.23f, v1 = v0 + 0.23f;
                    // Two triangles, because a lumpy patch is not flat.
                    b.Triangle(lo, ro, ru, Atlas.Leaf.Uv(u0, v0), Atlas.Leaf.Uv(u1, v0), Atlas.Leaf.Uv(u1, v1));
                    b.Triangle(lo, ru, lu, Atlas.Leaf.Uv(u0, v0), Atlas.Leaf.Uv(u1, v1), Atlas.Leaf.Uv(u0, v1));
                }

            // The ends stay as they are, so that the next panel fits.
            Vector3 At(Vector3 p, float along)
            {
                float t = along / parts, lump = t is > 0 and < 1 && p.X > 0 ? 0.09f * (Noise.Hash((int)along, (int)(p.Y * 20) + 40 + s, 23) - 0.4f) : 0;
                return new(x0 + (x1 - x0) * t, p.Y + lump * 0.5f, s * (p.X + lump));
            }
        }
    }

    private static void Bushy(MeshBuilder b, BuildingStyle style, Vector3 min, Vector3 max)
    {
        var leaf = Image.Color(style.Colors["leaf"]);
        using (b.Shade(PropMesher.LeafTint(leaf, 0.72f, -0.04f))) b.Box(Atlas.Leaf, min, max, Sides.Around);
        using (b.Shade(PropMesher.LeafTint(leaf, 1, -0.04f))) b.Box(Atlas.Leaf, min, max, Sides.Top);
    }
}
