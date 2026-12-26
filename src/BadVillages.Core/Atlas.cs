using System.Collections.Concurrent;
using System.Numerics;

namespace BadVillages.Core;

/// <summary>A band across the whole atlas. It repeats sideways, so long walls and beams need no extra triangles.</summary>
/// <param name="Top">First row, in 1024ths of the atlas.</param>
/// <param name="Rows">Height, in 1024ths.</param>
/// <param name="Width">Metres covered before it repeats.</param>
/// <param name="Height">Metres from the bottom to the top of the band.</param>
/// <param name="Start">Where it begins, as a share of the atlas. Only for a band that is too narrow to repeat.</param>
public readonly record struct Strip(int Top, int Rows, float Width, float Height, float Start = 0)
{
    private const float Guard = 4; // rows never sampled at the edges, against bleeding in small mips

    public float U(float metres) => Start == 0 ? metres / Width : Start + metres / Width; // a plain sum would turn -0 into 0 and change every exported file
    /// <summary><paramref name="up"/> is 0 at the bottom of the band and 1 at the top.</summary>
    public float V(float up) => (Top + Guard + (1 - up) * (Rows - 2 * Guard)) / 1024f;
    public Vector2 Uv(float metres, float up) => new(U(metres), V(up));
}

/// <summary>A picture in the atlas that does not repeat, such as a door.</summary>
public readonly record struct Tile(int X, int Y, int W, int H)
{
    /// <summary>Both from 0 to 1, starting bottom left.</summary>
    public Vector2 Uv(float x, float up) => new((X + 1 + x * (W - 2)) / 1024f, (Y + 1 + (1 - up) * (H - 2)) / 1024f);
}

/// <summary>
/// The one texture every building and prop of a style shares, painted by code. One texture means one material,
/// which is what lets a game engine batch the whole village.
/// </summary>
public static class Atlas
{
    public static readonly Strip Wall = new(0, 176, 8, 2.6f);
    public static readonly Strip Boards = new(176, 144, 6, 2.6f);
    public static readonly Strip Stone = new(320, 112, 6, 1.6f);
    public static readonly Strip Roof0 = new(432, 160, 7, 4.4f);
    public static readonly Strip Roof1 = new(592, 144, 7, 4.4f);
    public static readonly Strip Wood = new(736, 48, 4, 0.5f);
    public static readonly Strip Leaf = new(912, 56, 6, 1.6f);

    public static readonly Tile Door = new(0, 784, 64, 128), ChapelDoor = new(64, 784, 64, 128), BarnDoor = new(128, 784, 128, 128),
        Window = new(256, 784, 64, 64), Shutter = new(256, 848, 64, 64), ChapelWindow = new(320, 784, 64, 128), Wattle = new(384, 784, 128, 128),
        LogEnds = new(512, 784, 32, 128), Sail = new(544, 784, 64, 128), Loft = new(608, 784, 64, 64), LogEnd = new(608, 848, 64, 64);
    /// <summary>White, for facades to colour. Only the rich look has it.</summary>
    public static readonly Tile PaintedShutter = new(672, 784, 64, 64);
    /// <summary>What a city wall of stone or brick is built from; empty without one. See <see cref="RampartMesher"/>.</summary>
    public static readonly Tile Masonry = new(736, 784, 288, 128);
    /// <summary>The part of <see cref="Masonry"/> that repeats in both directions, in 1024ths and in metres. Around it the pattern goes on for a little, against bleeding.</summary>
    internal const int MasonryGuard = 4;
    public const float MasonryWidth = 3, MasonryHeight = 3 * 120 / 280f;
    public static readonly Tile Iron = Swatch(0), Hay = Swatch(1), Soil = Swatch(2), Water = Swatch(3), Lime = Swatch(4), Accent = Swatch(5),
        Grass = Swatch(6), Dark = Swatch(7), PlainWood = Swatch(8), Gold = Swatch(9);

    /// <summary>For haystacks where no roof is thatched: a thin slice of <see cref="Hay"/>, which is all a band can take from it.</summary>
    public static readonly Strip Straw = new(968, 56, 1e5f, 1.2f, 84 / 1024f);

    private static Tile Swatch(int i) => new(i * 56, 968, 56, 56);

    private static readonly ConcurrentDictionary<(string, int), Lazy<Image>> Cache = new();

