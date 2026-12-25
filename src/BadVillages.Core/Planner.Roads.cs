using System.Numerics;

namespace BadVillages.Core;

/// <summary>Roads, greens and ponds: everything that comes from the sketch.</summary>
public sealed partial class Planner
{
    private const float PondDepth = 1.3f;

    /// <summary>The sketch to build from, and its roads as smooth lines.</summary>
    private (Sketch Sketch, List<Polyline> Streets) ReadSketch()
    {
        if (_recipe.Shape == VillageShape.Street)
        {
            var street = LayStreet();
            return Finished(new Sketch([Sketcher.Trace(street)]), [street]);
        }
        var sketch = (_recipe.Shape == VillageShape.Drawn ? _recipe.Sketch ?? Sketch.Empty : new Sketcher(_recipe, _terrain, Stream(210)).Draw()).Fit(_recipe.Size);
        List<Polyline> streets = [.. sketch.Of(SketchKind.Road).Select(s => s.ToLine())];
        return Finished(sketch, streets);
    }

    /// <summary>With the sea and the stream the recipe asks for, and roads that end where the water begins.</summary>
    private (Sketch Sketch, List<Polyline> Streets) Finished(Sketch sketch, List<Polyline> streets)
    {
        bool drawn = _recipe.Shape == VillageShape.Drawn;
        // A fortress takes too much of the land to share it with a sea, and has water of its own.
        bool fortress = _recipe.Shape == VillageShape.Fortress;
        if (_recipe.Sea && !drawn && !fortress && streets.Count > 0 && sketch.Coast is null) sketch = sketch.With(new Sketcher(_recipe, _terrain, Stream(230)).Coast(sketch, streets)).Fit(_recipe.Size);
        FindSea(sketch);
        if (_sea is not null) streets = [.. streets.SelectMany(OnLand)];
        streets = JoinCastle(sketch, streets);
        if (sketch.Of(SketchKind.Rows).Any()) streets = LayQuarters(sketch, streets);
        if (_recipe.Stream && !drawn && !fortress && streets.Count > 0) sketch = sketch.With(new Sketcher(_recipe, _terrain, Stream(220)).Stream(sketch, streets, _sea)).Fit(_recipe.Size);
        return (sketch, streets);
    }

