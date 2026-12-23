namespace BadVillages.Core;

/// <summary>SplitMix64. Every plot, model and prop forks its own stream, so one change does not reshuffle the rest.</summary>
public sealed class Rng(ulong seed)
{
    private ulong _state = seed;

    public ulong Next() => Mix(_state += 0x9E3779B97F4A7C15UL);
    public float Value() => (Next() >> 40) / (float)(1 << 24);
    public float Range(float min, float max) => min + (max - min) * Value();
    public float Range(float[] minMax) => Range(minMax[0], minMax[1]);
    public float Signed() => Value() * 2f - 1f;
    public bool Chance(float probability) => Value() < probability;
    public int Index(int count) => (int)(Next() % (ulong)count);

    public static ulong Key(ulong parent, int salt) => Mix(parent ^ ((ulong)(uint)salt + 1) * 0xD6E8FEB86659FD93UL);

    private static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}

public static class Noise
{
    /// <summary>Smooth value noise, -1 to 1, one feature per unit. A positive <paramref name="period"/> makes it repeat along x.</summary>
    public static float Value(float x, float y, ulong seed, int period = 0)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = Fade(x - xi), fy = Fade(y - yi);
        float top = Lerp(At(xi, yi), At(xi + 1, yi), fx), bottom = Lerp(At(xi, yi + 1), At(xi + 1, yi + 1), fx);
        return Lerp(top, bottom, fy);

        float At(int cx, int cy) => Hash(period > 0 ? ((cx % period) + period) % period : cx, cy, seed) * 2 - 1;
    }

    public static float Fbm(float x, float y, ulong seed, int octaves, float gain = 0.45f, int period = 0)
    {
        float sum = 0, amplitude = 1, total = 0;
        for (int i = 0; i < octaves; i++)
        {
            sum += Value(x, y, seed + (ulong)i, period) * amplitude;
            total += amplitude;
            amplitude *= gain;
            x *= 2; y *= 2; period *= 2;
        }
        return sum / total;
    }

    /// <summary>0 to 1 for a lattice point.</summary>
    public static float Hash(int x, int y, ulong seed)
    {
        ulong h = seed * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)x * 0xD6E8FEB86659FD93UL ^ (ulong)(uint)y * 0xA0761D6478BD642FUL;
        h = (h ^ (h >> 32)) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 29)) * 0x94D049BB133111EBUL;
        return (h >> 40) / (float)(1 << 24);
    }

    private static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);
    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
