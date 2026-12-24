using System.Numerics;

namespace BadVillages.Core;

/// <summary>What the texture generator can draw. <see cref="Picture"/> stands for a file from the disk instead.</summary>
public enum Pattern
{
    Picture, Plaster, Bricks, Blocks, Fieldstone, Flagstones, Cobbles, Gravel, Planks, Clapboards, Logs, Wood, Tiles, Shingles, Slates, Thatch, Turf, Grass, Earth,
}

/// <param name="Color">Used unless somebody picks another one.</param>
/// <param name="Joint">Null if the pattern has no second colour.</param>
/// <param name="JointName">What the second colour is for.</param>
public sealed record PatternInfo(Pattern Kind, string Label, string Color, string? Joint, string JointName = "Joints");

/// <summary>One spot of a painted surface.</summary>
/// <param name="Height">Metres above the face.</param>
internal readonly record struct Dot(Vector3 Color, float Height)
{
    public static Dot operator *(Dot d, float light) => d with { Color = d.Color * light };
}

/// <summary>
/// The texture generator. Every pattern is drawn in metres on a rectangle that repeats in both directions, as a colour
/// and a height, so the same code fills strips of the atlas, ground tiles and files somebody wants to use elsewhere.
/// </summary>
public static class Patterns
{
    public static readonly IReadOnlyList<PatternInfo> All =
    [
        new(Pattern.Plaster, "Plaster", "#e2d6ba", "#a08d6e", "Under it"), new(Pattern.Bricks, "Bricks", "#9c5540", "#c4b7a0"), new(Pattern.Blocks, "Stone blocks", "#b5aa92", "#8b816c"),
        new(Pattern.Fieldstone, "Fieldstone", "#96907f", "#6d6656"), new(Pattern.Flagstones, "Flagstones", "#a39c8c", "#6f6552"), new(Pattern.Cobbles, "Cobbles", "#938d80", "#655a47"),
        new(Pattern.Gravel, "Gravel", "#a59a86", "#7f715a", "Between"), new(Pattern.Planks, "Planks", "#8a6a4c", "#33261b"), new(Pattern.Clapboards, "Clapboards", "#b9ad94", "#4a4034"),
        new(Pattern.Logs, "Logs", "#8a6440", "#d2c6aa"), new(Pattern.Wood, "Bare wood", "#7d5b3c", null), new(Pattern.Tiles, "Roof tiles", "#a5583b", "#5c2f22", "Shadow"),
        new(Pattern.Shingles, "Shingles", "#7b6450", "#3b2f25", "Shadow"), new(Pattern.Slates, "Slates", "#626872", "#33363c", "Shadow"), new(Pattern.Thatch, "Thatch", "#a08a58", null),
        new(Pattern.Turf, "Turf", "#6d7d3e", "#8f8a4c", "Dry"), new(Pattern.Grass, "Grass", "#6b7f40", "#8f9053", "Dry"), new(Pattern.Earth, "Earth", "#9c8058", "#6b563b", "Cracks"),
    ];

    public static PatternInfo Info(Pattern kind) => All.FirstOrDefault(p => p.Kind == kind) ?? new(Pattern.Picture, "Picture", "#ffffff", null);

    /// <summary>Metres that show a pattern well when it is saved as a square tile.</summary>
    public static float TileMetres(Material m) => m.Pattern == Pattern.Picture ? m.Metres : 2 * MathF.Max(1, m.Size);

    /// <summary>A square that repeats, for use anywhere: colours and a normal map with green up.</summary>
    public static Surfaces Tile(Material material, int size, float metres = 0)
    {
        if (metres <= 0) metres = TileMetres(material);
        float step = metres / size;
        return Carving.Carve(size, size, step, step, true, true, Painter(material, metres, metres, step, true));
    }

    /// <summary>What a material looks like from afar.</summary>
    public static Vector3 Average(Material m)
    {
        if (m.Pattern == Pattern.Picture) return Picture.Get(m.File!).Average * Tint(m);
        const int probes = 40;
        float metres = TileMetres(m);
        var paint = Painter(m, metres, metres, metres / probes, true);
        var sum = Vector3.Zero;
        for (int i = 0; i < probes * probes; i++) sum += paint((i % probes + 0.5f) * metres / probes, (i / probes + 0.5f) * metres / probes).Color;
        return Vector3.Clamp(sum / (probes * probes), Vector3.Zero, Vector3.One);
    }

