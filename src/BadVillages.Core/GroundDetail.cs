using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// Three small tiles that repeat over the ground picture and carry what it is too coarse for: blades of grass, and earth
/// with pebbles, and cobbles. Red is light and shade, on average exactly half, so twice red times the picture keeps its colours.
/// Green and blue are the slope, like the red and green of a normal map.
/// </summary>
public static class GroundDetail
{
    /// <summary>Metres one tile covers.</summary>
    public const float TileSize = 3;
    private const int Side = 1024;

    private static readonly Lazy<Image> GrassTile = new(PaintGrass), EarthTile = new(PaintEarth), PavingTile = new(PaintPaving);
    public static Image Grass => GrassTile.Value;
    public static Image Earth => EarthTile.Value;
    public static Image Paving => PavingTile.Value;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Image>> Own = new();

    /// <summary>The tile for grass, earth or paving, made from somebody's own material if there is one.</summary>
    public static Image For(Surface surface, Materials? materials)
    {
        if (materials?.Usable(surface) is not { } material) return surface switch { Surface.Grass => Grass, Surface.Earth => Earth, _ => Paving };
        if (Own.Count >= 8) Own.Clear();
        return Own.GetOrAdd(materials.Key(surface), _ => new Lazy<Image>(() =>
        {
            var paint = Patterns.Painter(material, TileSize, TileSize, TileSize / Side, true);
            float[] light = new float[Side * Side], height = new float[Side * Side];
            Parallel.For(0, Side, y =>
            {
                for (int x = 0; x < Side; x++)
                {
                    var d = paint((x + 0.5f) / Side * TileSize, (Side - y - 0.5f) / Side * TileSize);
                    (light[y * Side + x], height[y * Side + x]) = (Vector3.Dot(d.Color, new Vector3(0.3f, 0.6f, 0.1f)), d.Height);
                }
            });
            return Finish(light, height, 1);
        })).Value;
    }

    private static Image PaintGrass()
    {
        var height = new float[Side * Side];
        var light = new float[Side * Side];
        for (int i = 0; i < light.Length; i++) light[i] = 0.42f + 0.06f * Noise.Value(i % Side / 9f, i / Side / 9f, 60);
        var rng = new Rng(61);
        const int blades = 30000;
        for (int k = 0; k < blades; k++)
        {
            // Later blades lie on top of earlier ones, and catch more light. They lean together in tufts.
            float x = rng.Value() * Side, y = rng.Value() * Side, top = k / (float)blades;
            float lean = MathF.Tau * (0.5f + 0.5f * Tiling(x, y, 5, 62)) * 1.5f + rng.Signed() * 1.1f, curl = rng.Signed() * 0.035f, length = rng.Range(14, 44), width = rng.Range(1.2f, 2.4f), tone = rng.Signed();
            for (float s = 0; s < length; s += 0.7f)
            {
                float share = s / length, half = width * (1 - share * share);
                x += MathF.Cos(lean) * 0.7f; y += MathF.Sin(lean) * 0.7f; lean += curl * 0.7f;
                for (float w = -half; w <= half; w += 0.7f)
                {
                    int i = Index((int)MathF.Floor(x - MathF.Sin(lean) * w), (int)MathF.Floor(y + MathF.Cos(lean) * w));
                    light[i] = 0.40f + 0.16f * top + 0.13f * share + 0.07f * tone + 0.04f * w / width;
                    height[i] = 0.030f * top + 0.012f * share + 0.004f * (1 - MathF.Abs(w) / width);
                }
            }
        }
        return Finish(light, height, 0.5f);
    }

