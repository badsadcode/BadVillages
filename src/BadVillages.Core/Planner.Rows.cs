using System.Numerics;

namespace BadVillages.Core;

/// <summary>Quarters full of equal houses, and streets paved with logs.</summary>
public sealed partial class Planner
{
    private readonly List<RowQuarter> _quarters = [];
    /// <summary>The streets of those quarters. Nobody else builds along them.</summary>
    private readonly HashSet<Polyline> _inner = [];

    /// <summary>The streets of the sketch, and after them those inside its quarters.</summary>
    private List<Polyline> LayQuarters(Sketch sketch, List<Polyline> streets)
    {
        var all = streets.ToList();
        foreach (var shape in sketch.Of(SketchKind.Rows).Where(Dry))
        {
            var area = shape.ToArea();
            var ends = streets.Where(s => !s.IsLoop).SelectMany(s => new[] { s.Points[0], s.Points[^1] }).ToList();
            var from = ends.Count > 0 ? ends.MinBy(e => MathF.Abs(area.Distance(e))) : new Vector2(0, _recipe.Size);
            // Where a road only passes by, that is the side to look at.
            if (streets.Count > 0 && MathF.Abs(area.Distance(from)) > 14) from = streets.SelectMany(s => s.Points).MinBy(p => MathF.Abs(area.Distance(p)));
            if (RowQuarter.Lay(area, _recipe.StreetWidth, BuildingPlan.RowhouseHalf(_recipe), from) is not { } quarter) continue;
            _quarters.Add(quarter);
            foreach (var street in quarter.Lanes.Prepend(quarter.Ring)) { _inner.Add(street); all.Add(street); }
            // A road drawn up to it goes on to the street around it.
            for (int i = 0; i < streets.Count; i++)
            {
                if (all[i].IsLoop) continue;
                var points = all[i].Points.ToList();
                if (Join(points[^1]) is { } last) points.Add(last);
                if (Join(points[0]) is { } first) points.Insert(0, first);
                if (points.Count > all[i].Points.Length) all[i] = new Polyline(points);
            }
            Vector2? Join(Vector2 end) => quarter.Ring.Closest(end) is { Distance: > 0.6f and < 9 } near ? quarter.Ring.At(near.Along).Position : null;
        }
        return all;
    }

    /// <summary>Says which quarters there is no room for.</summary>
    private void NoteQuarters()
    {
        if (_plan.Sketch.Of(SketchKind.Rows).Count() - _quarters.Count is > 0 and var lost) _plan.Notes.Add(lost == 1 ? "An area for rows of houses is too small, or lies in the sea." : $"{lost} areas for rows of houses are too small, or lie in the sea.");
    }

    /// <summary>A long row only looks like one if its houses stand on even ground.</summary>
    private void LevelQuarters()
    {
        foreach (var quarter in _quarters)
        {
            var area = quarter.Area;
            var spots = quarter.Plots.Select(p => p.Center).Concat(quarter.Ring.Points).Where(p => _terrain.Inside(p, 0)).Select(p => (At: p - area.Centre, Height: _terrain.HeightAt(p))).ToList();
            LevelArea(area, spots, 0.03f);
        }
    }

    /// <summary>For an area where many things stand side by side.</summary>
    /// <param name="steepest">Rise over run that stays, if the land had it.</param>
    /// <param name="around">How far beyond the area the ground is as even as inside.</param>
    private void LevelArea(Polygon area, List<Vector2> places, float steepest, float around) => LevelArea(area, places.Select(p => (At: p - area.Centre, Height: _terrain.HeightAt(p))).ToList(), steepest, around);