    private static Vector3 Tint(Material m) => Image.Color(m.Color ?? Info(m.Pattern).Color);

    /// <summary>Paints by metres from the bottom left corner of an area that repeats after its width, and with <paramref name="stacks"/> also after its height.</summary>
    /// <param name="step">Metres between samples.</param>
    internal static Func<float, float, Dot> Painter(Material m, float width, float height, float step, bool stacks)
    {
        if (m.Turned)
        {
            var paint = Painter(m with { Turned = false }, height, width, step, true);
            return (x, y) => paint(y, x);
        }
        if (m.Pattern == Pattern.Picture) return FromPicture(m, width, height, step, stacks);
        var f = new Field(width, height, m);
        Func<float, float, Dot> pattern = m.Pattern switch
        {
            Pattern.Plaster => f.Plaster, Pattern.Bricks => f.Bricks, Pattern.Blocks => f.Blocks, Pattern.Fieldstone => f.Fieldstone, Pattern.Flagstones => f.Flagstones, Pattern.Cobbles => f.Cobbles,
            Pattern.Gravel => f.Gravel, Pattern.Planks => f.Planks, Pattern.Clapboards => f.Clapboards, Pattern.Logs => f.Logs, Pattern.Wood => f.Wood, Pattern.Tiles => f.Tiles, Pattern.Shingles => f.Shingles,
            Pattern.Slates => f.Slates, Pattern.Thatch => f.Thatch, Pattern.Turf => f.Turf, Pattern.Grass => f.Grass, _ => f.Earth,
        };
        return (x, y) => pattern(x, y) is var d ? d with { Height = d.Height * m.Relief } : d;
    }

    private static Func<float, float, Dot> FromPicture(Material m, float width, float height, float step, bool stacks)
    {
        var picture = Picture.Get(m.File!);
        var tint = Tint(m);
        // A whole number of copies, so there is no seam where the area repeats.
        float across = width / MathF.Max(1, MathF.Round(width / m.Metres)), up = across * picture.Aspect;
        if (stacks) up = height / MathF.Max(1, MathF.Round(height / up));
        float share = step / across, middle = Light(picture.Average);
        return (x, y) =>
        {
            var color = picture.Sample(x / across, y / up, share);
            // Dark is deep: wrong for a painted flower, right for nearly every wall.
            return new Dot(color * tint, (Light(color) - middle) * 0.035f * m.Relief);
        };
        static float Light(Vector3 c) => Vector3.Dot(c, new Vector3(0.3f, 0.6f, 0.1f));
    }

    /// <summary>One material on one area: how many units fit, and noise that repeats with it.</summary>
    private sealed class Field(float width, float height, Material m)
    {
        private readonly Vector3 _color = Tint(m), _joint = Image.Color(m.Joint ?? Info(m.Pattern).Joint ?? "#000000");
        private readonly float _size = m.Size, _wear = m.Wear;
        private readonly ulong _seed = m.Seed * 977;

        private static int Fit(float room, float unit) => Math.Max(1, (int)MathF.Round(room / unit));
        private static int Even(float room, float unit) => 2 * Math.Max(1, (int)MathF.Round(room / unit / 2));
        private static int Mod(int a, int b) => (a % b + b) % b;
        private float Roll(int a, int b, ulong k) => Noise.Hash(a, b, _seed + k);
        private static Vector3 Vary(Vector3 c, float light, float warmth) => c * (Vector3.One * light + new Vector3(1, 0.35f, -0.55f) * warmth);
        private static readonly Vector3 Moss = new(0.42f, 0.46f, 0.25f);

        /// <summary>-1 to 1, with features about so many metres apart.</summary>
        private float Rough(float x, float y, float sx, float sy, ulong k)
        {
            int across = Fit(width, sx), up = Fit(height, sy);
            float u = x / width * across, v = y / height * up, blend = Curve.Smooth(0.75f, 1, y / height), value = Noise.Value(u, v, _seed + k, across);
            return blend <= 0 ? value : value + (Noise.Value(u, v - up, _seed + k, across) - value) * blend;
        }