    private static readonly ConcurrentDictionary<(string, int), Lazy<Image>> OwnCache = new();

    public static Image Get(BuildingStyle style, int size = 1024, Materials? materials = null, CityWall wall = CityWall.None)
    {
        if (OwnKey(style, materials, wall) is not { } key) return Cache.GetOrAdd((style.Id, size), _ => new Lazy<Image>(() => Paint(style, size, null, CityWall.None))).Value;
        if (OwnCache.Count >= 4 && !OwnCache.ContainsKey((key, size))) OwnCache.Clear();
        return OwnCache.GetOrAdd((key, size), _ => new Lazy<Image>(() => Paint(materials?.Tone(style) ?? style, size, materials, wall))).Value;
    }

    /// <summary>Null if nothing in the atlas differs from the style's own.</summary>
    internal static string? OwnKey(BuildingStyle style, Materials? materials, CityWall wall)
    {
        bool masonry = Rampart.OfStone(wall);
        string key = (materials?.Key(Surface.Wall, Surface.Boards, Surface.Stone, Surface.Roof, Surface.Roof2, Surface.Timber) ?? "") + (masonry ? $"|{wall}{materials?.Key(Surface.Masonry)}" : "");
        return key.Trim('|') != "" ? style.Id + "|" + key : null;
    }

    /// <summary>What a wall is built from unless somebody picked something else. Stone is the stone the style's houses stand on.</summary>
    public static Material MasonryOf(CityWall wall, BuildingStyle style) => wall switch
    {
        CityWall.Brick => new Material { Pattern = Pattern.Bricks, Wear = 0.45f },
        CityWall.Ashlar => new Material { Pattern = Pattern.Blocks, Color = Lighter(style.Colors["stone"], 1.12f), Wear = 0.45f },
        _ => new Material { Pattern = Pattern.Fieldstone, Color = Lighter(style.Colors["stone"], 1), Wear = 0.5f },
    };

    /// <summary>What the stones of a wall look like from afar, for single stones that came out of it.</summary>
    internal static Vector3 MasonryColor(CityWall wall, BuildingStyle style) => style.Colors.TryGetValue("masonry", out var own) ? Image.Color(own) : Patterns.Average(MasonryOf(wall, style));

    private static string Lighter(string color, float by)
    {
        var c = Vector3.Clamp(Image.Color(color) * by * 255, Vector3.Zero, new Vector3(255));
        return $"#{(int)c.X:x2}{(int)c.Y:x2}{(int)c.Z:x2}";
    }

