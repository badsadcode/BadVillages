using System.Numerics;

namespace BadVillages.Core;

/// <summary>How far gone a building is. Few stages, because each one of a building is a model of its own.</summary>
public enum Decay
{
    None,
    /// <summary>Doors and shutters are gone and the roof has holes, but the walls stand.</summary>
    Worn,
    /// <summary>Most of the roof has come down and taken a part of the walls with it.</summary>
    Broken,
    /// <summary>Low walls, a corner that still stands, and grass on the floor.</summary>
    Ruined,
}

/// <summary>Which part of a place falls into ruin.</summary>
public enum RuinPlace
{
    Everywhere,
    /// <summary>The castle with everything in it, above a village where people still live.</summary>
    Castle,
    /// <summary>Everything but the castle.</summary>
    Village,
}

/// <summary>How high the walls of one ruin still stand, for every place on its ground. Walls that meet agree at the corner.</summary>
internal sealed class Collapse
{
    public Decay Stage { get; }
    public ulong Seed { get; }
    private readonly float _height, _reach;
    private readonly Vector2 _bite, _corner;

    /// <param name="half">Half the size of the ground plan, whose middle is the origin.</param>
    public Collapse(Decay stage, ulong seed, Vector2 half, float height)
    {
        (Stage, Seed, _height) = (stage, seed, height);
        var rng = new Rng(Rng.Key(seed, 8100));
        // One part has fallen, and what is furthest from it still stands.
        float x = rng.Chance(0.5f) ? 1 : -1, z = rng.Chance(0.5f) ? 1 : -1;
        _corner = new Vector2(x, z) * half;
        _bite = new Vector2(-x * half.X * rng.Range(0.35f, 1), -z * half.Y);
        _reach = MathF.Max(half.X, half.Y) * rng.Range(0.85f, 1.15f);
    }

    /// <summary>Metres above the floor; infinite where nothing has fallen.</summary>
    public float At(Vector2 p)
    {
        if (Stage <= Decay.Worn) return float.PositiveInfinity;
        float rough = Noise.Fbm(p.X * 0.42f + 7, p.Y * 0.42f - 3, Seed, 2);
        if (Stage == Decay.Broken)
        {
            float share = Vector2.Distance(p, _bite) / _reach;
            return share >= 1 ? _height * (1.25f + 0.35f * rough) : MathF.Max(0.5f, _height * (0.22f + 0.9f * share * share + 0.22f * rough));
        }
        float low = _height * (0.24f + 0.3f * rough), stands = _height * (1.15f - Vector2.Distance(p, _corner) / 3.4f + 0.2f * rough);
        return MathF.Max(0.3f, MathF.Max(low, stands));
    }

    public bool Holds(Vector2 p, float height) => At(p) >= height - 0.02f;
}