        private float Rough(float x, float y, float s, ulong k) => (Rough(x, y, s, s, k) * 4 + Rough(x, y, s / 2, s / 2, k + 1) * 2 + Rough(x, y, s / 4, s / 4, k + 2)) / 7;

        /// <summary>How mossy or stained a spot is, 0 to 1.</summary>
        private float Old(float x, float y, ulong k) => _wear * Curve.Smooth(-0.1f, 0.6f, Rough(x, y, 0.8f, k) + 0.35f * (_wear - 0.5f));

        public Dot Plaster(float x, float y)
        {
            float s = _size, broad = Rough(x, y, 0.9f * s, 1), trowel = Rough(x, y, 0.22f * s, 4), sand = Rough(x, y, 0.012f, 0.012f, 7);
            float flake = _wear <= 0 ? 0 : Curve.Smooth(0.72f - 0.55f * _wear, 0.78f - 0.55f * _wear, Rough(x, y, 0.5f * s, 8));
            float crack = Curve.Smooth(0.03f, 0.008f, MathF.Abs(Rough(x, y, 0.7f * s, 12))) * Curve.Smooth(0.1f, 0.5f, Rough(x, y, 1.1f, 1.1f, 16)) * MathF.Min(1, _wear * 1.6f);
            var coat = Vary(_color, 0.98f + 0.06f * broad + 0.045f * trowel, 0.03f * broad) * (1 - 0.25f * crack);
            return new Dot(Vector3.Lerp(coat, _joint * (0.9f + 0.12f * sand), flake), 0.006f * trowel + 0.004f * broad + 0.0008f * sand - 0.006f * flake - 0.003f * crack);
        }

        /// <summary>Rows of units, every second one shifted by half.</summary>
        private (int Column, int Row, float X, float Y, float Side) Course(float x, float y, float unitWidth, float unitHeight)
        {
            int columns = Fit(width, unitWidth), rows = Even(height, unitHeight);
            float v = y / height * rows; int row = (int)MathF.Floor(v);
            float u = x / width * columns + (row & 1) * 0.5f; int column = (int)MathF.Floor(u);
            float fx = u - column, fy = v - row;
            return (Mod(column, columns), Mod(row, rows), fx, fy, MathF.Min(MathF.Min(fx, 1 - fx) * width / columns, MathF.Min(fy, 1 - fy) * height / rows));
        }

        private Dot Masonry(float x, float y, float unitWidth, float unitHeight, float joint, float round, float variety)
        {
            float wobble = (0.15f + _wear) * joint;
            var (c, r, fx, fy, side) = Course(x + Rough(x, y, 0.05f, 0.05f, 20) * wobble, y + Rough(x, y, 0.05f, 0.05f, 21) * wobble, unitWidth, unitHeight);
            float rough = Rough(x, y, 0.06f * _size, 22), sand = Rough(x, y, 0.014f, 0.014f, 25), old = Old(x, y, 26);
            if (side < joint / 2) return new Dot(Vector3.Lerp(_joint * (0.92f + 0.10f * rough + 0.06f * sand), Moss * 0.8f, old * 0.5f), 0.0015f * sand);
            // Old corners are knocked off.
            float chip = _wear * Curve.Smooth(0.25f, 0.9f, rough + 0.25f - side / (joint * 3)), body = Curve.Smooth(joint / 2, joint / 2 + round, side);
            float light = 1 + variety * (Roll(c, r, 1) - 0.5f) + 0.09f * rough + 0.05f * sand;
            if (Roll(c, r, 2) > 0.93f) light *= 0.78f;
            var tone = Vary(_color, light, variety * 0.45f * (Roll(c, r, 3) - 0.5f)) * (0.80f + 0.20f * body) * (1 - 0.18f * chip);
            float tilt = (Roll(c, r, 4) - 0.5f) * (fx - 0.5f) + (Roll(c, r, 5) - 0.5f) * (fy - 0.5f);
            return new Dot(Vector3.Lerp(tone, Moss, old * 0.22f), (0.010f + 0.004f * Roll(c, r, 6)) * body + 0.004f * tilt + 0.0025f * rough + 0.0006f * sand - 0.005f * chip);
        }

