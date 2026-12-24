using System.Numerics;

namespace BadVillages.Core;

/// <summary>What a settlement is fortified with.</summary>
public enum CityWall
{
    None,
    /// <summary>Sharpened logs with a walk behind them, and watchtowers on posts.</summary>
    Palisade,
    /// <summary>Rough stones as they came out of the fields, and round towers under pointed roofs.</summary>
    Fieldstone,
    /// <summary>Squared blocks with battlements.</summary>
    Ashlar,
    /// <summary>Red bricks with a roof over the walk.</summary>
    Brick,
    /// <summary>Boxes of logs filled with earth, with a walk on top behind a breastwork, as strongholds had before there were castles.</summary>
    Timber,
}

public enum GateKind
{
    /// <summary>A gatehouse over a street.</summary>
    Street,
    /// <summary>A small gate for a track.</summary>
    Track,
    /// <summary>Grated arches over a stream. Nobody gets through.</summary>
    Water,
}

/// <param name="Area">The ground it stands on; local +Z points out of town and X runs along the wall.</param>
/// <param name="Passage">Width of the opening in the middle, along X.</param>
public sealed record WallGate(GateKind Kind, Obb Area, float Passage)
{
    public Vector2 Left => Area.ToWorld(-Area.Half.X, 0);
    public Vector2 Right => Area.ToWorld(Area.Half.X, 0);
}

/// <summary>A closed ring of walls, towers and gates.</summary>
/// <param name="Ring">The middle of the wall, once around. Walking it, the outside is on the side of local +Z.</param>
/// <param name="Runs">Straight stretches of wall between corners, towers and gates.</param>
/// <param name="Towers">Local +Z points out of town.</param>
/// <param name="Joints">Corners without a tower.</param>
public sealed record Rampart(CityWall Kind, float Height, Polygon Ring, IReadOnlyList<(Vector2 From, Vector2 To)> Runs, IReadOnlyList<WallGate> Gates, IReadOnlyList<Obb> Towers, IReadOnlyList<Vector2> Joints)
{
    public const float PanelLength = 3;
    /// <summary>How far a buttress reaches out from the wall, and half its width.</summary>
    public const float ButtressReach = 1.25f, ButtressHalf = 0.6f;

    /// <summary>The ground under the buttresses; local +Z points out of town.</summary>
    public IReadOnlyList<Obb> Buttresses { get; init; } = [];

    /// <summary>Whether it is built from something that <see cref="Atlas.Masonry"/> shows.</summary>
    public static bool OfStone(CityWall kind) => kind is CityWall.Fieldstone or CityWall.Ashlar or CityWall.Brick;

    /// <summary>Of the wall, in metres.</summary>
    public static float Thickness(CityWall kind) => kind switch { CityWall.Palisade => 0.4f, CityWall.Fieldstone => 1.2f, CityWall.Ashlar => 1.8f, CityWall.Timber => 3.2f, _ => 1.5f };
    /// <summary>From the ground to the top, in metres.</summary>
    public static float UsualHeight(CityWall kind) => kind switch { CityWall.Palisade => 3.6f, CityWall.Fieldstone => 3.6f, CityWall.Ashlar => 6, CityWall.Timber => 4.8f, _ => 5.4f };
    /// <summary>Half the width of a tower.</summary>
    public static float TowerHalf(CityWall kind) => kind switch { CityWall.Palisade => 1.5f, CityWall.Fieldstone => 2.3f, CityWall.Ashlar => 2.6f, CityWall.Timber => 1.9f, _ => 2.3f };
    /// <summary>How far towers stand out in front of the wall.</summary>
    public static float TowerOut(CityWall kind) => kind switch { CityWall.Palisade => -1.3f, CityWall.Timber => 0.15f, _ => 0.7f };

    /// <summary>What stands on each side of a gate's opening.</summary>
    public static float Jamb(CityWall kind, GateKind gate) => (gate, kind) switch
    {
        (GateKind.Water, _) => 1.1f,
        (GateKind.Track, CityWall.Palisade) => 0.5f, (GateKind.Track, CityWall.Timber) => 1.8f, (GateKind.Track, _) => 1.2f,
        (_, CityWall.Palisade) => 1.5f, (_, CityWall.Fieldstone) => 3.2f, (_, CityWall.Ashlar) => 3, (_, CityWall.Timber) => 2.5f, _ => 1.7f,
    };

    /// <summary>Half of a gate from front to back.</summary>
    public static float GateDepth(CityWall kind, GateKind gate) => gate != GateKind.Street ? Thickness(kind) / 2 + 0.2f : kind switch { CityWall.Palisade => 1.4f, CityWall.Fieldstone => 1.6f, CityWall.Timber => 2.3f, _ => 2.2f };

    /// <summary>The solid parts, for collision and for keeping things clear of it.</summary>
    public IEnumerable<Obb> Solids()
    {
        float half = Thickness(Kind) / 2;
        foreach (var (from, to) in Runs) yield return Box(from, to, half);
        foreach (var tower in Towers) yield return tower;
        foreach (var buttress in Buttresses) yield return buttress;
        foreach (var gate in Gates)
        {
            if (gate.Kind == GateKind.Water) { yield return gate.Area; continue; }
            float jamb = gate.Area.Half.X - gate.Passage / 2;
            foreach (int s in (int[])[1, -1]) yield return new Obb(gate.Area.ToWorld(s * (gate.Passage + jamb) / 2, 0), new Vector2(jamb / 2, gate.Area.Half.Y), gate.Area.Yaw);
        }
    }

    /// <summary>As a line to draw on. Its corners, without the ones that only gates need.</summary>
    public SketchShape ToShape()
    {
        var corners = Ring.Points.ToList();
        for (int i = corners.Count - 1; i >= 0 && corners.Count > 4; i--)
        {
            Vector2 before = corners[(i + corners.Count - 1) % corners.Count], after = corners[(i + 1) % corners.Count];
            if (new Polyline([before, after]).Closest(corners[i]).Distance < 0.5f) corners.RemoveAt(i);
        }
        return new SketchShape(SketchKind.Wall, corners);
    }

    public static Obb Box(Vector2 from, Vector2 to, float half)
    {
        var d = to - from;
        return new Obb((from + to) / 2, new Vector2(d.Length() / 2, half), MathF.Atan2(-d.Y, d.X));
    }
}
