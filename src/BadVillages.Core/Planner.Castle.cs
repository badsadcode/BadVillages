using System.Numerics;

namespace BadVillages.Core;

/// <summary>The castle: a hill for it, a street up to its gate, its walls and what stands in its courtyard.</summary>
public sealed partial class Planner
{
    /// <summary>A street from the houses to the middle of the side that is closest to them, unless somebody has drawn one into the castle.</summary>
    private List<Polyline> JoinCastle(Sketch sketch, List<Polyline> streets)
    {
        if (sketch.Castle is not { } drawn || streets.Count == 0 || !Dry(drawn)) return streets;
        var area = drawn.ToArea();
        if (streets.Concat(sketch.Of(SketchKind.Track).Select(t => t.ToLine())).Any(s => s.Points.Any(area.Contains))) return streets;
        var ponds = sketch.Of(SketchKind.Pond).Select(p => p.ToArea()).ToList();
        var greens = sketch.Of(SketchKind.Green).Select(p => p.ToArea()).ToList();
        var sides = new List<(float Cost, Vector2 Gate, Vector2 Out, Vector2 From)>();
        for (int i = 0; i < drawn.Points.Count; i++)
        {
            Vector2 a = drawn.Points[i], b = drawn.Points[(i + 1) % drawn.Points.Count], middle = (a + b) / 2, along = Vector2.Normalize(b - a), out_ = new(-along.Y, along.X);
            if (area.Contains(middle + out_ * 0.3f)) out_ = -out_;
            var front = middle + out_ * 12;
            if (!_terrain.Inside(front, 4) || _sea?.Distance(front) < 4 || ponds.Any(p => p.Distance(front) < 3)) continue;
            var from = streets.Select(s => s.At(s.Closest(front).Along).Position).MinBy(p => Vector2.Distance(p, front));
            // A gatehouse with a tower on each side needs about this much wall.
            sides.Add((Vector2.Distance(from, front) + MathF.Max(24 - Vector2.Distance(a, b), 0) * 6, middle, out_, from));
        }
        foreach (var (_, gate, out_, from) in sides.OrderBy(s => s.Cost))
        {
            var front = gate + out_ * 12;
            var route = PathFinder.Route(_terrain, from, front, 2, 60, p => !_terrain.Inside(p, 3) || area.Distance(p, 10) < 7 || _sea?.Distance(p) < 3 || ponds.Any(w => w.Distance(p) < 3) ? float.PositiveInfinity : greens.Any(g => g.Contains(p)) ? 4 : 0);
            if (route is null) continue;
            // Where a street already passes in front of the gate, there is no way left to find.
            IEnumerable<Vector2> lead = Vector2.Distance(from, front) > 0.5f ? [from] : [];
            if (route.Count > 1)
            {
                var way = PathFinder.Soften(route, 9, 1.5f);
                int parts = Math.Max(1, (int)MathF.Round(way.Length / 11));
                lead = Enumerable.Range(0, parts).Select(i => way.At(way.Length * i / parts).Position);
            }
            // The last three points lie on one line, so that the street passes the gate straight.
            var points = lead.Append(front).Append(gate);
            return [.. streets, Polyline.Through([.. points, gate - out_ * MathF.Min(12, Vector2.Distance(gate, area.Centre) * 0.6f)], 2)];
        }
        return streets;
    }

    private void RaiseHill()
    {
        if (_plan.Sketch.Castle is not { } drawn) return;
        var area = drawn.ToArea();
        var corners = drawn.Points;
        bool crossed = Enumerable.Range(0, corners.Count).Any(i => Enumerable.Range(i + 2, Math.Max(corners.Count - i - 2, 0)).Any(j => Cut(corners[i], corners[i + 1], corners[j], corners[(j + 1) % corners.Count])));
        if (crossed || area.Area < 500 || !Dry(drawn)) { _plan.Notes.Add(crossed ? "The castle's walls cross each other. Pull its corners apart." : area.Area < 500 ? "The castle is too small to build." : "The castle lies in the sea."); return; }
        Vector2 min = corners.Aggregate(Vector2.Min), max = corners.Aggregate(Vector2.Max);
        var heights = new List<float>();
        for (float z = min.Y; z <= max.Y; z += 2)
            for (float x = min.X; x <= max.X; x += 2)
                if (new Vector2(x, z) is var p && area.Contains(p)) heights.Add(_terrain.HeightAt(p));
        float ground = heights.Average(), rough = Shore(area).Max(p => MathF.Abs(_terrain.HeightAt(p) - ground));
        _plan.Castle = new Castle(area, ground + _recipe.CastleHill, Castle.SlopeOf(_recipe.CastleHill + rough * 0.6f));
        ShapeHill(_plan.Castle.Reach);
    }

