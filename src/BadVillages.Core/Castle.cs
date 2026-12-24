using System.Numerics;

namespace BadVillages.Core;

/// <summary>A stronghold with walls of its own on raised ground, apart from the houses below.</summary>
/// <param name="Area">Up to the middle of its walls.</param>
/// <param name="Level">World height of the courtyard.</param>
/// <param name="Reach">How far its slopes run out from the walls, in metres.</param>
public sealed record Castle(Polygon Area, float Level, float Reach)
{
    /// <summary>Null if nothing of it could be built.</summary>
    public Rampart? Wall { get; init; }

    /// <summary>The usual width of the slopes around a hill of this height.</summary>
    public static float SlopeOf(float hill) => hill * 2.6f + 6;

    /// <summary>Where nobody else builds. An attacker should not find cover close to the walls.</summary>
    public float Clear => 5 + Reach * 0.45f;
}