    private static Image PaintEarth()
    {
        var height = new float[Side * Side];
        var light = new float[Side * Side];
        Parallel.For(0, Side, y =>
        {
            for (int x = 0; x < Side; x++)
            {
                float lump = Tiling(x, y, 7, 63) * 0.5f + Tiling(x, y, 19, 64) * 0.3f + Tiling(x, y, 53, 65) * 0.2f, grit = Tiling(x, y, 240, 66);
                float crack = Curve.Smooth(0.05f, 0.012f, MathF.Abs(Tiling(x, y, 9, 67) + 0.3f * Tiling(x, y, 31, 68))) * Curve.Smooth(0.1f, 0.5f, Tiling(x, y, 4, 69));
                light[y * Side + x] = 0.5f + 0.12f * lump + 0.05f * grit - 0.16f * crack;
                height[y * Side + x] = 0.022f * lump + 0.0012f * grit - 0.008f * crack;
            }
        });
        var rng = new Rng(70);
        for (int k = 0; k < 1500; k++)
        {
            // Many small pebbles, few large ones.
            float size = 2.2f + 13 * MathF.Pow(rng.Value(), 5), x = rng.Value() * Side, y = rng.Value() * Side, turn = rng.Range(0, MathF.PI), flat = rng.Range(0.6f, 1), tone = rng.Signed();
            float ground = height[Index((int)x, (int)y)];
            int reach = (int)size + 3;
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    float a = dx * MathF.Cos(turn) + dy * MathF.Sin(turn), b = (-dx * MathF.Sin(turn) + dy * MathF.Cos(turn)) / flat, d = MathF.Sqrt(a * a + b * b) / size;
                    int i = Index((int)x + dx, (int)y + dy);
                    if (d < 1)
                    {
                        float dome = MathF.Sqrt(1 - d * d);
                        light[i] = 0.50f + 0.12f * tone + 0.12f * dome;
                        height[i] = ground + dome * size * 0.0014f;
                    }
                    else if (d < 1.3f) light[i] *= 0.80f; // settled into the earth
                }
        }
        return Finish(light, height, 0.6f);
    }

    /// <summary>Rounded stones in wavering rows, with sand between them.</summary>
    private static Image PaintPaving()
    {
        const int rows = 18, across = 16;
        var height = new float[Side * Side];
        var light = new float[Side * Side];
        // Every row has its own stones, each a little off its place. Points wrap around, so the tile repeats.
        (float X, float Y, float Rx, float Ry, float Tone) Stone(int c, int r)
        {
            int cw = (c % across + across) % across, rw = (r % rows + rows) % rows;
            float Roll(int k) => Noise.Hash(cw, rw, (ulong)(80 + k));
            return (c + 0.5f + r % 2 * 0.5f + (Roll(0) - 0.5f) * 0.3f, r + 0.5f + (Roll(1) - 0.5f) * 0.22f, 0.40f + 0.11f * Roll(2), 0.41f + 0.08f * Roll(3), Roll(4) - 0.5f);
        }
        Parallel.For(0, Side, y =>
        {
            for (int x = 0; x < Side; x++)
            {
                float u = (x + 0.5f) / Side * across, v = (y + 0.5f) / Side * rows, best = -1, tone = 0;
                for (int r = (int)v - 1; r <= (int)v + 1; r++)
                    for (int c = (int)u - 2; c <= (int)u + 2; c++)
                    {
                        // Rows past the edge are the first ones again, shift included.
                        var s = Stone(c, r + rows);
                        float dx = MathF.Abs(u - s.X) / s.Rx, dy = MathF.Abs(v - (s.Y - rows)) / s.Ry, d = MathF.Pow(MathF.Pow(dx, 3) + MathF.Pow(dy, 3), 1 / 3f);
                        if (1 - d > best) (best, tone) = (1 - d, s.Tone);
                    }
                float grit = Tiling(x, y, 200, 90), dent = Tiling(x, y, 40, 91), top = Curve.Smooth(0, 0.34f, best);
                light[y * Side + x] = top <= 0 ? 0.30f + 0.05f * grit : 0.34f + 0.20f * top + 0.13f * tone + 0.025f * dent + 0.02f * grit;
                height[y * Side + x] = 0.018f * top + 0.0016f * dent + 0.0005f * grit;
            }
        });
        return Finish(light, height, 0.8f);
    }

    private static Image Finish(float[] light, float[] height, float relief)
    {
        float mean = light.Average();
        const float step = TileSize / Side;
        var image = new Image(Side, Side);
        Parallel.For(0, Side, y =>
        {
            for (int x = 0; x < Side; x++)
            {
                var slope = new Vector2(height[Index(x + 1, y)] - height[Index(x - 1, y)], height[Index(x, y - 1)] - height[Index(x, y + 1)]) / (2 * step) * relief;
                var n = Vector3.Normalize(new Vector3(-slope.X, -slope.Y, 1));
                image.Set(x, y, new Vector3(light[y * Side + x] / mean * 0.5f, n.X * 0.5f + 0.5f, n.Y * 0.5f + 0.5f));
            }
        });
        return image;
    }

    private static int Index(int x, int y) => (y & (Side - 1)) * Side + (x & (Side - 1));

    /// <summary>Noise that repeats with the tile both ways: along x by its period, along y by fading into its own start.</summary>
    private static float Tiling(float x, float y, int features, ulong seed)
    {
        float u = x / Side * features, v = y / Side * features, blend = Curve.Smooth(0.75f, 1, y / Side);
        float value = Noise.Value(u, v, seed, features);
        return blend <= 0 ? value : value + (Noise.Value(u, v - features, seed, features) - value) * blend;
    }
}
