using System.Numerics;

namespace BadVillages.Core;

/// <summary>Remembers which half-metre squares are taken, so props, gardens and trees never end up in a wall or on a path.</summary>
internal sealed class Occupancy(Terrain terrain)
{
    private const float Cell = 0.5f;
    private readonly int _side = (int)(terrain.Size / Cell);
    private readonly bool[] _taken = new bool[(int)(terrain.Size / Cell) * (int)(terrain.Size / Cell)];

    public void Take(in Obb area) { foreach (int i in Cells(area)) if (i >= 0) _taken[i] = true; }

    public void Take(Polyline path, float halfWidth)
    {
        for (float s = 0; s <= path.Length; s += Cell)
        {
            var (p, t) = path.At(s);
            Take(new Obb(p, new Vector2(halfWidth), MathF.Atan2(t.X, t.Y)));
        }
    }

    /// <summary>Takes every place that <paramref name="wanted"/> says yes to.</summary>
    public void Take(Func<Vector2, bool> wanted) => Parallel.For(0, _side, z =>
    {
        for (int x = 0; x < _side; x++) if (wanted(new Vector2(x + 0.5f, z + 0.5f) * Cell - new Vector2(terrain.Size / 2))) _taken[z * _side + x] = true;
    });

    public void Take(Polygon area, float margin)
    {
        Vector2 min = area.Points.Aggregate(Vector2.Min) - new Vector2(margin), max = area.Points.Aggregate(Vector2.Max) + new Vector2(margin);
        for (float z = min.Y; z <= max.Y; z += Cell)
            for (float x = min.X; x <= max.X; x += Cell)
                if (area.Distance(new(x, z), margin + 1) <= margin) Take(new Obb(new(x, z), new Vector2(0.01f), 0));
    }

    /// <summary>False if anything is in the way or part of the area is off the map.</summary>
    public bool Free(in Obb area)
    {
        foreach (int i in Cells(area)) if (i < 0 || _taken[i]) return false;
        return true;
    }

    private IEnumerable<int> Cells(Obb area)
    {
        foreach (var p in area.Samples(Cell * 0.7f))
        {
            int x = (int)MathF.Floor((p.X + terrain.Size / 2) / Cell), z = (int)MathF.Floor((p.Y + terrain.Size / 2) / Cell);
            yield return x < 0 || z < 0 || x >= _side || z >= _side ? -1 : z * _side + x;
        }
    }
}