        public Dot Bricks(float x, float y) => Masonry(x, y, 0.25f * _size, 0.078f * _size, 0.012f * _size, 0.006f * _size, 0.34f);
        public Dot Blocks(float x, float y) => Masonry(x, y, 0.56f * _size, 0.29f * _size, 0.014f * _size, 0.020f * _size, 0.22f) is var d ? d with { Height = d.Height * 1.8f } : d;

        /// <summary>Stones that own what is nearest to their middle.</summary>
        /// <param name="corners">Higher is sharper.</param>
        /// <returns>Which one, metres to its edge, and the way from its middle.</returns>
        private (int Id, float Edge, Vector2 Off) Cell(float x, float y, float unitWidth, float unitHeight, float jitter, float corners = 8)
        {
            int columns = Math.Max(3, Fit(width, unitWidth)), rows = Math.Max(4, Even(height, unitHeight));
            var unit = new Vector2(width / columns, height / rows);
            var here = new Vector2(x, y);
            int column = (int)MathF.Floor(x / unit.X), row = (int)MathF.Floor(y / unit.Y);
            Vector2 Middle(int cx, int cy)
            {
                int c = Mod(cx, columns), r = Mod(cy, rows);
                return new Vector2(cx + 0.5f + ((r & 1) - 0.5f) * 0.5f + (Roll(c, r, 30) - 0.5f) * jitter, cy + 0.5f + (Roll(c, r, 31) - 0.5f) * jitter * 0.8f) * unit;
            }
            float first = float.MaxValue; int ox = 0, oy = 0;
            for (int cy = row - 2; cy <= row + 2; cy++)
                for (int cx = column - 2; cx <= column + 2; cx++)
                    if (Vector2.DistanceSquared(Middle(cx, cy), here) is var d && d < first) (first, ox, oy) = (d, cx, cy);
            var middle = Middle(ox, oy);
            // Adding up how near each border is rounds the corners off.
            float near = 0, sharp = corners / unit.Y;
            for (int cy = oy - 2; cy <= oy + 2; cy++)
                for (int cx = ox - 2; cx <= ox + 2; cx++)
                    if ((cx, cy) != (ox, oy) && Middle(cx, cy) is var other) near += MathF.Exp(-sharp * Vector2.Dot((middle + other) / 2 - here, Vector2.Normalize(other - middle)));
            return (Mod(ox, columns) + Mod(oy, rows) * 131, -MathF.Log(near) / sharp, here - middle);
        }

        private Dot Stones(float x, float y, float unitWidth, float unitHeight, float jitter, float joint, float round, float high, float mossy)
        {
            float bend = 0.02f * unitWidth / 0.3f;
            var (id, edge, off) = Cell(x + Rough(x, y, 0.09f * _size, 0.09f * _size, 33) * bend, y + Rough(x, y, 0.09f * _size, 0.09f * _size, 34) * bend, unitWidth, unitHeight, jitter);
            float rough = Rough(x, y, 0.09f * _size, 35), sand = Rough(x, y, 0.016f, 0.016f, 38), old = Old(x, y, 39) * mossy;
            if (edge < joint) return new Dot(Vector3.Lerp(_joint * (0.92f + 0.14f * rough + 0.08f * sand), Moss * 0.8f, old * 0.8f), 0.003f * rough + 0.001f * sand);
            float body = Curve.Smooth(joint, joint + round, edge), turn = MathF.Tau * Roll(id, 1, 40), face = Vector2.Dot(off, new Vector2(MathF.Cos(turn), MathF.Sin(turn))) / unitWidth;
            var tone = Vary(_color, 0.84f + 0.32f * Roll(id, 2, 40) + 0.10f * rough + 0.05f * sand + 0.10f * face, 0.14f * (Roll(id, 3, 40) - 0.5f)) * (0.82f + 0.18f * body);
            return new Dot(Vector3.Lerp(tone, Moss, old * 0.6f * Curve.Smooth(joint + round * 1.5f, joint, edge)), high * body + high * 0.7f * face * body + 0.004f * rough + 0.0008f * sand);
        }

