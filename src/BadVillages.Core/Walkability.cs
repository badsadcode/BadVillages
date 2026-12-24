using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// Floods the finished village from the street and reports which doors a villager can reach. It knows only what stands
/// where, not how the planner put it there, so it is a check on the planner and a starting point for navigation data.
/// </summary>
public sealed class Walkability
{
    private const float Cell = 0.35f;
    private readonly VillagePlan _plan;
    private readonly int _side;
    private readonly bool[] _reached;

    public Walkability(VillagePlan plan)
    {
        _plan = plan;
        var t = plan.Terrain;
        _side = (int)(t.Size / Cell);
        _reached = new bool[_side * _side];
        var blocked = new bool[_side * _side];
        foreach (var b in plan.Buildings) { foreach (var part in b.Blocks()) Block(part); Block(b.ApproachArea); }
        foreach (var o in plan.Obstacles) Block(o);
        if (plan.Rampart is { } rampart) foreach (var o in rampart.Solids()) Block(o);
        foreach (var f in plan.Fences.Where(f => !f.Gap))
        {
            var d = f.To - f.From;
            Block(new Obb((f.From + f.To) / 2, new Vector2(d.Length() / 2, 0.08f), MathF.Atan2(-d.Y, d.X)));
        }

        if (plan.Ponds.Count + plan.Watercourses.Count > 0 || plan.Sea is not null)
            Parallel.For(0, _side, z => { for (int i = z * _side; i < (z + 1) * _side; i++) blocked[i] |= plan.IsWet(Point(i)) && plan.DeckAt(Point(i)) is null; });

        var queue = new Queue<int>();
        foreach (var p in plan.Streets.Concat(plan.Tracks).SelectMany(r => r.Points))
            if (t.Inside(p, 1) && Index(p) is var i && !blocked[i] && !_reached[i]) { _reached[i] = true; queue.Enqueue(i); }
        while (queue.TryDequeue(out int i))
        {
            var p = Point(i);
            float h = Height(p);
            // Four neighbours only: a diagonal step could slip between two fence cells.
            foreach (var (dx, dz) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                int x = i % _side + dx, z = i / _side + dz;
                if (x < 0 || z < 0 || x >= _side || z >= _side) continue;
                int j = z * _side + x;
                if (_reached[j] || blocked[j] || MathF.Abs(Height(Point(j)) - h) / Cell > 1) continue;
                _reached[j] = true;
                queue.Enqueue(j);
            }
        }

        float Height(Vector2 p) => plan.DeckAt(p) ?? t.HeightAt(p);

        void Block(in Obb area)
        {
            var grown = area.Grow(0.2f); // half a villager
            float r = grown.Radius;
            int x0 = Math.Max(0, (int)((grown.Center.X - r + t.Size / 2) / Cell)), x1 = Math.Min(_side - 1, (int)((grown.Center.X + r + t.Size / 2) / Cell));
            int z0 = Math.Max(0, (int)((grown.Center.Y - r + t.Size / 2) / Cell)), z1 = Math.Min(_side - 1, (int)((grown.Center.Y + r + t.Size / 2) / Cell));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (grown.Contains(Point(z * _side + x))) blocked[z * _side + x] = true;
        }
    }

    /// <summary>Whether someone from the street can stand right where the steps of this building end.</summary>
    public bool CanReach(PlacedBuilding building)
    {
        return CanReach(building.Footprint.ToWorld(building.Plan.DoorX, building.Plan.DoorZ + building.ApproachLength + 0.45f));
    }

    public bool CanReach(Vector2 end)
    {
        foreach (var p in new Obb(end, new Vector2(Cell), 0).Samples(Cell)) if (_plan.Terrain.Inside(p, 0.5f) && _reached[Index(p)]) return true;
        return false;
    }

    private Vector2 Point(int i) => new((i % _side + 0.5f) * Cell - _plan.Terrain.Size / 2, (i / _side + 0.5f) * Cell - _plan.Terrain.Size / 2);
    private int Index(Vector2 p) => Math.Clamp((int)((p.Y + _plan.Terrain.Size / 2) / Cell), 0, _side - 1) * _side + Math.Clamp((int)((p.X + _plan.Terrain.Size / 2) / Cell), 0, _side - 1);
}
