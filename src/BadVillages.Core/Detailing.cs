using System.Numerics;

namespace BadVillages.Core;

/// <summary>How buildings are modelled.</summary>
public enum HouseDetail
{
    /// <summary>Smooth roofs and walls; beams and straw are mostly in the texture. The fewest triangles.</summary>
    Flat,
    /// <summary>The same buildings with real beams, layered roofs, logs and stones up close. From further away they are the flat ones.</summary>
    Detailed,
    /// <summary>Detailed, and with the proportions of a picture book, which every style has its own of: see <see cref="Storybook"/>.</summary>
    Storybook,
    /// <summary>The storybook after a few beers: its proportions go further, and whole buildings lean, twist and bulge. See <see cref="Warp"/>.</summary>
    Wonky,
}

/// <summary>What the detailed meshers need to know about a building. Only the closest level of detail has it.</summary>
/// <param name="Rich">The rich look paints other rows on some roofs than the simple one.</param>
public sealed record Detailing(bool Storybook, IReadOnlyList<RoofKind> Roofs, bool Rich)
{
    public RoofKind KindOf(Strip roof) => roof == Atlas.Roof1 ? Roofs[1] : Roofs[0];
}

/// <summary>How far a style goes when its houses are drawn for a picture book. Lengths are metres.</summary>
public sealed record Storybook
{
    /// <summary>Times the usual angle of the roof.</summary>
    public float Pitch { get; init; } = 1.12f;
    /// <summary>How far the eaves curl up.</summary>
    public float Flare { get; init; } = 0.16f;
    /// <summary>How much further the roof sticks out at the ridge than at the eaves.</summary>
    public float Prow { get; init; } = 0.25f;
    /// <summary>How far walls lean out at the top.</summary>
    public float Lean { get; init; } = 0.12f;
    public float Overhang { get; init; } = 0.15f;
    /// <summary>Times the usual thickness of the roof.</summary>
    public float Thickness { get; init; } = 1.4f;
    /// <summary>Added to how far the ridge hangs down; below 0 it rises in the middle.</summary>
    public float Sag { get; init; } = 0.3f;

    public HallStyle Bend(HallStyle s, float how = 1) => s with
    {
        Pitch = [.. s.Pitch.Select(p => MathF.Min(p * (1 + (Pitch - 1) * how), 60))], Flare = s.Flare + Flare * how, Prow = Prow * how, Lean = Lean * how,
        Overhang = s.Overhang + Overhang * how, GableOverhang = MathF.Max(s.GableOverhang, 0.25f) + Overhang * how, RoofThickness = MathF.Max(s.RoofThickness * Thickness, 0.22f), Sag = [.. s.Sag.Select(v => v + Sag * how)],
        ChimneyTop = how > 1 ? 1.8f : null,
    };
}