        public Dot Fieldstone(float x, float y) => Stones(x, y, 0.42f * _size, 0.27f * _size, 0.62f, 0.010f * _size, 0.04f * _size, 0.032f, 1);
        public Dot Flagstones(float x, float y) => Stones(x, y, 0.62f * _size, 0.50f * _size, 0.70f, 0.009f * _size, 0.012f * _size, 0.010f, 1);
        public Dot Cobbles(float x, float y) => Stones(x, y, 0.17f * _size, 0.15f * _size, 0.34f, 0.010f * _size, 0.05f * _size, 0.018f, 0.8f);

        public Dot Gravel(float x, float y)
        {
            // Two layers of pebbles, the larger ones on top.
            var top = Cell(x, y, 0.075f * _size, 0.065f * _size, 0.8f);
            bool there = Roll(top.Id, 1, 50) > 0.45f && top.Edge > 0.006f * _size;
            var (id, edge, _) = there ? top : Cell(x + 0.013f, y + 0.007f, 0.034f * _size, 0.030f * _size, 0.8f);
            float sand = Rough(x, y, 0.014f, 0.014f, 51), dome = Curve.Smooth(0, (there ? 0.03f : 0.014f) * _size, edge);
            if (!there && edge < 0.002f * _size) return new Dot(_joint * (0.85f + 0.10f * sand), 0);
            return new Dot(Vary(_color, 0.76f + 0.42f * Roll(id, 2, there ? 52u : 53u) + 0.05f * sand, 0.16f * (Roll(id, 3, 54) - 0.5f)) * (0.70f + 0.30f * dome), (there ? 0.013f : 0.004f) * dome + 0.0005f * sand);
        }

        /// <summary>Wood with its grain upright: cracks, knots and silvery old age.</summary>
        private Dot Board(float x, float y, float across, int id, float boardWidth)
        {
            // Grain runs on over the top edge, because it only depends on noise that repeats.
            float bow = Rough(x, y, 5, 1.3f * _size, (ulong)(60 + id % 7)) * 0.02f, grain = Rough(x + bow + id * 0.37f, y, 0.022f, 0.9f, 68) * 0.55f + Rough(x + bow, y, 0.008f, 0.5f, 69) * 0.45f;
            float at = Roll(id, 1, 70) * height, away = MathF.Abs(y - at); away = MathF.Min(away, height - away);
            float knot = Roll(id, 2, 70) > 0.45f ? new Vector2((across - 0.3f - 0.4f * Roll(id, 3, 70)) * boardWidth, away * 0.45f).Length() / (0.05f * _size) : 9;
            float ring = knot < 1 ? 0.13f * MathF.Sin(knot * 18) * (1 - knot) : 0, heart = Curve.Smooth(0.42f, 0.24f, knot);
            float crack = Curve.Smooth(0.90f - 0.25f * _wear, 0.97f, Rough(x, y, 0.03f, 0.75f, 71)) * MathF.Min(1, _wear * 2);
            float light = Vector3.Dot(_color, new Vector3(0.3f, 0.6f, 0.1f));
            var tone = Vector3.Lerp(_color, new Vector3(light) * new Vector3(1.02f, 1, 0.97f), Math.Clamp(_wear * (0.45f + 0.5f * Roll(id, 4, 70)) - 0.12f, 0, 0.75f));
            return new Dot(Vary(tone, 0.88f + 0.24f * Roll(id, 5, 70), 0.10f * (Roll(id, 6, 70) - 0.5f)) * (1 + 0.20f * grain + ring) * (1 - 0.55f * crack) * (1 - 0.35f * heart), 0.0025f * grain - 0.008f * crack);
        }

        public Dot Planks(float x, float y)
        {
            int count = Fit(width, 0.18f * _size);
            float u = x / width * count, unit = width / count; int i = (int)MathF.Floor(u);
            float across = u - i, side = MathF.Min(across, 1 - across) * unit, gap = (0.003f + 0.004f * Roll(Mod(i, count), 9, 70) * (0.5f + _wear)) * MathF.Sqrt(_size);
            if (side < gap) return new Dot(_joint, -0.012f);
            var wood = Board(x, y, across, Mod(i, count), unit);
            return wood with { Height = wood.Height + 0.010f * Roll(Mod(i, count), 8, 70) + 0.010f * Curve.Smooth(gap, gap + 0.018f, side) };
        }