    private void LevelArea(Polygon area, List<(Vector2 At, float Height)> spots, float steepest, float around = 0)
    {
        if (spots.Count < 3) return;
        float mean = spots.Average(s => s.Height);
        // As tilted as the land was, but never so much that rows would climb.
        float x = spots.Sum(s => s.At.X * (s.Height - mean)) / MathF.Max(spots.Sum(s => s.At.X * s.At.X), 1), z = spots.Sum(s => s.At.Y * (s.Height - mean)) / MathF.Max(spots.Sum(s => s.At.Y * s.At.Y), 1);
        var slope = new Vector2(x, z);
        if (slope.Length() > steepest) slope *= steepest / slope.Length();
        float fade = Math.Clamp(spots.Max(s => MathF.Abs(s.Height - mean)) * 4, 8, 34);
        _terrain.Edit((p, h) =>
        {
            float outside = area.Distance(p, fade + around) - around;
            if (outside >= fade) return h;
            float weight = Curve.Smooth(fade, 0, outside);
            if (_sea is not null) weight *= Curve.Smooth(0, 5, _sea.Distance(p));
            return h + (mean + Vector2.Dot(slope, p - area.Centre) - h) * weight;
        });
    }

    /// <summary>Fills the quarters from the far end, so that whatever stays empty is near the way in.</summary>
    private int PlaceRows(int wanted)
    {
        int placed = 0;
        foreach (var quarter in _quarters)
        {
            int model = _catalog.Rowhouse();
            foreach (var area in quarter.Plots.OrderByDescending(p => Vector2.Distance(p.Center, quarter.Entry)))
            {
                if (placed == wanted) break;
                if (area.Corners().Any(c => !_terrain.Inside(c, 3)) || _plan.Plots.Any(p => p.Area.Overlaps(area.Grow(-0.005f)))) continue;
                if (_plan.Streets.Any(s => s.Points.Any(p => area.Distance(p) < _recipe.StreetWidth / 2 + 0.2f)) || _plan.Tracks.Any(s => s.Points.Any(p => area.Distance(p) < _plan.LaneWidth / 2 + 0.4f))) continue;
                if (_plan.Commons.Any(g => g.Touches(area, 0.2f)) || _plan.Ponds.Any(w => w.Shore.Touches(area, 1.5f)) || _plan.Watercourses.Any(w => w.Touches(area, 1.8f)) || _plan.Bridges.Any(b => b.Area.Grow(0.6f).Overlaps(area))) continue;
                if (WallTouches(area, 1) || _sea?.Touches(area, 3) == true) continue;
                _chosen[_plan.Plots.Count] = model;
                _plan.Plots.Add(new Plot(_plan.Plots.Count, PlotKind.Rowhouse, area));
                placed++;
            }
        }
        return placed;
    }

    private void FurnishRowhouse(PlacedBuilding house, Rng rng)
    {
        var (road, _, along) = _plan.Nearest(house.Foot);
        var step = new Polyline([house.Foot, road.At(along).Position]);
        _plan.Paths.Add(step);
        _occupied.Take(step, 0.7f);
        foreach (var (name, half, share) in ((string, Vector2, float)[])[("Barrel", new(0.38f, 0.38f), 0.3f), ("Bench", new(0.85f, 0.25f), 0.25f), ("Woodpile", new(1.1f, 0.45f), 0.22f)])
            if (rng.Chance(_recipe.Props * share)) Against(house, name, half, rng, true);
    }

    /// <summary>A well where people come in, and firewood behind the houses' backs.</summary>
    private void FurnishQuarters()
    {
        var rng = Stream(690);
        foreach (var quarter in _quarters)
        {
            var inward = Vector2.Normalize(quarter.Area.Centre - quarter.Entry);
            var across = new Vector2(-inward.Y, inward.X);
            for (int attempt = 0; attempt < 40; attempt++)
            {
                var at = quarter.Entry + inward * rng.Range(3, YardOf) + across * rng.Signed() * YardOf;
                if (quarter.Area.Contains(at) && Prop("Well", at, rng.Range(0, MathF.Tau), new Vector2(1.2f, 1.2f))) break;
            }
            for (int left = (int)MathF.Round(_recipe.Props * 4), attempt = 0; left > 0 && attempt < 40; attempt++)
            {
                var at = quarter.Entry + inward * rng.Range(1, YardOf + 2) + across * rng.Signed() * (YardOf + 4);
                var (name, half) = rng.Index(3) switch { 0 => ("Woodpile", new Vector2(1.1f, 0.45f)), 1 => ("Barrel", new Vector2(0.38f)), _ => ("Cart", new Vector2(0.9f, 1.9f)) };
                if (quarter.Area.Contains(at) && Prop(name, at, rng.Range(0, MathF.Tau), half)) left--;
            }
        }
    }

