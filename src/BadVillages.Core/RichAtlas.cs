using System.Collections.Concurrent;
using System.Numerics;

namespace BadVillages.Core;

/// <summary>Colours, and a glTF normal map (green points up the picture) of the same size.</summary>
public sealed record Surfaces(Image Color, Image Normal);

/// <summary>
/// The detailed version of <see cref="Atlas"/>: the same places for the same materials, so models fit both. Every
/// material is painted as a colour and a height. The height gives the normal map, and it also darkens crevices and
/// lightens edges in the colour, which is what makes low-poly walls look carved instead of printed.
/// </summary>
public static class RichAtlas
{
    private delegate Dot Painter(float x, float y);

    private static readonly Vector3 Warm = new(1, 0.35f, -0.55f), Moss = new(0.42f, 0.46f, 0.25f), Metal = new(0.23f, 0.24f, 0.26f), PaleWood = new(0.78f, 0.63f, 0.43f);

    private static readonly ConcurrentDictionary<(string, int), Lazy<Surfaces>> Cache = new();
    /// <summary>Atlases with materials of somebody's own. Only a few, since every turn of a knob makes another one.</summary>
    private static readonly ConcurrentDictionary<(string, int), Lazy<Surfaces>> Own = new();

    public static Surfaces Get(BuildingStyle style, int size = 2048, Materials? materials = null, CityWall wall = CityWall.None)
    {
        if (Atlas.OwnKey(style, materials, wall) is not { } key) return Cache.GetOrAdd((style.Id, size), _ => new Lazy<Surfaces>(() => Paint(style, size, null, CityWall.None))).Value;
        if (Own.Count >= 4 && !Own.ContainsKey((key, size))) Own.Clear();
        return Own.GetOrAdd((key, size), _ => new Lazy<Surfaces>(() => Paint(materials?.Tone(style) ?? style, size, materials, wall))).Value;
    }