    /// <summary>One street across the land, around the hills.</summary>
    private Polyline LayStreet()
    {
        var rng = Stream(200);
        float angle = rng.Range(-0.6f, 0.6f) + (rng.Chance(0.5f) ? MathF.PI / 2 : 0), half = _recipe.Size / 2;
        var along = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var across = new Vector2(-along.Y, along.X);
        float reach = half / MathF.Max(MathF.Abs(along.X), MathF.Abs(along.Y));
        float Bend(float share) => rng.Signed() * _recipe.StreetBend * half * share;
        Vector2 Inside(Vector2 p) => Vector2.Clamp(p, new Vector2(-half), new Vector2(half));
        Vector2 start = Inside(-along * reach + across * Bend(0.3f)), end = Inside(along * reach + across * Bend(0.3f));
        var middle = across * Bend(0.45f);
        float border = half * 0.25f;
        float Penalty(Vector2 p) => 2.5f * Curve.Smooth(border, 0, half - MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y))) * Curve.Smooth(10, 40, MathF.Min(Vector2.Distance(p, start), Vector2.Distance(p, end)));
        // A straight street ignores the hills; a bent one looks for the easy way around them.
        float aversion = 160 * _recipe.StreetBend;
        var route = PathFinder.Route(_terrain, start, middle, 4, aversion, Penalty)!;
        route.AddRange(PathFinder.Route(_terrain, middle, end, 4, aversion, Penalty)!.Skip(1));
        return PathFinder.Soften(route, 22, 2);
    }

    private void GradeRoads()
    {
        var done = new List<(Polyline Road, float Width)>();
        // The ground of a quarter is level already.
        foreach (var street in _plan.Streets.Where(s => !_inner.Contains(s))) Grade(street, _recipe.StreetWidth);
        foreach (var track in _plan.Tracks) Grade(track, _plan.LaneWidth);

        void Grade(Polyline road, float width)
        {
            GradeRoad(road, width, done);
            done.Add((road, width));
        }
    }

    /// <summary>Flattens the ground across a road and evens it out along it, leaving the surface of <paramref name="others"/> alone.</summary>
    private void GradeRoad(Polyline road, float width, IReadOnlyList<(Polyline Road, float Width)> others)
    {
        int n = road.IsLoop ? Math.Max(4, (int)(road.Length / 2)) : (int)(road.Length / 2) + 1;
        float step = road.IsLoop ? road.Length / n : 2;
        var raw = Enumerable.Range(0, n + 1).Select(i => _terrain.HeightAt(road.At(i * step).Position)).ToArray();
        var even = new float[raw.Length];
        for (int i = 0; i < raw.Length; i++)
        {
            float sum = 0, weights = 0;
            for (int k = -8; k <= 8; k++)
            {
                float w = MathF.Exp(-k * k / 24f);
                sum += w * raw[road.IsLoop ? ((i + k) % n + n) % n : Math.Clamp(i + k, 0, raw.Length - 1)];
                weights += w;
            }
            even[i] = sum / weights;
            // Where roads meet, the newer one comes in at the height of the older.
            if (others.Count > 0) even[i] = raw[i] + (even[i] - raw[i]) * Curve.Smooth(1, 14, Outside(road.At(i * step).Position));
        }
        float core = width / 2 + 0.6f, fade = 7;
        _terrain.Edit((p, h) =>
        {
            var (distance, along) = road.Closest(p);
            if (distance > core + fade) return h;
            float at = along / step; int i = Math.Min((int)at, even.Length - 2);
            float target = even[i] + (even[i + 1] - even[i]) * (at - i);
            float weight = Curve.Smooth(core + fade, core, distance);
            if (others.Count > 0) weight *= Curve.Smooth(0.6f, 3, Outside(p));
            if (_channelsCut && (_plan.Watercourses.Count > 0 || _plan.Sketch.Wall is not null)) weight *= Curve.Smooth(1, 3.5f, _plan.ToWater(p));
            // A bank beside the road, not a dam out into the water.
            if (_sea is not null) weight *= Curve.Smooth(-3, 2, _sea.Distance(p));
            return h + (target - h) * weight;
        });

        float Outside(Vector2 p) => others.Min(o => o.Road.Closest(p).Distance - o.Width / 2);
    }

    /// <summary>Metres to the edge of the nearest road or track.</summary>
    private float ToRoad(Vector2 p)
    {
        float best = 1000;
        foreach (var s in _plan.Streets) best = MathF.Min(best, s.Closest(p).Distance - _recipe.StreetWidth / 2);
        foreach (var t in _plan.Tracks) best = MathF.Min(best, t.Closest(p).Distance - _plan.LaneWidth / 2);
        return best;
    }

    /// <summary>The water finds the lowest point of the shore. A road drawn through a pond crosses it on a dam.</summary>
    private void DigPonds()
    {
        foreach (var shape in Pools())
        {
            var shore = shape.ToArea();
            var edge = Shore(shore).Select(_terrain.HeightAt).ToList();
            var dams = _plan.Streets.Concat(_plan.Tracks).SelectMany(r => r.Points).Where(p => shore.Distance(p) < 3).Select(_terrain.HeightAt);
            float level = _pondLevels.TryGetValue(shape, out float known) ? known : edge.Concat(dams).Min() - 0.3f, fade = MathF.Max(4, (edge.Max() - level) * 2.2f);
            _terrain.Edit((p, h) =>
            {
                float distance = shore.Distance(p, fade);
                if (distance >= fade) return h;
                // A bank just above the water, falling away quickly behind the shore.
                float target = level + 0.1f - PondDepth * Curve.Smooth(0, -3.5f, distance);
                return h + (target - h) * Curve.Smooth(fade, 0, distance) * Curve.Smooth(0.6f, 2.6f, ToRoad(p));
            });
            _plan.Ponds.Add(new Pond(shore, level));
        }
    }

    /// <summary>Everything that shaped the ground since may have lowered a bank. Water never stands above its shore.</summary>
    private void SettlePonds()
    {
        for (int i = _plan.Ponds.Count - 1; i >= 0; i--)
        {
            var pond = _plan.Ponds[i];
            pond = pond with { Level = MathF.Min(pond.Level, Shore(pond.Shore).Where(p => !_plan.Watercourses.Any(w => w.Distance(p) < 1.5f) && !(_sea?.Distance(p) < 3)).Select(_terrain.HeightAt).DefaultIfEmpty(pond.Level + 1).Min() - 0.04f) };
            if (_terrain.HeightAt(pond.Shore.Centre) < pond.Level || pond.Shore.Points.Any(p => _terrain.HeightAt(Vector2.Lerp(p, pond.Shore.Centre, 0.4f)) < pond.Level)) _plan.Ponds[i] = pond;
            else
            {
                _plan.Ponds.RemoveAt(i);
                _plan.Notes.Add("A pond is too small to hold water.");
            }
        }
    }

    private static IEnumerable<Vector2> Shore(Polygon shore)
    {
        for (int i = 0; i < shore.Points.Length; i++)
        {
            yield return shore.Points[i];
            yield return (shore.Points[i] + shore.Points[(i + 1) % shore.Points.Length]) / 2;
        }
    }

    /// <summary>
    /// Where the village grows from: its largest green or square, else where two roads come closest, else null for the middle of its only street.
    /// </summary>
    private Vector2? Heart()
    {
        if (_plan.Commons.Any()) return _plan.Commons.MaxBy(g => g.Area)!.Centre;
        if (_plan.Streets.Count < 2) return null;
        return _plan.Streets[0].Points.MinBy(p => _plan.Streets.Skip(1).Min(s => s.Closest(p).Distance));
    }

    /// <summary>A square follows the slope of the land, but evenly: a plane through its edge.</summary>
    private void LevelSquares()
    {
        foreach (var square in _plan.Squares)
        {
            var c = square.Centre;
            var rim = Shore(square).Where(p => _terrain.Inside(p, 0)).Select(p => (At: p - c, Height: _terrain.HeightAt(p))).ToList();
            if (rim.Count < 3) continue;
            float mean = rim.Average(r => r.Height), xx = rim.Sum(r => r.At.X * r.At.X), zz = rim.Sum(r => r.At.Y * r.At.Y), xz = rim.Sum(r => r.At.X * r.At.Y);
            float hx = rim.Sum(r => r.At.X * (r.Height - mean)), hz = rim.Sum(r => r.At.Y * (r.Height - mean)), det = xx * zz - xz * xz;
            if (det < 1) continue;
            var slope = new Vector2(hx * zz - hz * xz, hz * xx - hx * xz) / det;
            _terrain.Edit((p, h) =>
            {
                float inside = -square.Distance(p, 5);
                return inside <= 0 ? h : h + (mean + Vector2.Dot(slope, p - c) - h) * Curve.Smooth(0, 5, inside);
            });
        }
    }

    /// <summary>A well in the middle, rows of stalls, and what the traders left standing.</summary>
    private void FurnishSquares()
    {
        var rng = Stream(650);
        foreach (var square in _plan.Squares)
        {
            float edge = _recipe.StreetWidth / 2 + 1.4f;
            bool Free(Vector2 p, float reach) => square.Distance(p) < -edge - reach;
            var c = square.Centre;
            // Rows run along the length of the square.
            float xx = square.Points.Sum(p => (p.X - c.X) * (p.X - c.X)), zz = square.Points.Sum(p => (p.Y - c.Y) * (p.Y - c.Y)), xz = square.Points.Sum(p => (p.X - c.X) * (p.Y - c.Y));
            float angle = MathF.Atan2(2 * xz, xx - zz) / 2;
            Vector2 along = new(MathF.Cos(angle), MathF.Sin(angle)), across = new(-along.Y, along.X);
            if (square.Area > 150 && Free(c, 1)) Prop("Well", c, MathF.Atan2(across.X, across.Y), new Vector2(1.3f, 1.2f), 1, new Vector2(1.1f, 0.95f));
            float reach = MathF.Sqrt(square.Area);
            var stalls = new List<Vector2>();
            for (int row = 0; row < 12; row++)
                for (float x = -reach; x <= reach; x += 3.7f)
                {
                    // Two rows face each other across an aisle.
                    int pair = row / 2 / 2 * (row / 2 % 2 * 2 - 1), face = row % 2 * 2 - 1;
                    var p = c + along * (x + rng.Signed() * 0.4f) + across * (pair * 10.5f + face * 3.1f + rng.Signed() * 0.2f);
                    var facing = -across * face;
                    bool wanted = rng.Chance(_recipe.Props * 0.75f);
                    int color = rng.Index(3);
                    if (wanted && Free(p, 1.4f) && Vector2.Distance(p, c) > 3.4f && Prop(_catalog.Models[_catalog.Stall(color)].Name, p, MathF.Atan2(facing.X, facing.Y) + rng.Signed() * 0.05f, new Vector2(1.45f, 1.1f))) stalls.Add(p - facing * 1.9f);
                }
            foreach (var p in stalls)
                if (rng.Chance(_recipe.Props * 0.6f) && Free(p, 0.4f)) Prop("Barrel", p + along * rng.Signed(), 0, new Vector2(0.38f));
            for (int i = 0; i < 24; i++)
            {
                var p = c + (along * rng.Signed() + across * rng.Signed()) * reach / 2;
                if (rng.Chance(_recipe.Props * 0.12f) && Free(p, 1.5f)) Prop(rng.Chance(0.5f) ? "Cart" : "Bench", p, rng.Range(0, MathF.Tau), new Vector2(0.9f, 1.9f));
            }
        }
        foreach (var square in _plan.Squares) _occupied.Take(square, 0.5f);
    }

    /// <summary>A chapel in the middle of a green, facing the road it is closest to. False if no green has the room.</summary>
    private bool ChapelOnGreen(float width, float depth)
    {
        Obb? best = null;
        float lowest = float.MaxValue;
        foreach (var green in _plan.Greens)
        {
            Vector2 min = green.Points.Aggregate(Vector2.Min), max = green.Points.Aggregate(Vector2.Max);
            for (float z = min.Y; z <= max.Y; z += 3)
                for (float x = min.X; x <= max.X; x += 3)
                {
                    var p = new Vector2(x, z);
                    if (green.Distance(p) > -MathF.Min(width, depth) / 2 || _plan.Streets.Count == 0) continue;
                    var (street, _, along) = _plan.Nearest(p);
                    var towards = Vector2.Normalize(street.At(along).Position - p);
                    var area = new Obb(p, new Vector2(width, depth) / 2, MathF.Atan2(towards.X, towards.Y));
                    if (!green.Holds(area, 0.6f) || WallTouches(area, 1.2f) || !_terrain.Inside(p, depth) || _plan.Ponds.Any(w => w.Shore.Touches(area, 2.5f)) || _plan.Watercourses.Any(w => w.Touches(area, 2.5f)) || _plan.Streets.Concat(_plan.Tracks).Any(t => t.Points.Any(q => area.Distance(q) < _recipe.StreetWidth / 2 + 0.4f))) continue;
                    var gate = area.ToWorld(0, depth / 2);
                    var road = _plan.Nearest(gate);
                    var end = road.Street.At(road.Along).Position;
                    if (Enumerable.Range(0, 9).Any(i => _plan.ToWater(Vector2.Lerp(gate, end, i / 8f)) < 1.5f)) continue;
                    var (low, high) = _terrain.RangeIn(area);
                    float cost = high - low + Vector2.Distance(p, green.Centre) * 0.03f;
                    if (cost < lowest) (best, lowest) = (area, cost);
                }
        }
        if (best is not { } spot) return false;
        _plan.Plots.Add(new Plot(_plan.Plots.Count, PlotKind.Chapel, spot));
        return true;
    }

    /// <summary>A well where there is room, a few old trees around the edge, and bushes along the water.</summary>
    private void FurnishGreens()
    {
        var rng = Stream(600);
        for (int i = 0; i < _plan.Greens.Count; i++)
        {
            var green = _plan.Greens[i];
            Vector2 min = green.Points.Aggregate(Vector2.Min), max = green.Points.Aggregate(Vector2.Max);
            Vector2 Spot() => new(rng.Range(min.X, max.X), rng.Range(min.Y, max.Y));
            bool Free(Vector2 p, float edge) => green.Distance(p) < -edge && !_plan.Plots.Any(q => q.Area.Distance(p) < 1.5f);
            for (int attempt = 0; attempt < 40 && green.Area > 80 && _plan.Streets.Count > 0; attempt++)
            {
                var p = Spot();
                if (!Free(p, 3)) continue;
                var (street, distance, along) = _plan.Nearest(p);
                var end = street.At(along).Position;
                var way = Vector2.Normalize(end - p);
                var strip = new Obb((p + end) / 2 - way * (_recipe.StreetWidth / 4 + 0.4f), new Vector2(0.8f, MathF.Max(distance / 2 - _recipe.StreetWidth / 4 - 0.6f, 0.4f)), MathF.Atan2(way.X, way.Y));
                float yaw = MathF.Atan2(way.X, way.Y);
                if (distance > 22 || !_occupied.Free(strip) || !Prop("Well", p, yaw, new Vector2(1.3f, 1.2f), 1, new Vector2(1.1f, 0.95f))) continue;
                var path = new Polyline([end, p]);
                _plan.Paths.Add(path);
                _occupied.Take(path, 0.8f);
                Beside(p, 4.5f, "Trough", new Vector2(1, 0.45f));
                Beside(p, 6, "Bench", new Vector2(0.9f, 0.4f));
                break;
            }
            int trees = _recipe.Trees <= 0 ? 0 : (int)MathF.Ceiling(MathF.Min(green.Area / 260, 24) * _recipe.Trees);
            for (int attempt = 0; attempt < trees * 12 && trees > 0; attempt++)
            {
                var p = Spot();
                // Along the edge, so the middle stays open.
                if (Free(p, 2) && green.Distance(p) > -7 && Prop(_catalog.Models[_catalog.Trees[0]].Name, p, rng.Range(0, MathF.Tau), new Vector2(3), rng.Range(0.95f, 1.25f), new Vector2(0.35f))) trees--;
            }

            void Beside(Vector2 at, float radius, string model, Vector2 half)
            {
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    var p = at + new Vector2(rng.Signed(), rng.Signed()) * radius;
                    if (Free(p, 1 + half.X) && Prop(model, p, rng.Range(0, MathF.Tau), half)) return;
                }
            }
        }
        if (_recipe.Trees > 0)
            foreach (var pond in _plan.Ponds)
                foreach (var p in pond.Shore.Points)
                {
                    if (!rng.Chance(_recipe.Trees * 0.3f)) continue;
                    var out_ = Vector2.Normalize(p - pond.Shore.Centre) * rng.Range(1.8f, 2.6f);
                    Prop("Bush", p + out_, rng.Range(0, MathF.Tau), new Vector2(1), rng.Range(0.7f, 1));
                }
        // Fields and wild trees stay off the grass.
        foreach (var green in _plan.Greens) _occupied.Take(green, 0.5f);
    }
}
