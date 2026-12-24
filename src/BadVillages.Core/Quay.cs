using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// A stone edge between land and water, straight from corner to corner, with level ground behind it. It is part of the
/// coast: <see cref="Sea.From"/> leads the coast along it, so everything else sees nothing but a very straight shore.
/// </summary>
public sealed class Quay
{
    /// <summary>How deep the masonry reaches inland, how far the level ground goes, and how high both stand above the water.</summary>
    public const float Width = 3.6f, Apron = 10, Height = 1.15f;
    public const float PieceLength = 4, CornerRadius = 2.7f, CornerBack = 1.7f, MoleWidth = 4.6f;
    /// <summary>The ground ends somewhere inside the masonry, out of sight.</summary>
    internal const float Face = Width / 2;

    private readonly Vector2[] _corners;
    private readonly float[] _along;

    /// <summary>The upper edge on the side of the water.</summary>
    public Polyline Edge { get; }
    /// <summary>From corner to corner, with local +Z towards the water.</summary>
    public IReadOnlyList<Obb> Runs { get; }
    /// <summary>World height of the stones, once the land is shaped.</summary>
    public float Top { get; internal set; }
    /// <summary>The single blocks. A stream that comes through leaves a gap.</summary>
    public IReadOnlyList<Obb> Pieces { get; internal set; } = [];
    /// <summary>Middles of the round platforms that cover the corners.</summary>
    public IReadOnlyList<Vector2> Corners { get; }
    public Mole? Mole { get; internal set; }
    public float Length => Edge.Length;

    /// <param name="corners">The line somebody drew.</param>
    internal Quay(IReadOnlyList<Vector2> corners, Sea sea)
    {
        _corners = [.. corners];
        Edge = new Polyline(_corners);
        _along = new float[_corners.Length];
        for (int i = 1; i < _corners.Length; i++) _along[i] = _along[i - 1] + Vector2.Distance(_corners[i - 1], _corners[i]);
        // The water is on the same side all along.
        float side = 0;
        for (float s = 1; s < Edge.Length; s += 2) if (Edge.At(s) is var (p, t) && new Vector2(-t.Y, t.X) * 2.5f is var out_) side += sea.Distance(p - out_) - sea.Distance(p + out_);
        int sign = side > 0 ? 1 : -1;
        Vector2 Out(int i) => Vector2.Normalize(_corners[i + 1] - _corners[i]) is var d ? new Vector2(-d.Y, d.X) * sign : default;
        Runs = [.. Enumerable.Range(0, _corners.Length - 1).Select(i => Out(i) is var o ? new Obb((_corners[i] + _corners[i + 1]) / 2 - o * Width / 2, new Vector2(Vector2.Distance(_corners[i], _corners[i + 1]) / 2, Width / 2), MathF.Atan2(o.X, o.Y)) : default)];
        Corners = [.. Enumerable.Range(1, _corners.Length - 2).Select(i => _corners[i] - Vector2.Normalize(Out(i - 1) + Out(i)) * CornerBack)];
        Pieces = [.. Cut()];
    }

    /// <summary>Metres to the edge, how far past one of its ends this is, and how far from the closer end it still is.</summary>
    public (float Distance, float Beyond, float Inset) Near(Vector2 p)
    {
        var (distance, along) = Edge.Closest(p);
        int last = _corners.Length - 1;
        float before = Vector2.Dot(p - _corners[0], Vector2.Normalize(_corners[0] - _corners[1])), after = Vector2.Dot(p - _corners[last], Vector2.Normalize(_corners[last] - _corners[last - 1]));
        float beyond = along <= 0 ? before : along >= Length ? after : 0;
        return (distance, MathF.Max(0, beyond), MathF.Min(along, Length - along));
    }

    public float Distance(Vector2 p) => Edge.Closest(p).Distance;

    /// <summary>Whether somebody at this spot would stand on the masonry.</summary>
    public bool Holds(Vector2 p)
    {
        foreach (var piece in Pieces) if (piece.Contains(p)) return true;
        foreach (var corner in Corners) if (Vector2.Distance(corner, p) < CornerRadius) return true;
        return Mole?.Holds(p) == true;
    }

    /// <summary>The run at some distance along the edge, and how far that is from its closer end.</summary>
    public (Obb Run, float Room) RunAt(float along)
    {
        int i = Math.Clamp(Array.FindIndex(_along, 1, a => a >= along), 1, _along.Length - 1);
        return (Runs[i - 1], MathF.Min(along - _along[i - 1], _along[i] - along));
    }

    private IEnumerable<Obb> Cut()
    {
        foreach (var run in Runs)
        {
            int n = Math.Max(1, (int)MathF.Round(run.Half.X * 2 / PieceLength));
            for (int i = 0; i < n; i++) yield return run with { Center = run.ToWorld(run.Half.X * ((2f * i + 1) / n - 1), 0), Half = new Vector2(run.Half.X / n, run.Half.Y) };
        }
    }
}

/// <summary>A stone arm that keeps the waves out, with a round head for the lighthouse. Local +Z leads away from the land.</summary>
/// <param name="Shelter">Which side the harbour is on: 1 for local +X. The other side has a parapet.</param>
public sealed record Mole(Obb Area, Vector2 Head, int Shelter)
{
    public const float HeadRadius = 5;
    public bool Holds(Vector2 p) => Area.Contains(p) || Vector2.Distance(p, Head) < HeadRadius;
}