    /// <summary>Paints <see cref="Masonry"/>. Without a normal map the relief only shades the colour.</summary>
    internal static void PaintMasonry(CityWall wall, BuildingStyle style, Materials? own, int size, Image color, Image? normal)
    {
        if (!Rampart.OfStone(wall)) return;
        var material = own?.Usable(Surface.Masonry) ?? MasonryOf(wall, style);
        float scale = size / 1024f;
        int guard = (int)(MasonryGuard * scale), left = (int)(Masonry.X * scale), top = (int)(Masonry.Y * scale), w = (int)(Masonry.W * scale), h = (int)(Masonry.H * scale), across = w - 2 * guard, up = h - 2 * guard;
        float stepX = MasonryWidth / across, stepY = MasonryHeight / up;
        var tile = Carving.Carve(across, up, stepX, stepY, true, true, Patterns.Painter(material, MasonryWidth, MasonryHeight, stepX, true));
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int tx = (x - guard + across) % across, ty = (y - guard + up) % up;
                color.Set(left + x, top + y, tile.Color.Get(tx, ty));
                normal?.Set(left + x, top + y, tile.Normal.Get(tx, ty));
            }
    }

    /// <summary>A painter for one band, in metres.</summary>
    internal static Func<float, float, Dot> Own(Material material, Surface surface, Strip s, int size)
    {
        // Beams lie, so what is upright elsewhere runs along them.
        if (surface == Surface.Timber) material = material with { Turned = !material.Turned };
        return Patterns.Painter(material, s.Width, s.Height, s.Width / size, surface == Surface.Stone);
    }

    public static Strip Roof(int index) => index == 0 ? Roof0 : Roof1;
    public static Strip For(WallKind kind) => kind switch { WallKind.Boards => Boards, WallKind.Stone => Stone, _ => Wall };

    // ---------------------------------------------------------------- painting

    private static Image Paint(BuildingStyle style, int size, Materials? own, CityWall rampart)
    {
        var image = new Image(size, size);
        Vector3 C(string name) => style.Colors.TryGetValue(name, out var hex) ? Image.Color(hex) : throw new FormatException($"Style '{style.Id}' has no colour '{name}'.");
        Vector3 wall = C("wall"), gap = C("wallGap"), boards = C("boards"), stone = C("stone"), wood = C("wood"), frame = C("frame"), door = C("door"),
            shutter = C("shutter"), accent = C("accent"), dirt = C("dirt");
        bool logs = style.House.Walls == WallKind.Logs, clay = style.House.Walls == WallKind.Clay, sods = style.House.Walls == WallKind.Turf;

        Fill(Surface.Wall, Wall, logs ? (u, v) => Logs(u, v, wall, gap) : clay ? (u, v) => Clay(u, v, wall, gap) : sods ? (u, v) => RichAtlas.Sods(u, v, wall, gap).Color : (u, v) => Plaster(u, v, wall, dirt));
        Fill(Surface.Boards, Boards, (u, v) => Planks(u, v, boards, 34) * Ends(v));
        Fill(Surface.Stone, Stone, (u, v) => Stones(u, v, stone));
        Fill(Surface.Roof, Roof0, RoofPainter(style.Roofs[0], C("roof0")));
        Fill(Surface.Roof2, Roof1, RoofPainter(style.Roofs[1], C("roof1")));
        Fill(Surface.Timber, Wood, (u, v) => Grain(u, v, wood));
        Fill(null, Leaf, (u, v) =>
        {
            float n = Noise.Fbm(u * 48, v * 14, 21, 2, 0.6f, 48);
            return new Vector3(0.80f + n * 0.22f);
        });

        if (style.Paper) Put(Door, (x, y) => Paper(x, y, frame, 1, 2).Color); else Put(Door, (x, y) => PanelDoor(x, y, door, frame, 4));
        Put(ChapelDoor, (x, y) => ArchedDoor(x, y));
        Put(BarnDoor, (x, y) => BigDoor(x, y));
        if (style.Paper) Put(Window, (x, y) => Paper(x, y, frame, 1, 1).Color); else Put(Window, (x, y) => Pane(x, y, frame, 2, 2));
        Put(Shutter, (x, y) => MathF.Abs(x - 0.5f) > 0.42f || MathF.Abs(y - 0.5f) > 0.44f ? shutter * 0.75f
            : shutter * (0.86f + 0.18f * MathF.Abs(MathF.Sin(y * MathF.PI * 6))) + (Heart(x, y) ? new Vector3(0.35f) : Vector3.Zero));
        if (!style.Crosses) Put(ChapelWindow, (x, y) => (style.Paper ? Paper(x, y, frame, 1, 1.4f) : Lattice(x, y, frame)).Color);
        else Put(ChapelWindow, (x, y) =>
        {
            bool inside = MathF.Abs(x - 0.5f) < 0.34f && y > 0.06f && (y < 0.72f || Vector2.Distance(new Vector2(x, (y - 0.72f) * 2), new Vector2(0.5f, 0)) < 0.34f);
            if (!inside) return Vector3.Lerp(stone, frame, 0.4f) * 1.05f;
            bool lead = MathF.Abs((x * 4 + y * 8) % 1 - 0.5f) > 0.44f || MathF.Abs((x * 4 - y * 8 + 16) % 1 - 0.5f) > 0.44f;
            return lead ? new Vector3(0.12f) : Glass(x, y) * (0.9f + 0.5f * Noise.Hash((int)(x * 4 + y * 8), (int)(x * 4 - y * 8 + 16), 5));
        });
        Put(Wattle, (x, y) =>
        {
            int row = (int)(y * 15), stake = (int)(x * 6 + 0.5f);
            float weave = MathF.Sin((x * 6 + (row % 2)) * MathF.PI), across = y * 15 - row;
            float light = 0.62f + 0.3f * MathF.Sin(across * MathF.PI) + 0.16f * weave;
            var twig = Vector3.Lerp(wood, new Vector3(0.62f, 0.5f, 0.34f), 0.55f + 0.3f * Noise.Hash(row, stake, 3));
            return twig * light;
        });
        Put(LogEnds, (x, y) =>
        {
            float row = y * LogRows; int i = (int)row;
            float d = Vector2.Distance(new Vector2(x, row - i), new Vector2(0.5f));
            if (d > 0.5f) return wall * 0.35f;
            return Vector3.Lerp(wall, new Vector3(0.78f, 0.62f, 0.42f), 0.6f) * (0.82f + 0.12f * MathF.Sin(d * 42) + 0.1f * Noise.Hash(i, 2, 8)) * (d > 0.42f ? 0.7f : 1);
        });
        Put(LogEnd, (x, y) =>
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(0.5f)) * 2;
            return Vector3.Lerp(wood, new Vector3(0.80f, 0.64f, 0.44f), d > 0.86f ? 0.1f : 0.75f) * (0.86f + 0.1f * MathF.Sin(d * 26));
        });
        Put(Sail, (x, y) =>
        {
            bool lattice = MathF.Abs(x * 4 % 1 - 0.5f) > 0.40f || MathF.Abs(y * 11 % 1 - 0.5f) > 0.40f;
            return lattice ? wood * 1.1f : new Vector3(0.86f, 0.82f, 0.71f) * (0.92f + 0.08f * Noise.Value(x * 6, y * 12, 4));
        });
        Put(Loft, (x, y) => MathF.Max(MathF.Abs(x - 0.5f), MathF.Abs(y - 0.5f)) > 0.42f ? wood * 0.9f : Planks(x * 0.18f, y, boards * 0.85f, 34));

        Plain(Iron, new Vector3(0.24f, 0.25f, 0.27f), 0.06f); Plain(Hay, new Vector3(0.80f, 0.67f, 0.34f), 0.14f); Plain(Soil, C("soil"), 0.1f);
        Plain(Water, new Vector3(0.20f, 0.34f, 0.38f), 0.03f); Plain(Lime, new Vector3(0.88f, 0.86f, 0.80f), 0.04f); Plain(Accent, accent, 0.05f);
        Plain(Grass, C("grass"), 0.06f); Plain(Dark, new Vector3(0.10f, 0.09f, 0.08f), 0.02f); Plain(PlainWood, wood * 1.15f, 0.05f); Plain(Gold, new Vector3(0.86f, 0.68f, 0.28f), 0.03f);
        PaintMasonry(rampart, style, own, size, image, null);
        return image;

        void Fill(Surface? surface, Strip s, Func<float, float, Vector3> paint)
        {
            if (surface is { } which && own?.Usable(which) is { } material)
            {
                var pattern = Own(material, which, s, size);
                paint = (u, v) => pattern(u * s.Width, v * s.Height).Color;
            }
            Rows(s.Top, s.Rows, 0, 1024, (x, y) => paint(x, Math.Clamp(1 - (y * s.Rows - 4) / (s.Rows - 8), 0, 0.9999f)));
        }
        void Put(Tile t, Func<float, float, Vector3> paint) => Rows(t.Y, t.H, t.X, t.W, (x, y) => paint(x, 1 - y));
        void Plain(Tile t, Vector3 color, float noise) => Put(t, (x, y) => color * (1 + noise * Noise.Fbm(x * 9, y * 9, 31, 2)));
        void Rows(int top, int rows, int left, int width, Func<float, float, Vector3> paint)
        {
            float scale = size / 1024f;
            int x0 = (int)(left * scale), x1 = (int)((left + width) * scale), y0 = (int)(top * scale), y1 = (int)((top + rows) * scale);
            Parallel.For(y0, y1, y => { for (int x = x0; x < x1; x++) image.Set(x, y, paint((x + 0.5f - x0) / (x1 - x0), (y + 0.5f - y0) / (y1 - y0))); });
        }

        Vector3 ArchedDoor(float x, float y)
        {
            bool inside = MathF.Abs(x - 0.5f) < 0.42f && (y < 0.76f || Vector2.Distance(new Vector2(x, (y - 0.76f) * 2), new Vector2(0.5f, 0)) < 0.42f);
            if (!inside) return Vector3.Lerp(stone, frame, 0.35f) * (0.95f + 0.08f * Noise.Value(x * 6, y * 10, 9));
            if (MathF.Abs(y - 0.22f) < 0.025f || MathF.Abs(y - 0.66f) < 0.025f) return new Vector3(0.2f);
            return Planks(x * 0.2f, y, door * 0.85f, 34) * (MathF.Abs(x - 0.5f) < 0.015f ? 0.4f : 1);
        }

        Vector3 BigDoor(float x, float y)
        {
            float half = x < 0.5f ? x * 2 : (1 - x) * 2; // the two leaves mirror each other
            if (x is < 0.03f or > 0.97f || y > 0.96f) return wood * 0.85f;
            if (MathF.Abs(x - 0.5f) < 0.008f) return wood * 0.25f;
            bool brace = half < 0.12f || half > 0.92f || y < 0.07f || MathF.Abs(y - 0.5f) < 0.035f || y > 0.89f
                || MathF.Abs((half - 0.1f) / 0.82f - (y < 0.5f ? y * 2 : 2 - y * 2)) < 0.07f;
            var timber = Vector3.Lerp(wood, new Vector3(0.70f, 0.58f, 0.42f), 0.45f); // paler than the walls, so the door reads from afar
            return brace ? timber * (1.05f + 0.1f * Noise.Value(x * 30, y * 30, 3)) : Planks(x * 0.35f, y, boards * 0.72f, 34);
        }

        static bool Heart(float x, float y) => Vector2.Distance(new Vector2(x, y), new Vector2(0.44f, 0.70f)) < 0.07f || Vector2.Distance(new Vector2(x, y), new Vector2(0.56f, 0.70f)) < 0.07f
            || (y < 0.70f && y > 0.58f && MathF.Abs(x - 0.5f) < (y - 0.56f) * 0.95f);
    }

    private static float Ends(float v) => (0.72f + 0.28f * Curve.Smooth(0, 0.22f, v)) * (1 - 0.18f * Curve.Smooth(0.82f, 1, v));

    public const int LogRows = 9;

    private static Vector3 Logs(float u, float v, Vector3 wood, Vector3 gap)
    {
        float wobble = Noise.Value(u * 10, v * 3, 7, 10) * 0.05f;
        float row = v * LogRows; int i = (int)row;
        float across = row - i + wobble, bulge = 1 - MathF.Pow(MathF.Abs(across * 2 - 1), 3);
        if (across is < 0.09f or > 0.95f) return gap * (0.86f + 0.12f * Noise.Value(u * 60, v * 30, 2, 60)) * Ends(v);
        float grain = Noise.Fbm(u * 24, row * 5, (ulong)i + 40, 3, 0.6f, 24);
        float knot = Noise.Hash((int)(u * 22), i, 3) > 0.9f ? Curve.Smooth(0.16f, 0.05f, Vector2.Distance(new Vector2(u * 22 % 1, across), new Vector2(0.5f, 0.55f))) : 0;
        return wood * (0.62f + 0.42f * bulge + 0.08f * across) * (0.94f + 0.12f * Noise.Hash(i, 1, 6) + 0.14f * grain) * (1 - 0.4f * knot) * Ends(v);
    }

    private static Vector3 Plaster(float u, float v, Vector3 color, Vector3 dirt)
    {
        float blotch = Noise.Fbm(u * 10, v * 4, 11, 4, 0.55f, 10);
        float splash = Curve.Smooth(0.28f, 0, v + Noise.Fbm(u * 26, 0, 12, 2, 0.5f, 26) * 0.1f);
        return Vector3.Lerp(color * (0.95f + 0.09f * blotch), dirt * 0.8f, splash * 0.45f) * (1 - 0.14f * Curve.Smooth(0.84f, 1, v));
    }

    /// <summary>Mud smoothed by hand, with straw in it and a painted foot.</summary>
    private static Vector3 Clay(float u, float v, Vector3 color, Vector3 paint)
    {
        float blotch = Noise.Fbm(u * 9, v * 4, 211, 4, 0.55f, 9), sweep = Noise.Value(u * 26 + v * 6, v * 22, 212, 26);
        float foot = Curve.Smooth(0.012f, -0.012f, v - ClayFoot - 0.02f * Noise.Value(u * 24, 0, 213, 24));
        return Vector3.Lerp(color, paint, foot) * (0.95f + 0.12f * blotch + 0.05f * sweep) * (1 - 0.16f * Curve.Smooth(0.84f, 1, v));
    }

    internal const float ClayFoot = 0.23f;

    private static Vector3 Planks(float u, float v, Vector3 color, int count)
    {
        float x = u * count; int i = (int)x;
        float across = x - i, edge = across is < 0.05f or > 0.96f ? 0.45f : 1;
        float grain = Noise.Fbm(u * count * 4, v * 3, (ulong)i + 60, 3, 0.6f, count * 4);
        return color * (0.86f + 0.26f * Noise.Hash(i % count, 0, 13) + 0.13f * grain) * edge;
    }

    private static Vector3 Grain(float u, float v, Vector3 color)
    {
        float grain = Noise.Fbm(u * 14, v * 9, 17, 3, 0.6f, 14);
        return color * (1 + 0.16f * grain) * (0.8f + 0.2f * MathF.Sin(v * MathF.PI));
    }

    private static Vector3 Stones(float u, float v, Vector3 color)
    {
        // Cellular pattern on a wrapped grid: the distance to the nearest edge gives the mortar.
        const int across = 20, up = 6;
        float x = u * across, y = v * up;
        float first = 9, second = 9; int id = 0;
        for (int cy = (int)y - 1; cy <= (int)y + 1; cy++)
            for (int cx = (int)MathF.Floor(x) - 1; cx <= (int)x + 1; cx++)
            {
                int wrapped = (cx + across) % across;
                var p = new Vector2(cx + 0.5f + (cy & 1) * 0.5f - 0.25f + (Noise.Hash(wrapped, cy + 9, 1) - 0.5f) * 0.5f, cy + 0.5f + (Noise.Hash(wrapped, cy + 9, 2) - 0.5f) * 0.4f);
                float d = Vector2.Distance(p, new Vector2(x, y) );
                if (d < first) { second = first; first = d; id = wrapped * 31 + cy; } else if (d < second) second = d;
            }
        float edge = second - first;
        float light = 0.8f + 0.34f * Noise.Hash(id, 3, 4) + 0.1f * Noise.Fbm(u * 60, v * 18, 5, 2, 0.5f, 60);
        var tone = color * light * (0.72f + 0.28f * Curve.Smooth(0.04f, 0.3f, edge));
        return edge < 0.09f ? color * 0.58f : tone;
    }

    private static Func<float, float, Vector3> RoofPainter(RoofKind kind, Vector3 color) => kind switch
    {
        RoofKind.Thatch => (u, v) =>
        {
            float layer = v * 5 + Noise.Value(u * 22, v * 5, 3, 22) * 0.10f, step = layer - MathF.Floor(layer);
            float straw = Noise.Value(u * 260, v * 7, 5, 260) * 0.6f + Noise.Value(u * 110, v * 4, 6, 110) * 0.4f;
            float patch = Noise.Fbm(u * 6, v * 3, 8, 3, 0.5f, 6);
            return color * (0.78f + 0.24f * Curve.Smooth(0, 0.35f, step) + 0.20f * straw + 0.13f * patch) * (v > 0.94f ? 0.85f : 1);
        },
        RoofKind.Clay => (u, v) => color * (0.94f + 0.12f * Noise.Fbm(u * 9, v * 5, 23, 3, 0.55f, 9) + 0.05f * Noise.Value(u * 160, v * 90, 24, 160)),
        RoofKind.Turf => (u, v) =>
        {
            float tuft = Noise.Fbm(u * 60, v * 34, 8, 3, 0.55f, 60), patch = Noise.Fbm(u * 6, v * 3, 9, 3, 0.5f, 6);
            var tone = Vector3.Lerp(color, new Vector3(0.62f, 0.58f, 0.32f), Curve.Smooth(0, 0.6f, patch) * 0.5f) * (0.95f + 0.22f * tuft);
            return v < 0.04f ? new Vector3(0.36f, 0.28f, 0.19f) * (1 + 0.2f * tuft) : tone;
        },
        _ => (u, v) =>
        {
            bool tiles = kind == RoofKind.Tiles;
            int rows = tiles ? 13 : 12, columns = tiles ? 30 : 38;
            float y = v * rows; int row = (int)y;
            float x = u * columns + (row & 1) * 0.5f; int column = (int)x % columns;
            float fx = x - (int)x, fy = y - row, random = Noise.Hash(column, row, 14);
            float shade = 0.62f + 0.38f * Curve.Smooth(1.0f, 0.62f, fy); // the row above casts a shadow
            float lip = tiles ? 0.10f + 0.16f * MathF.Pow(MathF.Abs(fx * 2 - 1), 3) : 0.05f + random * 0.12f;
            if (fy < lip) shade *= 0.62f;
            if (fx is < 0.05f or > 0.95f) shade *= 0.66f;
            float curve = tiles ? 0.92f + 0.14f * MathF.Sin(fx * MathF.PI) : 1 + 0.1f * Noise.Value(u * 200, v * 8, 15, 200);
            float moss = 0.12f * Noise.Fbm(u * 7, v * 4, 16, 3, 0.5f, 7);
            return color * shade * curve * (0.86f + 0.30f * random + moss);
        },
    };

    /// <summary>Paper on a lattice. The lower part of a door is boarded.</summary>
    internal static Dot Paper(float x, float y, Vector3 frame, float wide, float high)
    {
        const float rim = 0.09f;
        float side = MathF.Min(MathF.Min(x, 1 - x) * wide, MathF.Min(y, 1 - y) * high);
        if (side < rim) return new Dot(frame * 0.95f, 0.03f);
        float gx = x * 4 % 1, gy = y * 5 * high % 1;
        if (high > 1.5f && y < 0.28f) return new Dot(frame * (0.8f + 0.1f * Noise.Fbm(x * 6, y * 50, 33, 2)), 0.005f);
        if (gx is < 0.07f or > 0.93f || gy is < 0.06f or > 0.94f || high > 1.5f && y < 0.31f) return new Dot(frame, 0.018f);
        return new Dot(new Vector3(0.90f, 0.86f, 0.74f) * (0.95f + 0.05f * Noise.Fbm(x * 12, y * 12 * high, 34, 3)), 0);
    }

    /// <summary>Turned wood in front of a dark room.</summary>
    internal static Dot Lattice(float x, float y, Vector3 frame)
    {
        if (MathF.Min(MathF.Min(x, 1 - x), MathF.Min(y, 1 - y) * 2) < 0.1f || MathF.Abs(y - 0.5f) < 0.025f) return new Dot(frame, 0.03f);
        float a = MathF.Abs((x * 5 + y * 10) % 1 - 0.5f), c = MathF.Abs((x * 5 - y * 10 + 20) % 1 - 0.5f);
        return MathF.Max(a, c) > 0.33f ? new Dot(frame * 0.85f, 0.015f) : new Dot(new Vector3(0.10f, 0.08f, 0.07f), 0);
    }

    private static Vector3 Glass(float x, float y) => Vector3.Lerp(new Vector3(0.13f, 0.17f, 0.21f), new Vector3(0.38f, 0.47f, 0.52f), Curve.Smooth(0.5f, 1.3f, x * 0.6f + y));

    private static Vector3 Pane(float x, float y, Vector3 frame, int columns, int rows)
    {
        if (x is < 0.13f or > 0.87f || y is < 0.13f or > 0.87f) return frame * (y < 0.13f ? 0.85f : 1);
        float gx = (x - 0.13f) / 0.74f * columns % 1, gy = (y - 0.13f) / 0.74f * rows % 1;
        return gx is < 0.07f or > 0.93f || gy is < 0.07f or > 0.93f ? frame * 0.9f : Glass(x, y);
    }

    private static Vector3 PanelDoor(float x, float y, Vector3 color, Vector3 frame, int planks)
    {
        if (x is < 0.1f or > 0.9f || y > 0.95f) return frame;
        float inner = (x - 0.1f) / 0.8f, p = inner * planks % 1;
        if (Vector2.Distance(new Vector2(x, y * 2), new Vector2(0.78f, 0.96f)) < 0.045f) return new Vector3(0.16f);
        if (MathF.Abs(y - 0.18f) < 0.02f || MathF.Abs(y - 0.76f) < 0.02f) return color * 0.62f;
        return color * (p is < 0.05f or > 0.95f ? 0.55f : 0.92f + 0.12f * Noise.Fbm(x * 30, y * 4, 19, 2)) * (0.8f + 0.2f * Curve.Smooth(0, 0.2f, y));
    }
}
