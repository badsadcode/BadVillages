using System.Numerics;

namespace BadVillages.Core;

/// <summary>A stream. Its line runs downhill, from the first point to the last, and may reach past the land's border.</summary>
public sealed class Watercourse
{
    private const int Run = 8;
    private readonly List<(Polyline Line, float From, Vector2 Min, Vector2 Max)> _runs = [];

    public Polyline Line { get; }
    public float Width { get; }
    /// <summary>World height of the water at every point of the line.</summary>
    public float[] Levels { get; internal set; }

    public Watercourse(Polyline line, float[] levels, float width)
    {
        (Line, Levels, Width) = (line, levels, width);
        float along = 0;
        for (int i = 0; i < line.Points.Length - 1; i += Run)
        {
            var run = new Polyline(line.Points[i..Math.Min(i + Run + 1, line.Points.Length)]);
            _runs.Add((run, along, run.Points.Aggregate(Vector2.Min), run.Points.Aggregate(Vector2.Max)));
            along += run.Length;
        }
    }

    /// <summary>Distance to the middle of the stream and how far along it that is. Skips runs that are too far away to matter.</summary>
    public (float Distance, float Along) Closest(Vector2 p)
    {
        (float Distance, float Along) best = (float.MaxValue, 0);
        foreach (var (line, from, min, max) in _runs)
        {
            if (Vector2.Max(Vector2.Max(min - p, p - max), Vector2.Zero).Length() >= best.Distance) continue;
            var (distance, along) = line.Closest(p);
            if (distance < best.Distance) best = (distance, from + along);
        }
        return best;
    }

    /// <summary>Metres to the water's edge, negative in the stream.</summary>
    public float Distance(Vector2 p) => Closest(p).Distance - Width / 2;

    public float LevelAt(float along)
    {
        // The points are evenly spaced.
        float at = Math.Clamp(along / Line.Length, 0, 1) * (Levels.Length - 1);
        int i = Math.Min((int)at, Levels.Length - 2);
        return Levels[i] + (Levels[i + 1] - Levels[i]) * (at - i);
    }

    public float LevelNear(Vector2 p) => LevelAt(Closest(p).Along);

    /// <summary>Whether a rectangle comes closer to the water than <paramref name="margin"/> metres.</summary>
    public bool Touches(in Obb area, float margin)
    {
        foreach (var p in Line.Points) if (area.Distance(p) < Width / 2 + margin) return true;
        return false;
    }
}

/// <param name="Area">The deck; the road runs along local Z.</param>
/// <param name="Deck">World height of the road on it.</param>
public sealed record Bridge(Obb Area, float Deck, BridgeKind Kind)
{
    /// <summary>Index into the catalog, once the ground under it is final.</summary>
    public int Model { get; init; } = -1;
    /// <summary>Where people walk, between the railings.</summary>
    public Obb Way => Area with { Half = Area.Half - new Vector2(0.4f, 0) };
}