    private const float YardOf = RowQuarter.YardRadius;

    // ---------------------------------------------------------------- log paving

    /// <summary>Logs side by side across the street, two metres to a piece. Where streets meet, the first one keeps its logs.</summary>
    private void LayLogs()
    {
        if (_recipe.Paving is not (StreetPaving.Logs or StreetPaving.Usual) || _recipe.Paving == StreetPaving.Usual && _quarters.Count == 0) return;
        bool everywhere = _recipe.Paving == StreetPaving.Logs;
        int model = _catalog.LogRoad(_recipe.StreetWidth);
        var plots = _plan.Plots.Where(p => p.Kind is not (PlotKind.Hut or PlotKind.Windmill or PlotKind.Watermill)).ToList();
        var done = new List<Polyline>();
        // The street around a quarter first, so that all others end at it.
        foreach (var street in _plan.Streets.OrderBy(s => _inner.Contains(s) ? s.IsLoop ? 0 : 1 : 2))
        {
            int count = Math.Max(1, (int)MathF.Round(street.Length / CoverMesher.LogRoadLength));
            float step = street.Length / count;
            for (int i = 0; i < count; i++)
            {
                var (p, t) = street.At((i + 0.5f) * step);
                if (!_terrain.Inside(p, step / 2) || !(_quarters.Any(q => q.Area.Distance(p, 30) < 24) || everywhere && plots.Any(q => q.Area.Distance(p) < _recipe.StreetWidth / 2 + 9))) continue;
                if (done.Any(d => d.Closest(p).Distance < _recipe.StreetWidth / 2 + step * 0.36f) || _plan.DeckAt(p) is not null || _plan.IsWet(p) || _plan.Bridges.Any(b => b.Area.Distance(p) < step / 2)) continue;
                var side = new Vector2(t.Y, -t.X);
                Vector3 z = Vector3.Normalize(_terrain.On(p + t * step / 2) - _terrain.On(p - t * step / 2)), across = _terrain.On(p + side * _recipe.StreetWidth * 0.4f) - _terrain.On(p - side * _recipe.StreetWidth * 0.4f);
                Vector3 up = Vector3.Normalize(Vector3.Cross(z, across)), x = Vector3.Cross(up, z);
                float height = (_terrain.HeightAt(p) + (_terrain.HeightAt(p + t * step / 2) + _terrain.HeightAt(p - t * step / 2)) / 2) / 2;
                _plan.Instances.Add(new Instance(model, new Vector3(p.X, height, p.Y), Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, up.X, up.Y, up.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)), new Vector3(1, 1, step / CoverMesher.LogRoadLength)));
            }
            done.Add(street);
        }
    }

    // ---------------------------------------------------------------- breakwater

    /// <summary>Slanted stakes in the shallows below a rampart. They break the waves, and in winter the ice.</summary>
    private void PlaceBreakwater()
    {
        if (_sea is not { } sea || _plan.Rampart is not { Kind: CityWall.Timber } wall) return;
        int model = _catalog.Breakwater();
        for (float s = 1.5f; s < sea.Coast.Length - 1; s += CoverMesher.BreakwaterLength)
        {
            var p = sea.Coast.At(s).Position;
            var inland = sea.Inland(p);
            var at = p - inland * 3.1f;
            if (!_terrain.Inside(at, 3) || wall.Ring.Distance(p, 20) is < 1 or > 13 || _plan.WaterOver(at) is null) continue;
            if (_plan.Piers.Any(q => q.Area.Grow(1.8f).Contains(at)) || _plan.Watercourses.Any(w => w.Distance(at) < 3) || ToRoad(at) < 2.5f || _plan.Buildings.Any(b => b.Distance(at) < 3)) continue;
            _plan.Instances.Add(new Instance(model, new Vector3(at.X, _terrain.HeightAt(at), at.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-inland.X, -inland.Y)), Vector3.One));
        }
    }
}