        // No knots: they belong to a board, and this has none.
        public Dot Wood(float x, float y) => Board(x, y, 9, 1, 1) * (1 + 0.10f * Rough(x, y, 0.14f * _size, 0.5f, 73)) is var d ? d with { Height = d.Height + 0.004f * Rough(x, y, 0.14f * _size, 0.4f, 74) } : d;

        /// <summary>Wood that lies: the same boards, seen with their grain along the wall.</summary>
        private Dot Lying(float x, float y, float across, int id, float boardWidth) => new Field(height, width, m).Board(y, x, across, id, boardWidth);

        public Dot Clapboards(float x, float y)
        {
            int count = Fit(height, 0.17f * _size);
            float v = y / height * count, unit = height / count; int i = (int)MathF.Floor(v); float up = v - i;
            // Every board leans out over the one below.
            var wood = Lying(x, y, up, Mod(i, count), unit);
            float butt = Curve.Smooth(0, 0.05f, up), shade = Curve.Smooth(1, 0.80f, up);
            return new Dot(Vector3.Lerp(_joint, wood.Color, 0.25f + 0.75f * MathF.Min(butt, 0.35f + 0.65f * shade)), wood.Height + 0.022f * (1 - up) * butt);
        }

        public Dot Logs(float x, float y)
        {
            int count = Fit(height, 0.29f * _size);
            float v = y / height * count, unit = height / count; int i = (int)MathF.Floor(v);
            float across = v - i + Rough(x, y, 0.8f, 0.8f, 75) * 0.04f, seam = 0.07f;
            if (across < seam || across > 0.97f) { float lump = Rough(x, y, 0.06f, 76); return new Dot(_joint * (0.86f + 0.14f * lump), 0.004f * lump); }
            float round = (across - seam) / (0.97f - seam) * 2 - 1, body = MathF.Sqrt(MathF.Max(0, 1 - round * round));
            var wood = Lying(x, y, across, Mod(i, count), unit);
            return new Dot(wood.Color * (0.70f + 0.34f * body + 0.08f * across), wood.Height * 1.6f + (0.012f + 0.052f * body) * MathF.Min(1.5f, _size));
        }

        /// <summary>Overlapping rows with their lower ends showing.</summary>
        private Dot Lapped(float x, float y, float unitWidth, float unitHeight, float round, float ragged, float thick, bool curved)
        {
            int columns = Fit(width, unitWidth), rows = Even(height, unitHeight);
            float v = y / height * rows, fy = v - MathF.Floor(v); int row = (int)MathF.Floor(v);
            var (c, fx) = At(row);
            float bend = fx * 2 - 1, lip = 0.03f + round * (1 - MathF.Sqrt(MathF.Max(0, 1 - bend * bend))) + ragged * Roll(c, Mod(row, rows), 80);
            // Below a lower end the row underneath shows.
            if (fy < lip) { row--; fy += 1; (c, fx) = At(row); bend = fx * 2 - 1; }
            int r = Mod(row, rows);
            float random = Roll(c, r, 81), other = Roll(c, r, 82), grit = Rough(x, y, 0.03f, 83), old = Old(x, y, 86), side = MathF.Min(fx, 1 - fx);
            var tone = Vary(_color, 0.82f + 0.32f * random + 0.09f * grit, 0.13f * (other - 0.5f)) * (random > 0.94f ? 0.74f : 1);
            tone = Vector3.Lerp(tone, Vector3.Lerp(Moss, new Vector3(0.62f, 0.60f, 0.46f), 0.5f), old * 0.42f * Curve.Smooth(-0.1f, 0.4f, grit + 0.2f));
            tone = Vector3.Lerp(tone, _joint, 0.75f * Curve.Smooth(0.66f, 1.06f, fy));
            float joint = Curve.Smooth(0.012f, 0.05f, side);
            return new Dot(Vector3.Lerp(_joint, tone, 0.35f + 0.65f * joint),
                thick * (1 - fy) + (curved ? 0.012f * (1 - bend * bend) : 0) + 0.010f * (0.4f + _wear) * (other - 0.5f) * bend + 0.006f * (random - 0.5f) + 0.0015f * grit - 0.010f * (1 - joint));

            (int, float) At(int r)
            {
                float u = x / width * columns + (Mod(r, rows) & 1) * 0.5f; int c = (int)MathF.Floor(u);
                return (Mod(c, columns), u - c);
            }
        }