    private static Surfaces Paint(BuildingStyle style, int size, Materials? own, CityWall rampart)
    {
        Image color = new(size, size), normal = new(size, size);
        Parallel.For(0, size, y => { for (int x = 0; x < size; x++) normal.Set(x, y, new Vector3(0.5f, 0.5f, 1)); });
        Vector3 C(string name) => Image.Color(style.Colors[name]);
        Vector3 wall = C("wall"), gap = C("wallGap"), boards = C("boards"), stone = C("stone"), wood = C("wood"), frame = C("frame"), door = C("door"), shutter = C("shutter"), dirt = C("dirt");
        bool logs = style.House.Walls == WallKind.Logs, clay = style.House.Walls == WallKind.Clay, sods = style.House.Walls == WallKind.Turf;

        Fill(Surface.Wall, Atlas.Wall, logs ? (u, v) => Logs(u, v, wall, gap) : clay ? (u, v) => Clay(u, v, wall, gap) : sods ? (u, v) => Sods(u, v, wall, gap) : (u, v) => Plaster(u, v, wall, dirt));
        Fill(Surface.Boards, Atlas.Boards, (u, v) => Planks(u, v, boards, 34, true) * Ends(v));
        Fill(Surface.Stone, Atlas.Stone, (u, v) => Stones(u, v, stone));
        Fill(Surface.Roof, Atlas.Roof0, Roof(style.Roofs[0], C("roof0")));
        Fill(Surface.Roof2, Atlas.Roof1, Roof(style.Roofs[1], C("roof1")));
        Fill(Surface.Timber, Atlas.Wood, (u, v) => Beam(u, v, wood));
        Fill(null, Atlas.Leaf, Leaves);

        // Doors, windows and the like, with the size they usually have in metres.
        if (style.Paper) Put(Atlas.Door, 1, 2, (x, y) => Atlas.Paper(x, y, frame, 1, 2)); else Put(Atlas.Door, 1, 2, (x, y) => PanelDoor(x, y, door, frame));
        Put(Atlas.ChapelDoor, 1.2f, 2.4f, (x, y) => ArchedDoor(x, y, door, Vector3.Lerp(stone, frame, 0.35f)));
        Put(Atlas.BarnDoor, 2.6f, 2.6f, (x, y) => BigDoor(x, y, boards * 0.78f, wood));
        if (style.Paper) Put(Atlas.Window, 0.9f, 0.9f, (x, y) => Atlas.Paper(x, y, frame, 1, 1)); else Put(Atlas.Window, 0.9f, 0.9f, (x, y) => Pane(x, y, frame));
        Put(Atlas.Shutter, 0.5f, 0.9f, (x, y) => ShutterLeaf(x, y, shutter));
        Put(Atlas.PaintedShutter, 0.5f, 0.9f, (x, y) => ShutterLeaf(x, y, new Vector3(0.88f, 0.86f, 0.80f)));
        if (!style.Crosses) Put(Atlas.ChapelWindow, 0.8f, 1.6f, (x, y) => style.Paper ? Atlas.Paper(x, y, frame, 1, 1.4f) : Atlas.Lattice(x, y, frame));
        else Put(Atlas.ChapelWindow, 0.8f, 1.6f, (x, y) => LeadedWindow(x, y, Vector3.Lerp(stone, frame, 0.4f)));
        Put(Atlas.Wattle, 1.2f, 1.2f, (x, y) => Weave(x, y, wood));
        Put(Atlas.LogEnds, 0.29f, 2.6f, (x, y) =>
        {
            float row = y * Atlas.LogRows; int i = (int)row;
            var end = Rings(x, row - i, i, Vector3.Lerp(wall, PaleWood, 0.6f), wall * 0.7f);
            return end.Height < 0 ? new Dot(wall * 0.35f, -0.05f) : end;
        });
        Put(Atlas.LogEnd, 0.3f, 0.3f, (x, y) => Rings(x, y, 5, Vector3.Lerp(wood, PaleWood, 0.75f), wood) with { Height = 0 });
        Put(Atlas.Sail, 1.6f, 6, (x, y) =>
        {
            float gx = MathF.Abs(x * 4 % 1 - 0.5f), gy = MathF.Abs(y * 11 % 1 - 0.5f);
            if (gx > 0.40f || gy > 0.40f) return new Dot(wood * (1.05f + 0.15f * Noise.Value(x * 30, y * 60, 3)), 0.03f);
            return new Dot(new Vector3(0.86f, 0.82f, 0.71f) * (0.93f + 0.09f * Noise.Fbm(x * 8, y * 24, 4, 3)), 0.02f * (gx + gy));
        });
        Put(Atlas.Loft, 0.9f, 0.9f, (x, y) => MathF.Max(MathF.Abs(x - 0.5f), MathF.Abs(y - 0.5f)) > 0.42f ? Beam(x * 0.3f, y, wood * 0.95f) with { Height = 0.03f } : Planks(x * 0.18f, y, boards * 0.85f, 34, false));

        // Small faces of any size and direction use these, so they get no relief of their own.
        Plain(Atlas.Iron, Metal, 0.10f, 9, 9); Plain(Atlas.Hay, new Vector3(0.80f, 0.67f, 0.34f), 0.24f, 5, 26); Plain(Atlas.Soil, C("soil"), 0.18f, 12, 12);
        Plain(Atlas.Water, new Vector3(0.20f, 0.34f, 0.38f), 0.03f, 9, 9); Plain(Atlas.Lime, new Vector3(0.88f, 0.86f, 0.80f), 0.05f, 9, 9); Plain(Atlas.Accent, C("accent"), 0.07f, 9, 9);
        Plain(Atlas.Grass, C("grass"), 0.14f, 14, 14); Plain(Atlas.Dark, new Vector3(0.10f, 0.09f, 0.08f), 0.02f, 9, 9); Plain(Atlas.PlainWood, wood * 1.15f, 0.13f, 3, 16); Plain(Atlas.Gold, new Vector3(0.86f, 0.68f, 0.28f), 0.05f, 9, 9);
        Atlas.PaintMasonry(rampart, style, own, size, color, normal);
        return new Surfaces(color, normal);

        void Fill(Surface? surface, Strip s, Painter paint)
        {
            if (surface is { } which && own?.Usable(which) is { } material)
            {
                var pattern = Atlas.Own(material, which, s, size);
                paint = (u, v) => pattern(u * s.Width, v * s.Height);
            }
            Carve(s.Top, s.Rows, 0, 1024, s.Width, s.Height, true, (x, y) => paint(x, Math.Clamp((y * s.Rows - 4) / (s.Rows - 8), 0, 0.9999f)));
        }
        void Put(Tile t, float width, float height, Painter paint) => Carve(t.Y, t.H, t.X, t.W, width, height, false, paint);
        void Plain(Tile t, Vector3 tone, float noise, float across, float up) => Carve(t.Y, t.H, t.X, t.W, 1, 1, false, (x, y) => new Dot(tone * (1 + noise * Noise.Fbm(x * across, y * up, 31, 3)), 0));

        // Paints one part of the atlas and works out light and slopes from its heights. Never looks past the part's border.
        void Carve(int top, int rows, int left, int width, float metresAcross, float metresUp, bool wraps, Painter paint)
        {
            float scale = size / 1024f;
            int x0 = (int)(left * scale), w = (int)((left + width) * scale) - x0, y0 = (int)(top * scale), h = (int)((top + rows) * scale) - y0;
            float stepX = metresAcross / w, stepY = metresUp / h;
            var colors = new Vector3[w * h];
            var heights = new float[w * h];
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++) (colors[y * w + x], heights[y * w + x]) = paint((x + 0.5f) / w, 1 - (y + 0.5f) / h);
            });
            Carving.Finish(colors, heights, w, h, stepX, stepY, wraps, false, color, normal, x0, y0);
        }
    }

    // ---------------------------------------------------------------- materials; u goes along, v goes up, both 0 to 1

    /// <summary>One stone, plank or tile a little lighter, darker, warmer or colder than the next.</summary>
    private static Vector3 Vary(Vector3 color, float light, float warmth) => color * (Vector3.One * light + Warm * warmth);

    private static float Ends(float v) => (0.74f + 0.26f * Curve.Smooth(0, 0.22f, v)) * (1 - 0.18f * Curve.Smooth(0.82f, 1, v));

    /// <summary>Long cracks along the grain: 0 none, 1 in the middle of one. At most one per unit along, somewhere between 0 and 1 across.</summary>
    /// <param name="width">Half of it at its widest, as a share of across.</param>
    private static float Cracks(float along, float across, ulong seed, float width)
    {
        int cell = (int)MathF.Floor(along);
        if (Noise.Hash(cell, 1, seed) > 0.6f) return 0;
        float reach = 0.25f + 0.25f * Noise.Hash(cell, 2, seed), t = (along - cell - 0.5f) / reach;
        if (MathF.Abs(t) >= 1) return 0;
        float off = MathF.Abs(across - 0.15f - 0.7f * Noise.Hash(cell, 3, seed) - 0.035f * Noise.Value(along * 7, cell, seed + 1));
        return Curve.Smooth(1, 0.3f, off / (width * (1 - t * t) + 1e-4f));
    }

    private static Dot Logs(float u, float v, Vector3 wood, Vector3 gap)
    {
        float row = v * Atlas.LogRows; int i = (int)row;
        float across = row - i + Noise.Value(u * 10, v * 3, 7, 10) * 0.05f;
        if (across is < 0.10f or > 0.95f)
        {
            float lump = Noise.Fbm(u * 90, v * 40, 2, 3, 0.5f, 90);
            return new Dot(gap * (0.84f + 0.13f * lump) * Ends(v), 0.004f * lump);
        }
        float round = (across - 0.10f) / 0.85f * 2 - 1, body = MathF.Sqrt(MathF.Max(0, 1 - round * round));
        float grain = Noise.Fbm(u * 20, row * 9, (ulong)i + 40, 4, 0.6f, 20), crack = Cracks(u * 7, (across - 0.1f) / 0.85f, (ulong)i + 90, 0.05f) * Curve.Smooth(0, 0.5f, body);
        float hewn = Noise.Value(u * 46, row * 2, (ulong)i + 70, 46);
        // Knots push the grain apart.
        int cell = (int)(u * 24);
        float knot = Noise.Hash(cell, i, 3) > 0.88f ? Vector2.Distance(new Vector2((u * 24 % 1 - 0.5f) * 1.15f, across - 0.35f - 0.35f * Noise.Hash(cell, i, 4)), Vector2.Zero) : 9;
        float ring = knot < 0.24f ? 0.12f * MathF.Sin(knot * 85) * Curve.Smooth(0.24f, 0.06f, knot) : 0, heart = Curve.Smooth(0.09f, 0.05f, knot);
        var tone = Vary(wood, 0.72f + 0.34f * body + 0.10f * across + 0.12f * (Noise.Hash(i, 1, 6) - 0.5f), 0.10f * (Noise.Hash(i, 2, 6) - 0.5f) + 0.03f * hewn);
        return new Dot(tone * (1 + 0.17f * grain + 0.06f * hewn + ring) * (1 - 0.5f * crack) * (1 - 0.42f * heart) * Ends(v), 0.012f + 0.055f * body + 0.004f * grain + 0.004f * hewn - 0.014f * crack - 0.004f * heart);
    }

    private static Dot Plaster(float u, float v, Vector3 color, Vector3 dirt)
    {
        float broad = Noise.Fbm(u * 10, v * 4, 11, 4, 0.55f, 10), trowel = Noise.Fbm(u * 34 + v * 9, v * 26, 14, 2, 0.5f, 34), sand = Noise.Value(u * 520, v * 170, 15, 520);
        float splash = Curve.Smooth(0.30f, 0, v + Noise.Fbm(u * 26, 0, 12, 3, 0.55f, 26) * 0.12f);
        float streak = Curve.Smooth(0.25f, 0.8f, Noise.Value(u * 70, v * 1.5f, 16, 70)) * Curve.Smooth(0.35f, 1, v);
        float crack = Curve.Smooth(0.022f, 0.006f, MathF.Abs(Noise.Fbm(u * 12, v * 5, 18, 3, 0.55f, 12))) * Curve.Smooth(0.15f, 0.5f, Noise.Value(u * 9, v * 3, 19, 9));
        // Near the ground the top coat has flaked off here and there.
        float flake = Curve.Smooth(0.46f, 0.52f, Noise.Fbm(u * 30, v * 10, 20, 3, 0.55f, 30) + 0.22f * Curve.Smooth(0.22f, 0, v));
        var coat = Vary(color, 0.97f + 0.07f * broad + 0.045f * trowel, 0.035f * broad) * (1 - 0.09f * streak) * (1 - 0.18f * crack);
        coat = Vector3.Lerp(coat, Vector3.Lerp(color, dirt, 0.45f) * (0.88f + 0.10f * sand), flake);
        coat = Vector3.Lerp(coat, dirt * 0.8f, splash * 0.45f);
        return new Dot(coat * (1 - 0.14f * Curve.Smooth(0.84f, 1, v)), 0.012f + 0.006f * trowel + 0.004f * broad + 0.0008f * sand - 0.005f * flake - 0.002f * crack);
    }

    /// <summary>Mud smoothed by hand: the marks of fingers, chopped straw, cracks from drying, and a foot painted in another earth.</summary>
    private static Dot Clay(float u, float v, Vector3 color, Vector3 paint)
    {
        float broad = Noise.Fbm(u * 9, v * 4, 211, 4, 0.55f, 9), sand = Noise.Value(u * 520, v * 170, 215, 520);
        // Hands went over it in short arcs, each a few fingers wide.
        float palm = Noise.Value(u * 20, v * 8, 216, 20), arc = 0.045f * MathF.Sin(u * MathF.Tau * 9 + v * 5);
        float finger = Noise.Value(u * 30, (v + arc) * 62, 217, 30) * Curve.Smooth(-0.3f, 0.6f, palm);
        float crack = Curve.Smooth(0.014f, 0.003f, MathF.Abs(Noise.Fbm(u * 14, v * 5, 218, 4, 0.55f, 14))) * Curve.Smooth(0.15f, 0.6f, Noise.Value(u * 11, v * 4, 219, 11));
        float x = u * 230, y = v * 74; int cx = (int)x, cy = (int)y;
        float turn = MathF.PI * Noise.Hash(cx, cy, 220);
        var at = new Vector2(x - cx - 0.5f, y - cy - 0.5f);
        float straw = Noise.Hash(cx, cy, 221) > 0.72f && MathF.Abs(at.X * MathF.Sin(turn) - at.Y * MathF.Cos(turn)) < 0.055f && at.Length() < 0.42f ? 1 : 0;
        float edge = v - Atlas.ClayFoot - 0.02f * Noise.Value(u * 24, 0, 213, 24) - 0.004f * Noise.Value(u * 160, 0, 214, 160), foot = Curve.Smooth(0.006f, -0.006f, edge);
        // The paint has worn off where rain splashes up.
        foot *= 1 - 0.7f * Curve.Smooth(0.42f, 0.6f, Noise.Fbm(u * 34, v * 11, 222, 3, 0.55f, 34) + 0.3f * Curve.Smooth(0.16f, 0, v));
        var tone = Vary(Vector3.Lerp(color, paint, foot), 0.97f + 0.12f * broad + 0.035f * finger + 0.03f * sand, 0.05f * broad) * (1 - 0.28f * crack);
        tone = Vector3.Lerp(tone, new Vector3(0.80f, 0.68f, 0.42f), straw * 0.42f * (1 - 0.6f * foot));
        return new Dot(tone * (1 - 0.16f * Curve.Smooth(0.84f, 1, v)), 0.014f + 0.010f * broad + 0.006f * finger + 0.0015f * straw + 0.0008f * sand - 0.005f * crack);
    }

    /// <summary>Turf cut into slanting bricks, one row leaning left and the next right, with a flat strip of sod after every few.</summary>
    internal static Dot Sods(float u, float v, Vector3 color, Vector3 earth)
    {
        const int columns = 54, rows = 16;
        float sway = Noise.Value(u * 18, v * 4, 230, 18) * 0.10f, y = v * rows + sway;
        int row = (int)MathF.Floor(y);
        float fy = y - row, grain = Noise.Fbm(u * 90, v * 34, 231, 4, 0.6f, 90), roots = Noise.Value(u * 420, v * 60, 232, 420);
        float weather = Noise.Fbm(u * 8, v * 4, 233, 3, 0.55f, 8);
        bool strip = row % 4 == 3;
        float x = u * columns + (strip ? 0 : row % 2 == 0 ? fy : 1 - fy) * 0.95f + 0.08f * grain;
        int column = (int)MathF.Floor(x);
        float fx = x - column, random = strip ? 0.5f : Noise.Hash((column % columns + columns) % columns, row, 234);
        float side = strip ? 1 : MathF.Min(fx, 1 - fx), edge = MathF.Min(side * 1.2f, MathF.Min(fy, 1 - fy));
        // The upper side of every sod still has its grass on.
        float green = Math.Clamp(0.25f + 0.55f * Curve.Smooth(0.45f, 0.95f, fy) + 0.5f * weather + 0.35f * (random - 0.5f) + (strip ? 0.3f : 0), 0, 1);
        var tone = Vary(Vector3.Lerp(earth, color, green), 0.86f + 0.24f * random + 0.22f * grain + 0.10f * roots, 0.10f * (random - 0.5f));
        float joint = Curve.Smooth(0.14f, 0.03f, edge);
        return new Dot(tone * (1 - 0.5f * joint) * Ends(v), 0.030f * (1 - joint) + 0.008f * grain + 0.004f * roots + 0.010f * random);
    }

    private static Dot Planks(float u, float v, Vector3 color, int count, bool nails)
    {
        float x = u * count; int i = (int)x % count;
        float across = x - (int)x, side = MathF.Min(across, 1 - across);
        float width = 0.03f + 0.03f * Noise.Hash(i, 5, 13);
        if (side < width * 0.6f) return new Dot(color * 0.34f, -0.012f);
        float bow = Noise.Value(v * 1.5f, i * 3.7f, 21) * 0.10f;
        float grain = Noise.Fbm((across + bow) * 9, v * 5, (ulong)i + 60, 4, 0.6f), crack = Cracks(v * 2, across + bow, (ulong)i + 130, 0.05f);
        float at = 0.15f + 0.7f * Noise.Hash(i, 7, 13), knot = Noise.Hash(i, 6, 13) > 0.5f ? new Vector2((across - 0.5f) * 0.8f, (v - at) * 11).Length() : 9;
        float ring = knot < 0.42f ? 0.13f * MathF.Sin(knot * 42) * Curve.Smooth(0.42f, 0.1f, knot) : 0, heart = Curve.Smooth(0.16f, 0.10f, knot);
        float light = 0.86f + 0.26f * Noise.Hash(i, 0, 13);
        var tone = Vary(color, light, 0.12f * (Noise.Hash(i, 1, 13) - 0.5f)) * (1 + 0.20f * grain + ring) * (1 - 0.5f * crack) * (1 - 0.35f * heart);
        float height = 0.012f * Noise.Hash(i, 2, 13) + 0.012f * Curve.Smooth(width * 0.6f, 0.16f, side) + 0.0025f * grain - 0.008f * crack;
        if (nails && Vector2.Distance(new Vector2((MathF.Abs(across - 0.5f) - 0.24f) * 0.176f, MathF.Min(MathF.Abs(v - 0.07f), MathF.Abs(v - 0.93f)) * 2.6f), Vector2.Zero) is < 0.014f and var d)
            return new Dot(Metal * 0.75f, height + 0.004f * Curve.Smooth(0.014f, 0.004f, d));
        return new Dot(tone, height);
    }

    private static Dot Beam(float u, float v, Vector3 color)
    {
        float grain = Noise.Fbm(u * 11, v * 14 + Noise.Value(u * 6, v * 2, 22, 6) * 1.2f, 17, 4, 0.62f, 11), crack = MathF.Max(Cracks(u * 5, v * 2, 23, 0.07f), Cracks(u * 4 + 0.5f, v * 2 - 1, 24, 0.07f) * Curve.Smooth(0, 0.02f, u) * Curve.Smooth(1, 0.98f, u));
        float adze = Noise.Value(u * 30, v * 2.5f, 24, 30), side = MathF.Min(v, 1 - v);
        float worn = Curve.Smooth(0.09f, 0.02f, side + 0.03f * adze);
        var tone = Vary(color, 0.86f + 0.14f * Curve.Smooth(0, 0.3f, side), 0.04f * adze) * (1 + 0.24f * grain + 0.07f * adze) * (1 - 0.55f * crack) * (1 + 0.28f * worn);
        return new Dot(tone, 0.012f * Curve.Smooth(0, 0.10f, side) + 0.004f * grain + 0.005f * adze - 0.013f * crack);
    }

    internal const int StonesAcross = 14, StonesUp = 6;

    /// <summary>The middle of one of the stones of <see cref="Atlas.Stone"/>, in metres from its lower left corner.</summary>
    internal static Vector2 Middle(int cx, int cy)
    {
        int c = ((cx % StonesAcross) + StonesAcross) % StonesAcross;
        return new Vector2(cx + 0.5f + ((cy & 1) - 0.5f) * 0.5f + (Noise.Hash(c, cy + 9, 1) - 0.5f) * 0.62f, cy + 0.5f + (Noise.Hash(c, cy + 9, 2) - 0.5f) * 0.42f) * new Vector2(Atlas.Stone.Width / StonesAcross, Atlas.Stone.Height / StonesUp);
    }

    private static Dot Stones(float u, float v, Vector3 color)
    {
        // Every stone owns what is nearest to its middle. Distances are in metres, so the joints are equally wide everywhere.
        const int across = StonesAcross, up = StonesUp;
        var here = new Vector2(u * Atlas.Stone.Width, v * Atlas.Stone.Height) + new Vector2(Noise.Value(u * 60, v * 16, 25, 60), Noise.Value(u * 60, v * 16, 26, 60)) * 0.010f;
        int column = (int)(u * across), row = (int)(v * up);
        float first = 99; (int X, int Y) own = default;
        for (int cy = row - 2; cy <= row + 2; cy++)
            for (int cx = column - 2; cx <= column + 2; cx++)
                if (Vector2.DistanceSquared(Middle(cx, cy), here) is var d && d < first) { first = d; own = (cx, cy); }
        var middle = Middle(own.X, own.Y);
        // Joints that meet are rounded off by adding up how near each one is.
        float near = 0;
        for (int cy = own.Y - 2; cy <= own.Y + 2; cy++)
            for (int cx = own.X - 2; cx <= own.X + 2; cx++)
                if ((cx, cy) != own)
                {
                    var other = Middle(cx, cy);
                    near += MathF.Exp(-70 * Vector2.Dot((middle + other) / 2 - here, Vector2.Normalize(other - middle)));
                }
        float edge = -MathF.Log(near) / 70;
        int id = (((own.X % across) + across) % across) * 31 + own.Y;
        float rough = Noise.Fbm(u * 60, v * 18, 5, 4, 0.55f, 60);
        float moss = Curve.Smooth(0.10f, 0.45f, Noise.Fbm(u * 12, v * 4, 27, 3, 0.55f, 12) + 0.25f * Curve.Smooth(0.35f, 0, v)) * Curve.Smooth(0.06f, 0.01f, edge);
        if (edge < 0.010f) return new Dot(Vector3.Lerp(color * (0.60f + 0.10f * rough), Moss * 0.8f, moss * 0.8f), 0.004f * rough);
        // A chiselled face: tilted its own way, with a corner knocked off.
        float turn = MathF.Tau * Noise.Hash(id, 4, 4);
        var tilt = new Vector2(MathF.Cos(turn), MathF.Sin(turn));
        float face = Vector2.Dot(here - middle, tilt), chip = MathF.Max(0, face - 0.055f);
        float body = Curve.Smooth(0.010f, 0.045f, edge);
        var tone = Vary(color, 0.80f + 0.36f * Noise.Hash(id, 3, 4) + 0.35f * face, 0.15f * (Noise.Hash(id, 5, 4) - 0.5f)) * (1 + 0.13f * rough) * (0.82f + 0.18f * body) * (1 + 0.8f * chip);
        return new Dot(Vector3.Lerp(tone, Moss, moss * 0.55f), 0.034f * body + 0.10f * face * body - 0.45f * chip + 0.005f * rough);
    }

    private static Painter Roof(RoofKind kind, Vector3 color) => kind switch
    {
        RoofKind.Thatch => (u, v) => Thatch(u, v, color),
        RoofKind.Tiles => (u, v) => Tiles(u, v, color),
        RoofKind.Turf => (u, v) => Turf(u, v, color),
        RoofKind.Clay => (u, v) => Clay(u, 0.3f + 0.7f * v, color, color * 0.9f),
        RoofKind.Slate => (u, v) => Slates(u, v, color),
        _ => (u, v) => Shingles(u, v, color),
    };

    /// <summary>Sods with grass that hangs over a strip of earth at the eaves.</summary>
    private static Dot Turf(float u, float v, Vector3 color)
    {
        float patch = Noise.Fbm(u * 6, v * 3, 60, 4, 0.55f, 6), tuft = Noise.Fbm(u * 44, v * 26, 61, 3, 0.55f, 44);
        // Blades of three sizes, bent by the wind.
        float lean = u + v * 0.012f * MathF.Sin(u * MathF.Tau * 3), blade = Noise.Value(lean * 520, v * 60, 62, 520) * 0.6f + Noise.Value(lean * 210, v * 34, 63, 210) * 0.4f;
        float hem = 0.035f + 0.02f * Noise.Value(u * 260, 0, 64, 260) + 0.015f * Noise.Value(u * 40, 0, 65, 40);
        if (v < hem) return new Dot(new Vector3(0.34f, 0.26f, 0.18f) * (0.85f + 0.3f * blade), -0.01f);
        float dry = Curve.Smooth(-0.05f, 0.55f, patch + 0.25f * tuft), moss = Curve.Smooth(0.15f, 0.5f, Noise.Fbm(u * 14, v * 8, 66, 3, 0.55f, 14));
        var tone = Vector3.Lerp(color, new Vector3(0.62f, 0.57f, 0.32f), dry * 0.5f);
        tone = Vector3.Lerp(tone, Moss * 0.85f, moss * 0.45f);
        tone = Vary(tone, 0.92f + 0.20f * blade + 0.20f * tuft, 0.05f * tuft);
        // A few flowers, each a couple of centimetres.
        float fx = u * 160, fy = v * 100; int cx = (int)fx, cy = (int)fy;
        float roll = Noise.Hash(cx, cy, 67);
        if (roll > 0.975f && patch < 0.25f && Vector2.Distance(new Vector2(fx - cx, fy - cy), new Vector2(0.5f)) < 0.34f)
            tone = roll > 0.988f ? new Vector3(0.90f, 0.88f, 0.80f) : new Vector3(0.86f, 0.72f, 0.28f);
        return new Dot(tone, 0.020f * tuft + 0.010f * blade + 0.02f);
    }

    /// <summary>Thin split stone: straight edges, and every one its own grey, blue or purple.</summary>
    private static Dot Slates(float u, float v, Vector3 color)
    {
        const int rows = 15, columns = 26;
        float y = v * rows, fy = y - (int)y; int row = (int)y;
        var (column, fx) = At(row);
        float lip = 0.03f + 0.05f * Noise.Hash(column, row, 70) + 0.025f * Noise.Value(u * 400, row, 71, 400);
        if (fy < lip) { row--; fy += 1; (column, fx) = At(row); }
        float random = Noise.Hash(column, row, 72), other = Noise.Hash(column, row, 73), side = MathF.Min(fx, 1 - fx);
        float layers = Noise.Fbm(fx * 5 + column * 7, v * 60 + fx * 3, (ulong)(row + 80), 3, 0.6f), weather = Noise.Fbm(u * 7, v * 4, 74, 4, 0.55f, 7);
        // Split stone breaks in thin steps.
        float step = MathF.Floor((layers + 1) * 3) / 6;
        var tone = Vary(color, 0.78f + 0.36f * random + 0.10f * layers + 0.08f * weather, 0.20f * (other - 0.5f)) * (random > 0.95f ? 0.75f : 1);
        tone *= 1 - 0.45f * Curve.Smooth(0.66f, 1.05f, fy);
        float lichen = Curve.Smooth(0.34f, 0.44f, Noise.Fbm(u * 70, v * 44, 75, 3, 0.5f, 70) + 0.35f * weather);
        tone = Vector3.Lerp(tone, new Vector3(0.66f, 0.65f, 0.50f), lichen * 0.35f);
        float joint = Curve.Smooth(0.015f, 0.045f, side);
        return new Dot(tone * (0.45f + 0.55f * joint), 0.022f * (1 - fy) + 0.008f * random + 0.004f * step + 0.010f * (other - 0.5f) * (fx * 2 - 1) - 0.012f * (1 - joint));

        (int, float) At(int r)
        {
            float x = u * columns + (r & 1) * 0.5f + 0.16f * Noise.Value(u * columns, r * 5.3f, 76, columns);
            int c = (int)MathF.Floor(x);
            return ((c + columns) % columns, x - c);
        }
    }

    private static Dot Thatch(float u, float v, Vector3 color)
    {
        float lean = u + v * 0.004f * MathF.Sin(u * MathF.Tau * 5);
        float straw = Noise.Value(lean * 430, v * 9, 5, 430) * 0.55f + Noise.Value(lean * 160, v * 5, 6, 160) * 0.45f;
        float layer = v * 6 + Noise.Value(u * 26, v * 3, 3, 26) * 0.14f + Noise.Value(u * 300, 0, 4, 300) * 0.07f, step = layer - MathF.Floor(layer);
        float bundle = Noise.Value(u * 48 + MathF.Floor(layer) * 0.5f, MathF.Floor(layer), 7, 48), patch = Noise.Fbm(u * 6, v * 3, 8, 4, 0.5f, 6);
        // Straw goes grey where the weather gets at it, and keeps its gold under the layer above.
        var tone = Vector3.Lerp(color, new Vector3(Vector3.Dot(color, new Vector3(0.3f, 0.6f, 0.1f))) * new Vector3(1.0f, 0.97f, 0.9f), Math.Clamp(0.10f + 0.45f * patch, 0, 0.45f));
        tone = Vary(tone, 0.92f + 0.10f * bundle + 0.19f * straw + 0.08f * patch, 0.05f * bundle);
        tone *= 1.08f - 0.34f * Curve.Smooth(0.62f, 1, step);
        return new Dot(tone * (v > 0.94f ? 0.88f : 1), 0.040f * (1 - step) + 0.006f * straw + 0.010f * bundle);
    }

    private static Dot Tiles(float u, float v, Vector3 color)
    {
        const int rows = 13, columns = 30;
        float y = v * rows; int row = (int)y;
        var (column, fx, fy, below) = Tile(row, y - row);
        float random = Noise.Hash(column, row - below, 14), other = Noise.Hash(column, row - below, 28), bend = fx * 2 - 1;
        float grit = Noise.Fbm(u * 150, v * 90, 29, 3, 0.55f, 150), weather = Noise.Fbm(u * 7, v * 4, 16, 4, 0.55f, 7);
        // Some were fired too long, some are new.
        var tone = Vary(color, 0.80f + 0.32f * random + 0.10f * grit + 0.08f * weather, 0.13f * (other - 0.5f)) * (random > 0.93f ? 0.68f : 1);
        tone *= 1 - 0.42f * Curve.Smooth(0.62f, 1.05f, fy); // in the shadow of the row above
        float lichen = Curve.Smooth(0.30f, 0.42f, Noise.Fbm(u * 60, v * 36, 30, 3, 0.5f, 60) + 0.35f * weather);
        tone = Vector3.Lerp(tone, new Vector3(0.62f, 0.60f, 0.42f) * (0.9f + 0.2f * grit), lichen * 0.32f);
        float joint = Curve.Smooth(0.96f, 0.90f, MathF.Abs(bend));
        float height = 0.032f * (1 - fy) + 0.012f * (1 - bend * bend) + 0.010f * (other - 0.5f) * bend + 0.006f * (random - 0.5f) + 0.0012f * grit;
        return new Dot(tone * (0.55f + 0.45f * joint), height - 0.012f * (1 - joint));

        // A rounded lower end, and past it the tile underneath.
        static (int Column, float X, float Y, int Below) At(float u, int row, float fy, int below)
        {
            float x = u * columns + ((row - below) & 1) * 0.5f;
            return ((int)x % columns, x - (int)x, fy + below, below);
        }
        (int, float, float, int) Tile(int r, float f)
        {
            var top = At(u, r, f, 0);
            float bend = top.X * 2 - 1, lip = 0.02f + 0.30f * (1 - MathF.Sqrt(MathF.Max(0, 1 - bend * bend))) + 0.05f * (Noise.Hash(top.Column, r, 31) - 0.5f);
            return f < lip ? At(u, r, f, 1) : top;
        }
    }

    private static Dot Shingles(float u, float v, Vector3 color)
    {
        const int rows = 12, columns = 38;
        float y = v * rows, fy = y - (int)y; int row = (int)y;
        var (column, fx) = At(row);
        float lip = 0.03f + 0.15f * Noise.Hash(column, row, 14) + 0.03f * Noise.Value(u * 300, row, 32, 300);
        if (fy < lip) { row--; fy += 1; (column, fx) = At(row); }
        float random = Noise.Hash(column, row, 14), other = Noise.Hash(column, row, 28), side = MathF.Min(fx, 1 - fx);
        float grain = Noise.Fbm(fx * 8 + column * 11, v * 22, (ulong)(row + 50), 3, 0.6f), weather = Noise.Fbm(u * 7, v * 4, 16, 4, 0.55f, 7);
        float split = random > 0.7f ? Curve.Smooth(0.05f, 0.015f, MathF.Abs(fx - 0.3f - 0.4f * other)) * Curve.Smooth(0.75f, 0.35f, fy) : 0;
        var silver = new Vector3(Vector3.Dot(color, new Vector3(0.3f, 0.6f, 0.1f))) * new Vector3(1.02f, 1, 0.97f);
        var tone = Vary(Vector3.Lerp(color, silver, Math.Clamp(0.30f + 0.6f * (other - 0.5f) + 0.4f * weather, 0, 0.8f)), 0.82f + 0.36f * random + 0.20f * grain, 0.05f * (other - 0.5f));
        tone *= (1 - 0.40f * Curve.Smooth(0.60f, 1.05f, fy)) * (1 - 0.5f * split);
        float moss = Curve.Smooth(0.20f, 0.5f, Noise.Fbm(u * 40, v * 22, 33, 3, 0.55f, 40) + 0.5f * weather) * Curve.Smooth(1.1f, 0.4f, side * 4 + fy * 0.4f);
        tone = Vector3.Lerp(tone, Moss * 0.95f, moss * 0.5f);
        float joint = Curve.Smooth(0.02f, 0.07f, side);
        return new Dot(tone * (0.50f + 0.50f * joint), 0.030f * (1 - fy) + 0.012f * random + 0.012f * (other - 0.5f) * (fx * 2 - 1) + 0.003f * grain - 0.014f * (1 - joint) - 0.008f * split);

        (int, float) At(int r)
        {
            float x = u * columns + (r & 1) * 0.5f + 0.22f * Noise.Value(u * columns, r * 5.3f, 34, columns);
            int c = (int)MathF.Floor(x);
            return ((c + columns) % columns, x - c);
        }
    }

    private static Dot Leaves(float u, float v)
    {
        const int across = 44, up = 14;
        float x = u * across, y = v * up;
        Dot best = new(new Vector3(0.60f), 0);
        for (int cy = (int)y - 1; cy <= (int)y + 1; cy++)
            for (int cx = (int)MathF.Floor(x) - 1; cx <= (int)x + 1; cx++)
            {
                int c = (cx + across) % across;
                float turn = MathF.Tau * Noise.Hash(c, cy, 35), depth = Noise.Hash(c, cy, 36);
                var d = new Vector2(x - cx - Noise.Hash(c, cy, 37), y - cy - Noise.Hash(c, cy, 38));
                float along = d.X * MathF.Cos(turn) + d.Y * MathF.Sin(turn), side = MathF.Abs(-d.X * MathF.Sin(turn) + d.Y * MathF.Cos(turn));
                float length = 0.80f, half = 0.34f * (1 - along * along / (length * length));
                if (MathF.Abs(along) > length || side > half) continue;
                float height = 0.030f * depth + 0.014f * (1 - side / half) - (side < 0.03f ? 0.006f : 0);
                if (height <= best.Height) continue;
                best = new Dot(Vary(Vector3.One, 0.80f + 0.26f * depth + 0.07f * along, 0.12f * (Noise.Hash(c, cy, 39) - 0.5f)), height);
            }
        return best;
    }

    // ---------------------------------------------------------------- doors, windows, ends

    private static Dot PanelDoor(float x, float y, Vector3 color, Vector3 frame)
    {
        if (x is < 0.1f or > 0.9f || y > 0.95f) return new Dot(frame * (0.98f + 0.14f * Noise.Fbm(x * 40, y * 12, 41, 3)), 0.045f);
        float inner = (x - 0.1f) / 0.8f, plank = inner * 4 % 1, side = MathF.Min(plank, 1 - plank); int i = (int)(inner * 4);
        float grain = Noise.Fbm(plank * 7, y * 9, (ulong)i + 42, 4, 0.6f);
        var wood = new Dot(Vary(color, 0.94f + 0.12f * (Noise.Hash(i, 1, 42) - 0.5f), 0) * (1 + 0.20f * grain) * (0.78f + 0.22f * Curve.Smooth(0, 0.2f, y)) * (side < 0.05f ? 0.5f : 1), 0.010f * Curve.Smooth(0.03f, 0.12f, side) + 0.002f * grain);
        // Strap hinges that taper away from the hinge side, with rivets, and a ring to pull.
        foreach (float at in new[] { 0.20f, 0.78f })
        {
            float half = 0.020f - 0.012f * inner, off = MathF.Abs(y - at);
            if (inner < 0.82f && off < half) return new Dot(Metal * (off < 0.006f && inner * 5 % 1 is > 0.4f and < 0.6f ? 1.9f : 1.05f), 0.020f);
        }
        float ring = Vector2.Distance(new Vector2(x, y * 2), new Vector2(0.78f, 0.96f));
        return ring is < 0.055f and > 0.030f || ring < 0.014f ? new Dot(Metal * 1.3f, 0.025f) : wood;
    }

    private static Dot ArchedDoor(float x, float y, Vector3 color, Vector3 stone)
    {
        float reach = y < 0.76f ? MathF.Abs(x - 0.5f) : Vector2.Distance(new Vector2(x, (y - 0.76f) * 2), new Vector2(0.5f, 0));
        if (reach >= 0.42f)
        {
            // Dressed stones around the arch.
            float along = y < 0.76f ? y * 9 : 6.84f + MathF.Atan2(MathF.Abs(x - 0.5f), MathF.Max(0.001f, (y - 0.76f) * 2)) * 3.5f, joint = MathF.Abs(along % 1 - 0.5f) * 2;
            return new Dot(stone * (0.90f + 0.18f * Noise.Hash((int)along, x < 0.5f ? 1 : 2, 43) + 0.08f * Noise.Fbm(x * 30, y * 60, 44, 3)) * (joint > 0.93f ? 0.65f : 1), joint > 0.93f ? 0.045f : 0.06f);
        }
        if (MathF.Min(MathF.Abs(y - 0.22f), MathF.Abs(y - 0.66f)) is < 0.022f and var off) return new Dot(Metal * (off < 0.007f && x * 9 % 1 < 0.25f ? 1.8f : 1), 0.020f);
        var wood = Planks(x * 0.2f, y, color * 0.9f, 34, false);
        return MathF.Abs(x - 0.5f) < 0.012f ? new Dot(color * 0.35f, -0.01f) : wood with { Height = wood.Height * 0.6f };
    }

    private static Dot BigDoor(float x, float y, Vector3 boards, Vector3 wood)
    {
        float half = x < 0.5f ? x * 2 : (1 - x) * 2; // the two leaves mirror each other
        if (x is < 0.03f or > 0.97f || y > 0.96f) return new Dot(wood * (0.88f + 0.16f * Noise.Fbm(x * 40, y * 40, 45, 3)), 0.06f);
        if (MathF.Abs(x - 0.5f) < 0.008f) return new Dot(wood * 0.25f, -0.02f);
        bool upright = half is < 0.12f or > 0.92f, across = y < 0.07f || MathF.Abs(y - 0.5f) < 0.035f || y > 0.89f;
        bool brace = MathF.Abs((half - 0.1f) / 0.82f - (y < 0.5f ? y * 2 : 2 - y * 2)) < 0.07f;
        if (!upright && !across && !brace) return Planks(x * 0.35f, y, boards, 34, false) * 0.95f;
        var timber = Vector3.Lerp(wood, new Vector3(0.70f, 0.58f, 0.42f), 0.45f); // paler than the walls, so the door reads from afar
        float grain = across ? Noise.Fbm(x * 9, y * 60, 46, 3, 0.6f) : Noise.Fbm(x * 60, y * 9, 47, 3, 0.6f);
        return new Dot(timber * (1.05f + 0.20f * grain), (across ? 0.045f : upright ? 0.042f : 0.036f) + 0.002f * grain);
    }

    private static Vector3 Glass(float x, float y)
    {
        // The sky in the upper half, broken by two slanted streaks.
        float slant = x * 0.6f + y, streak = Curve.Smooth(0.05f, 0.02f, MathF.Abs(slant - 0.86f)) + 0.6f * Curve.Smooth(0.025f, 0.01f, MathF.Abs(slant - 0.98f));
        return Vector3.Lerp(new Vector3(0.12f, 0.16f, 0.20f), new Vector3(0.40f, 0.50f, 0.56f), Curve.Smooth(0.5f, 1.35f, slant)) + new Vector3(0.10f, 0.12f, 0.13f) * streak;
    }

    private static Dot Pane(float x, float y, Vector3 frame)
    {
        float side = MathF.Min(MathF.Min(x, 1 - x), MathF.Min(y, 1 - y));
        if (side < 0.13f)
        {
            bool upright = MathF.Min(x, 1 - x) < 0.13f;
            float grain = upright ? Noise.Fbm(x * 60, y * 8, 48, 3) : Noise.Fbm(x * 8, y * 60, 49, 3);
            return new Dot(frame * ((y < 0.13f ? 0.90f : 1) + 0.09f * grain), 0.040f + (y < 0.13f ? 0.015f : 0));
        }
        float gx = (x - 0.13f) / 0.74f * 2 % 1, gy = (y - 0.13f) / 0.74f * 2 % 1;
        if (gx is < 0.07f or > 0.93f || gy is < 0.07f or > 0.93f) return new Dot(frame * 0.94f, 0.026f);
        // Curtains, drawn back.
        float curtain = MathF.Abs(x - 0.5f) + 0.10f * (0.87f - y) - 0.02f * MathF.Sin(x * 120);
        var glass = Vector3.Lerp(Glass(x, y), new Vector3(0.66f, 0.62f, 0.54f) * (0.9f + 0.12f * MathF.Sin(x * 160)), Curve.Smooth(0.30f, 0.32f, curtain) * 0.55f);
        return new Dot(glass * (0.75f + 0.25f * Curve.Smooth(0.07f, 0.22f, MathF.Min(1 - gy, MathF.Min(gx, 1 - gx)))), 0);
    }

    private static Dot ShutterLeaf(float x, float y, Vector3 color)
    {
        if (MathF.Abs(x - 0.5f) > 0.46f || MathF.Abs(y - 0.5f) > 0.48f) return new Dot(color * 0.62f, -0.01f);
        float grain = Noise.Fbm(x * 26, y * 7, 50, 3, 0.6f);
        // Paint worn down to the wood along the edges.
        var paint = Vector3.Lerp(color * (1 + 0.12f * grain), PaleWood * 0.75f, Curve.Smooth(0.35f, 0.6f, Noise.Fbm(x * 20, y * 20, 51, 3) + 0.3f * Curve.Smooth(0.16f, 0.02f, MathF.Min(MathF.Min(x, 1 - x), MathF.Min(y, 1 - y)))) * 0.7f);
        if (Heart(x, y)) return new Dot(color * 0.4f + new Vector3(0.42f), 0.004f);
        if (MathF.Min(MathF.Abs(y - 0.2f), MathF.Abs(y - 0.86f)) < 0.045f) return new Dot(paint * 1.04f, 0.022f);
        float board = x * 4 % 1;
        return board is < 0.06f or > 0.94f ? new Dot(color * 0.6f, -0.006f) : new Dot(paint * (0.94f + 0.10f * Noise.Hash((int)(x * 4), 1, 52)), 0.004f);

        static bool Heart(float x, float y) => Vector2.Distance(new Vector2(x, y), new Vector2(0.44f, 0.66f)) < 0.07f || Vector2.Distance(new Vector2(x, y), new Vector2(0.56f, 0.66f)) < 0.07f
            || (y < 0.66f && y > 0.54f && MathF.Abs(x - 0.5f) < (y - 0.52f) * 0.95f);
    }

    private static Dot LeadedWindow(float x, float y, Vector3 stone)
    {
        float reach = y < 0.72f ? MathF.Abs(x - 0.5f) : Vector2.Distance(new Vector2(x, (y - 0.72f) * 2), new Vector2(0.5f, 0));
        if (reach >= 0.34f || y <= 0.06f) return new Dot(stone * (1.02f + 0.10f * Noise.Fbm(x * 20, y * 40, 53, 3)) * (y * 7 % 1 < 0.05f ? 0.75f : 1), 0.05f + 0.02f * Curve.Smooth(0.34f, 0.40f, reach));
        float a = x * 4 + y * 8, b = x * 4 - y * 8 + 16;
        if (MathF.Abs(a % 1 - 0.5f) > 0.44f || MathF.Abs(b % 1 - 0.5f) > 0.44f) return new Dot(new Vector3(0.13f), 0.010f);
        float pick = Noise.Hash((int)a, (int)b, 5);
        var tint = pick switch { < 0.16f => new Vector3(1.5f, 0.75f, 0.6f), < 0.32f => new Vector3(1.4f, 1.15f, 0.6f), < 0.46f => new Vector3(0.7f, 1.15f, 0.85f), _ => Vector3.One };
        return new Dot(Glass(x, y) * tint * (0.9f + 0.6f * Noise.Hash((int)a, (int)b, 6)), 0.004f * pick);
    }

    private static Dot Weave(float x, float y, Vector3 wood)
    {
        float up = y * 15, along = x * 6; int row = (int)up;
        float over = MathF.Sin((along + row % 2) * MathF.PI), round = MathF.Sin((up - row) * MathF.PI);
        float stake = MathF.Abs(along - MathF.Round(along)); int pole = (int)MathF.Round(along);
        var twig = Vary(Vector3.Lerp(wood, new Vector3(0.62f, 0.5f, 0.34f), 0.50f + 0.4f * Noise.Hash(row, 1, 3)), 1, 0.10f * (Noise.Hash(row, 2, 3) - 0.5f));
        // Upright stakes show wherever the twigs pass behind them.
        if (stake < 0.13f && ((pole + row) & 1) == 0) return new Dot(wood * (1.05f + 0.2f * Noise.Value(x * 80, y * 14, 54)), 0.020f * MathF.Sqrt(1 - stake * stake / 0.0169f) + 0.012f);
        return new Dot(twig * (0.62f + 0.36f * round + 0.10f * over) * (1 + 0.14f * Noise.Value(x * 40, up * 3, (ulong)row + 55)), 0.022f * round + 0.012f * over);
    }

    private static Dot Rings(float x, float y, int id, Vector3 cut, Vector3 bark)
    {
        var from = new Vector2(x - 0.5f, y - 0.5f);
        float d = from.Length() * 2, angle = MathF.Atan2(from.Y, from.X) / MathF.Tau + 0.5f;
        if (d > 1) return new Dot(bark, -1);
        if (d > 0.87f) return new Dot(bark * (0.95f + 0.2f * Noise.Hash((int)(angle * 24), id, 56)), 0.012f);
        float off = d + 0.05f * Noise.Value(angle * 5, id, 57, 5);
        // Drying opens a few cracks from the middle outwards.
        float spoke = angle * 5 + 0.3f * Noise.Hash(id, 3, 58), crack = Curve.Smooth(0.035f, 0.01f, MathF.Abs(spoke % 1 - 0.5f) * (0.15f + d)) * (Noise.Hash((int)spoke, id, 59) > 0.45f ? 1 : 0);
        return new Dot(cut * (0.88f + 0.12f * MathF.Sin(off * 38) + 0.10f * Noise.Hash(id, 2, 8)) * (1 - 0.55f * crack), 0.010f + 0.0015f * MathF.Sin(off * 38) - 0.010f * crack);
    }
}