    /// <summary>Roads change the ground they cross. The courtyard and the foot of its walls are level again afterwards.</summary>
    private void ShapeHill(float reach)
    {
        if (_plan.Castle is not { } castle) return;
        _terrain.Edit((p, h) =>
        {
            float outside = castle.Area.Distance(p, reach);
            if (outside >= reach) return h;
            float weight = Curve.Smooth(reach, 2.2f, outside);
            if (_sea is not null) weight *= Curve.Smooth(0, 6, _sea.Distance(p));
            foreach (var stream in _plan.Watercourses) weight *= Curve.Smooth(1, 7, stream.Distance(p));
            return h + (castle.Level - h) * weight;
        });
    }

    private void BuildCastleWall()
    {
        if (_plan.Castle is not { } castle) return;
        var kind = _recipe.CastleKind();
        var gaps = new List<Vector2>();
        if (Fit([.. _plan.Sketch.Castle!.Points], gaps, new(kind, Rampart.UsualHeight(kind) * _recipe.CastleHeight, _recipe.WallTowers, true), true) is not { Runs.Count: > 0 } wall) { _plan.Notes.Add("There is no room for the castle's walls."); return; }
        _plan.Castle = castle with { Wall = wall };
        if (gaps.Count > 0) _plan.Notes.Add("The castle's walls have a gap where they meet water, or a road at a slant.");
    }

    /// <summary>What stands in the courtyard keeps this much of the yard before its door free.</summary>
    private const float Forecourt = 3;

    /// <summary>
    /// The keep as far from the gate as it can stand, then the house of the guards and the stable. They have the walls behind
    /// them and their doors to the yard, and whoever leaves one gets to the street in a straight line.
    /// </summary>
    private void PlaceCourtyard()
    {
        if (_plan.Castle is not { Wall: { } wall } castle) return;
        var way = _plan.Streets.Concat(_plan.Tracks).SelectMany(s => Enumerable.Range(0, (int)s.Length + 1).Select(i => s.At(i).Position)).Where(castle.Area.Contains).ToList();
        if (wall.Gates.FirstOrDefault(g => g.Kind != GateKind.Water) is not { } gate || way.Count == 0) { _plan.Notes.Add("No road leads into the castle. Draw one through its walls to have a keep in it."); return; }
        var solids = wall.Solids().ToList();
        var taken = new List<Obb>();
        var ways = new List<Polyline>();
        Place(_catalog.Keep(), true, "keep");
        if (_recipe.Settlement != Settlement.Hamlet || castle.Area.Area > 1300) Place(_catalog.GuardHouse(), false, "house of its guards");
        Place(_catalog.Stable(), false, "stable");

        void Place(int model, bool far, string name)
        {
            if (!StandAlong(castle.Area, solids, way, taken, ways, model, PlotKind.Castle, body => (far ? 1 : -0.4f) * Vector2.Distance(body.Center, gate.Area.Center))) _plan.Notes.Add($"The castle has no room for the {name}.");
        }
    }