        public Dot Tiles(float x, float y) => Lapped(x, y, 0.23f * _size, 0.34f * _size, 0.30f, 0.05f, 0.032f, true);
        public Dot Shingles(float x, float y) => Lapped(x, y, 0.18f * _size, 0.37f * _size, 0, 0.16f, 0.030f, false) is var d ? d * (1 + 0.16f * Rough(x, y, 0.012f, 0.4f, 87)) : d;
        public Dot Slates(float x, float y) => Lapped(x, y, 0.27f * _size, 0.29f * _size, 0, 0.06f, 0.022f, false);

        public Dot Thatch(float x, float y)
        {
            int layers = Fit(height, 0.73f * _size);
            float straw = Rough(x, y, 0.016f, 0.45f, 90) * 0.55f + Rough(x, y, 0.042f, 0.8f, 91) * 0.45f, patch = Rough(x, y, 1.1f, 92);
            float layer = y / height * layers + Rough(x, y, 0.28f, 1.4f, 95) * 0.12f + Rough(x, y, 0.024f, 9, 96) * 0.06f, step = layer - MathF.Floor(layer);
            float grey = Vector3.Dot(_color, new Vector3(0.3f, 0.6f, 0.1f)), bundle = Rough(x, y, 0.14f, 0.7f, 97);
            var tone = Vector3.Lerp(_color, new Vector3(grey) * new Vector3(1, 0.97f, 0.9f), Math.Clamp(_wear * (0.6f + 0.8f * patch), 0, 0.8f));
            return new Dot(Vary(tone, 0.94f + 0.10f * bundle + 0.19f * straw + 0.08f * patch, 0.04f * bundle) * (1.06f - 0.34f * Curve.Smooth(0.62f, 1, step)), 0.040f * (1 - step) + 0.006f * straw + 0.010f * bundle);
        }

        private Dot Blades(float x, float y, float length, float tufts)
        {
            float patch = Rough(x, y, 1.2f * _size, 100), tuft = Rough(x, y, 0.16f * _size, 103), blade = Rough(x + 0.02f * MathF.Sin(y / height * MathF.Tau * Fit(height, 0.7f)), y, 0.012f, length, 106) * 0.6f + Rough(x, y, 0.028f, length * 1.6f, 107) * 0.4f;
            var tone = Vector3.Lerp(_color, _joint, Curve.Smooth(0.35f - 0.7f * _wear, 0.8f - 0.4f * _wear, patch + 0.3f * tuft) * 0.8f);
            return new Dot(Vary(tone, 0.95f + 0.20f * blade + 0.18f * tuft, 0.04f * tuft), tufts * tuft + 0.009f * blade);
        }

        public Dot Turf(float x, float y) => Blades(x, y, 0.06f, 0.022f);
        public Dot Grass(float x, float y) => Blades(x, y, 0.09f, 0.012f);

        public Dot Earth(float x, float y)
        {
            float lump = Rough(x, y, 0.45f * _size, 110), grit = Rough(x, y, 0.014f, 0.014f, 113), broad = Rough(x, y, 1.3f, 114);
            float bend = 0.05f * _size, split = Cell(x + bend * Rough(x, y, 0.12f * _size, 117), y + bend * Rough(x, y, 0.12f * _size, 123), 0.34f * _size, 0.30f * _size, 0.9f, 60).Edge;
            float crack = Curve.Smooth(0.007f, 0.002f, split) * Curve.Smooth(0.5f - _wear, 1 - _wear, Rough(x, y, 0.9f, 0.9f, 120) * 0.5f + 0.5f) * MathF.Min(1, _wear * 2);
            var (id, edge, _) = Cell(x, y, 0.11f * _size, 0.10f * _size, 0.8f);
            bool pebble = Roll(id, 1, 121) > 0.90f && edge > 0.016f * _size;
            var tone = Vary(_color, 0.98f + 0.10f * lump + 0.05f * grit + 0.06f * broad, 0.04f * broad);
            if (pebble) return new Dot(Vary(_color, 0.95f + 0.35f * Roll(id, 2, 121), -0.04f), 0.012f * lump + 0.008f * Curve.Smooth(0.016f * _size, 0.04f * _size, edge));
            return new Dot(Vector3.Lerp(tone, _joint, crack * 0.8f), 0.012f * lump + 0.0012f * grit - 0.007f * crack);
        }
    }
}