    /// <summary>Puts a building with its back to one side of a yard and its door towards the middle, where whoever leaves it gets to the street in a straight line. False if there is no such place.</summary>
    /// <param name="solids">The walls around the yard.</param>
    /// <param name="way">Points on the streets in the yard.</param>
    /// <param name="taken">What stands there already.</param>
    /// <param name="ways">From the doors of those to the street.</param>
    /// <param name="score">The place with the highest one wins.</param>
    private bool StandAlong(Polygon yard, List<Obb> solids, List<Vector2> way, List<Obb> taken, List<Polyline> ways, int model, PlotKind kind, Func<Obb, float> score, Func<Obb, bool>? barred = null)
    {
        var plan = _catalog.Models[model].Plan!;
        var corners = yard.Points;
        (float Score, Obb Area)? best = null;
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 a = corners[i], b = corners[(i + 1) % corners.Length], along = Vector2.Normalize(b - a), inward = new(-along.Y, along.X);
            if (!yard.Contains((a + b) / 2 + inward * 0.3f)) inward = -inward;
            float yaw = MathF.Atan2(inward.X, inward.Y), length = Vector2.Distance(a, b);
            for (float back = 1.6f; back < 5; back += 0.8f)
                for (float s = 1; s < length; s += 1)
                {
                    var body = new Obb(a + along * s + inward * (back + plan.Half.Y), plan.Half, yaw);
                    if (body.Corners().Any(c => !yard.Contains(c)) || solids.Any(w => w.Grow(0.9f + plan.Clearance).Overlaps(body))) continue;
                    var foot = body.ToWorld(plan.DoorX, plan.DoorZ + 1.6f);
                    var end = way.MinBy(p => Vector2.Distance(p, foot));
                    var room = body.Grow(plan.Clearance + 1.3f);
                    if (way.Any(p => body.Distance(p) < _recipe.StreetWidth / 2 + 0.8f + plan.Clearance) || taken.Any(t => t.Overlaps(room)) || ways.Any(w => Crossed(w, body, 1.2f))) continue;
                    var path = new Polyline([foot, end]);
                    // The way out starts in front of the door, not around the corner of the house.
                    if (Vector2.Dot(end - foot, inward) < -0.5f || taken.Any(t => Crossed(path, t, 1)) || !yard.Contains(body.ToWorld(plan.DoorX, plan.DoorZ + Forecourt + 0.5f))) continue;
                    if (barred?.Invoke(body) == true) continue;
                    float worth = score(body) - back * 1.5f - Vector2.Distance(foot, end) * 0.2f;
                    if (best is null || worth > best.Value.Score) best = (worth, body);
                }
        }
        if (best is not var (_, found)) return false;
        _chosen[FreeId] = model;
        _plan.Plots.Add(new Plot(FreeId, kind, new Obb(found.ToWorld(0, Forecourt / 2), found.Half + new Vector2(0, Forecourt / 2), found.Yaw)));
        var start = found.ToWorld(plan.DoorX, plan.DoorZ + 1);
        taken.Add(found);
        ways.Add(new Polyline([start, way.MinBy(p => Vector2.Distance(p, start))]));
        return true;

        static bool Crossed(Polyline way, Obb area, float margin) => Enumerable.Range(0, (int)(way.Length * 2) + 1).Any(i => area.Distance(way.At(MathF.Min(i / 2f, way.Length)).Position) < margin);
    }

    /// <summary>A way from the door to the street, and what belongs beside the door.</summary>
    private void FurnishBailey(PlacedBuilding building, Rng rng)
    {
        if (ToRoadFrom(building.Foot) is { } step)
        {
            _plan.Paths.Add(step);
            _occupied.Take(step, 0.8f);
        }
        (string, Vector2, float)[] things = building.Plan.Kind switch
        {
            BuildingKind.Barn => [("Trough", new(1, 0.4f), 1), ("Barrel", new(0.38f), 0.6f), ("Woodpile", new(1.1f, 0.45f), 0.5f)],
            BuildingKind.Keep => [("Barrel", new(0.38f), 0.7f), ("Woodpile", new(1.1f, 0.45f), 0.7f)],
            _ => [("Bench", new(0.85f, 0.25f), 0.9f), ("Barrel", new(0.38f), 0.7f), ("Woodpile", new(1.1f, 0.45f), 0.6f)],
        };
        foreach (var (name, half, share) in things) if (rng.Chance(_recipe.Props * share)) Against(building, name, half, rng, true);
    }

    private void FurnishCastle()
    {
        if (_plan.Castle is not { } castle) return;
        var rng = Stream(720);
        var c = castle.Area.Centre;
        float reach = MathF.Sqrt(castle.Area.Area) / 2;
        bool Inside(Vector2 p, float margin) => castle.Area.Contains(p) && castle.Area.Distance(p) < -margin;
        for (int attempt = 0; attempt < 60; attempt++)
        {
            var at = c + new Vector2(rng.Signed(), rng.Signed()) * reach * (0.2f + attempt * 0.012f);
            if (Inside(at, 3.5f) && Prop("Well", at, rng.Range(0, MathF.Tau), new Vector2(1.3f, 1.3f))) break;
        }
        for (int left = (int)MathF.Round(_recipe.Props * reach * 0.45f), attempt = 0; left > 0 && attempt < 80; attempt++)
        {
            var at = c + new Vector2(rng.Signed(), rng.Signed()) * reach * 1.3f;
            var (name, half) = rng.Index(5) switch { 0 => ("Cart", new Vector2(0.9f, 1.9f)), 1 => ("Haystack", new Vector2(1.6f)), 2 => ("Woodpile", new Vector2(1.1f, 0.45f)), _ => ("Barrel", new Vector2(0.38f)) };
            if (Inside(at, 2.6f) && Prop(name, at, rng.Range(0, MathF.Tau), half)) left--;
        }
        // No fields and no trees below its walls.
        _occupied.Take(castle.Area, castle.Clear);
    }
}