/// <summary>Turns painted colours and heights into a texture: hollows darker, edges lighter, slopes as a normal map.</summary>
internal static class Carving
{
    /// <param name="stepX">Metres per pixel.</param>
    /// <param name="paint">Gets metres from the bottom left corner.</param>
    public static Surfaces Carve(int w, int h, float stepX, float stepY, bool wrapsAcross, bool wrapsUp, Func<float, float, Dot> paint)
    {
        Image color = new(w, h), normal = new(w, h);
        var colors = new Vector3[w * h];
        var heights = new float[w * h];
        Parallel.For(0, h, y => { for (int x = 0; x < w; x++) (colors[y * w + x], heights[y * w + x]) = paint((x + 0.5f) * stepX, (h - y - 0.5f) * stepY); });
        Finish(colors, heights, w, h, stepX, stepY, wrapsAcross, wrapsUp, color, normal, 0, 0);
        return new Surfaces(color, normal);
    }

    public static void Finish(Vector3[] colors, float[] heights, int w, int h, float stepX, float stepY, bool wrapsAcross, bool wrapsUp, Image color, Image normal, int left, int top)
    {
        var around = Blur(heights, w, h, Math.Max(1, (int)(0.035f / stepX)), Math.Max(1, (int)(0.035f / stepY)), wrapsAcross, wrapsUp);
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                float raised = Math.Clamp((heights[i] - around[i]) / 0.012f, -1, 1);
                color.Set(left + x, top + y, colors[i] * (1 + raised * (raised < 0 ? 0.38f : 0.17f)));
                float across = (At(x + 1, y) - At(x - 1, y)) / (2 * stepX), up = (At(x, y - 1) - At(x, y + 1)) / (2 * stepY);
                var slope = new Vector2(across, up);
                if (slope.Length() > 1.4f) slope *= 1.4f / slope.Length(); // steeper only aliases
                normal.Set(left + x, top + y, Vector3.Normalize(new Vector3(-slope.X, -slope.Y, 1)) * 0.5f + new Vector3(0.5f));
            }
        });

        float At(int x, int y) => heights[(wrapsUp ? (y + h) % h : Math.Clamp(y, 0, h - 1)) * w + (wrapsAcross ? (x + w) % w : Math.Clamp(x, 0, w - 1))];
    }

    private static float[] Blur(float[] source, int w, int h, int radiusX, int radiusY, bool wrapsAcross, bool wrapsUp)
    {
        float[] rows = new float[source.Length], result = new float[source.Length];
        static int Place(int i, int count, bool wraps) => wraps ? ((i % count) + count) % count : Math.Clamp(i, 0, count - 1);
        Parallel.For(0, h, y =>
        {
            float sum = 0;
            for (int k = -radiusX; k <= radiusX; k++) sum += At(k);
            for (int x = 0; x < w; x++) { rows[y * w + x] = sum / (2 * radiusX + 1); sum += At(x + radiusX + 1) - At(x - radiusX); }
            float At(int x) => source[y * w + Place(x, w, wrapsAcross)];
        });
        Parallel.For(0, w, x =>
        {
            float sum = 0;
            for (int k = -radiusY; k <= radiusY; k++) sum += At(k);
            for (int y = 0; y < h; y++) { result[y * w + x] = sum / (2 * radiusY + 1); sum += At(y + radiusY + 1) - At(y - radiusY); }
            float At(int y) => rows[Place(y, h, wrapsUp) * w + x];
        });
        return result;
    }
}
