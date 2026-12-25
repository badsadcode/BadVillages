using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// The city wall. It is drawn around whatever has been built, then tried: where it would run into a road, a pond or a
/// house, or cross something at a bad angle, that spot is taken inside and the line is drawn again. A wall somebody drew by
/// hand stays where it is instead, comes before the houses, and has a gap wherever it cannot stand.
/// </summary>
public sealed partial class Planner
{
    private sealed record Crossing(GateKind Kind, Polyline Line, Vector2 At, Vector2 Tangent, float Along, float Half, float Passage);

    /// <param name="Spacing">Metres from one tower to the next.</param>
    /// <param name="EveryCorner">Whether each corner gets a tower, however close the next one is.</param>
    private readonly record struct WallPlan(CityWall Kind, float Height, float Spacing, bool EveryCorner = false);

    private WallPlan CityWallPlan => new(_recipe.CityWall, Rampart.UsualHeight(_recipe.CityWall) * _recipe.WallHeight, _recipe.WallTowers);

    private void RaiseWall()
    {
        if (_recipe.CityWall == CityWall.None) return;
        if (_plan.Rampart is { } drawn) { LevelWall(drawn); return; }
        if (_plan.Sketch.Wall is not null) return;
        var core = new Outline(_recipe.Size);
        var plots = _plan.Plots.Where(p => p.Kind is not (PlotKind.Windmill or PlotKind.Watermill or PlotKind.Hut)).ToList();
        foreach (var plot in plots) core.Add(plot.Area);
        if (plots.Count == 0) return;
        void Take(Vector2 p, float radius) { if (_terrain.Inside(p, 14)) core.Add(p, radius); }
        foreach (var common in _plan.Commons)
            foreach (var p in common.Points.Append(common.Centre)) Take(Vector2.Lerp(p, common.Centre, 0.05f), 2);
        // Streets hold the place together, as far as somebody lives along them.
        foreach (var street in _plan.Streets)
        {
            var along = plots.Where(p => _plan.Nearest(p.Area.Center).Street == street).Select(p => street.Closest(p.Area.Center).Along).ToList();
            if (along.Count == 0) continue;
            if (Heart() is { } heart && street.Closest(heart) is { Distance: < 60 } near) along.Add(near.Along);
            for (float s = along.Min(); s <= along.Max(); s += 2) Take(street.At(s).Position, 2);
        }
        // Its castle is part of the town.
        if (_plan.Castle is { } castle) foreach (var p in castle.Area.Points) for (float share = 0; share < 1; share += 0.2f) Take(Vector2.Lerp(p, castle.Area.Centre, share), 7);
        foreach (float margin in (float[])[6, 9, 13])
        {
            var tried = core.Copy();
            for (int attempt = 0; attempt < 16; attempt++)
            {
                if (tried.Trace(margin) is not { Count: > 2 } ring) break;
                var trouble = new List<Vector2>();
                if (Fit(ring, trouble, CityWallPlan) is { } wall)
                {
                    _plan.Rampart = wall;
                    LevelWall(wall);
                    return;
                }
                // At the edge of the land there is nothing left to take in.
                if (!trouble.Any(p => _terrain.Inside(p, 8))) break;
                foreach (var p in trouble.Where(p => _terrain.Inside(p, 8))) tried.Add(p, 5 + attempt * 0.5f);
            }
        }
        // Beside the sea there may be no way around. Then the shore stays open, as in many a harbour town.
        var open = new List<Vector2>();
        foreach (float margin in _sea is null ? (float[])[] : [6, 9])
            if (core.Trace(margin) is { Count: > 2 } ring && Fit(ring, open, CityWallPlan, true) is { Runs.Count: > 2 } wall)
            {
                _plan.Rampart = wall;
                LevelWall(wall);
                _plan.Notes.Add("The city wall has gaps on the side of the sea.");
                return;
            }
        _plan.Notes.Add("No room for a city wall. More land or fewer homes would help.");
    }

    private void LevelWall(Rampart wall)
    {
        GradeRoad(new Polyline([.. wall.Ring.Points, wall.Ring.Points[0]]), Rampart.Thickness(wall.Kind) + 1, [.. _plan.Streets.Select(s => (s, _recipe.StreetWidth)), .. _plan.Tracks.Select(t => (t, _plan.LaneWidth))]);
    }

    /// <summary>The legs of a watchtower are short. Where the finished ground beside the wall falls away, a plain post takes its place.</summary>
    private void DropHangingTowers()
    {
        _plan.Rampart = _plan.Rampart is { } city ? DropHangingTowers(city) : null;
        if (_plan.Castle is { Wall: { } own } castle) _plan.Castle = castle with { Wall = DropHangingTowers(own) };
    }

    private Rampart DropHangingTowers(Rampart wall)
    {
        if (wall.Kind != CityWall.Palisade) return wall;
        Vector2 Foot(Obb tower) => tower.ToWorld(0, -Rampart.TowerOut(wall.Kind));
        var hanging = wall.Towers.Where(t => t.Corners().Any(p => _terrain.HeightAt(p) < _terrain.HeightAt(Foot(t)) - 0.75f)).ToList();
        return hanging.Count == 0 ? wall : wall with { Towers = [.. wall.Towers.Except(hanging)], Joints = [.. wall.Joints, .. hanging.Select(Foot)] };
    }

    private void BuildDrawnWall()
    {
        if (_plan.Sketch.Wall is not { } drawn) return;
        if (_recipe.CityWall == CityWall.None) { _plan.Notes.Add("The drawn wall is not built. Pick what the city wall is made of."); return; }
        var corners = drawn.Points.ToList();
        for (int i = 0; i < corners.Count; i++)
            for (int j = i + 2; j < corners.Count; j++)
                if (Cut(corners[i], corners[i + 1], corners[j], corners[(j + 1) % corners.Count])) { _plan.Notes.Add("The drawn wall crosses itself. Pull its corners apart."); return; }
        var gaps = new List<Vector2>();
        if (new Polygon(corners).Area < 250 || Fit(corners, gaps, CityWallPlan, true) is not { Runs.Count: > 0 } wall) { _plan.Notes.Add("The drawn wall is too small to build."); return; }
        _plan.Rampart = wall;
        if (gaps.Count > 0) _plan.Notes.Add($"The drawn wall has {(gaps.Count == 1 ? "a gap" : $"{gaps.Count} gaps")} where it meets water, or a road at a slant.");
    }

    /// <summary>Whether a wall that already stands comes too close to a rectangle.</summary>
    private bool WallTouches(in Obb area, float margin)
    {
        foreach (var wall in _plan.Ramparts) foreach (var solid in wall.Solids()) if (solid.Grow(margin).Overlaps(area)) return true;
        return false;
    }

    private bool AtWall(Vector2 p, float margin) => _plan.Ramparts.Any(wall => wall.Ring.Distance(p, 20) is < 20 and > -20 && wall.Solids().Any(s => s.Distance(p) < margin));

    /// <summary>Puts gates where the line meets roads and streams, and towers on its corners. Null if something is in the way, and where.</summary>
    /// <param name="gaps">Leave a gap where something is in the way, instead of giving up. <paramref name="trouble"/> then says where the gaps are.</param>
    private Rampart? Fit(List<Vector2> corners, List<Vector2> trouble, WallPlan plan, bool gaps = false)
    {
        var kind = plan.Kind;
        var castle = plan.EveryCorner ? null : _plan.Castle?.Wall;
        // The outside has to be on the side of local +Z.
        Vector2 first = corners[1] - corners[0], side = Vector2.Normalize(new Vector2(-first.Y, first.X));
        if (new Polygon(corners).Contains((corners[0] + corners[1]) / 2 + side * 0.05f)) corners = [.. Enumerable.Reverse(corners)];
        var ring = new Polyline([.. corners, corners[0]]);
        var area = new Polygon(corners);

        var crossings = new List<Crossing>();
        foreach (var street in _plan.Streets) Cross(street, GateKind.Street, Math.Clamp(_recipe.StreetWidth * 0.85f, 2.8f, 5.6f));
        foreach (var track in _plan.Tracks) Cross(track, GateKind.Track, 2.8f);
        foreach (var stream in _plan.Watercourses) Cross(stream.Line, GateKind.Water, stream.Width + 1);
        crossings.Sort((a, b) => a.Along.CompareTo(b.Along));
        if (gaps)
        {
            crossings.RemoveAll(c => GateAt(c) is not { } gate || Obstructed(gate));
            // Of two that are too close together, the busier one gets the gate.
            foreach (var c in crossings.OrderBy(c => c.Kind).ToList())
                if (crossings.Contains(c)) crossings.RemoveAll(o => o != c && MathF.Min(MathF.Abs(o.Along - c.Along), ring.Length - MathF.Abs(o.Along - c.Along)) is var apart && (apart < o.Half + c.Half + 4 || Vector2.Distance(o.At, c.At) < o.Half + c.Half + 3));
        }
        for (int i = 0; i < crossings.Count; i++)
        {
            Crossing a = crossings[i], b = crossings[(i + 1) % crossings.Count];
            float apart = i + 1 < crossings.Count ? b.Along - a.Along : ring.Length - a.Along + b.Along;
            if (crossings.Count > 1 && (apart < a.Half + b.Half + 4 || Vector2.Distance(a.At, b.At) < a.Half + b.Half + 3)) { trouble.Add(a.At); trouble.Add(b.At); }
        }
        if (trouble.Count > 0) return null;

        // Corners and gates in the order somebody walking along the wall meets them.
        var nodes = new List<(float Along, Vector2 In, Vector2 Out, WallGate? Gate)>();
        for (int i = 0; i < corners.Count; i++)
        {
            float along = ring.Closest(corners[i]).Along;
            if (i == 0) along = 0;
            if (!crossings.Any(c => MathF.Min(MathF.Abs(c.Along - along), ring.Length - MathF.Abs(c.Along - along)) < c.Half + 4)) nodes.Add((along, corners[i], corners[i], null));
        }
        foreach (var c in crossings)
        {
            if (GateAt(c) is not { } gate) { trouble.Add(c.At); continue; }
            nodes.Add((c.Along, gate.Left, gate.Right, gate));
        }
        if (trouble.Count > 0) return null;
        nodes.Sort((a, b) => a.Along.CompareTo(b.Along));
        if (nodes.Count < 3) { trouble.Add(corners[0]); return null; }
        var spans = nodes.Select((n, i) => (From: n.Out, To: nodes[(i + 1) % nodes.Count].In)).ToList();

        float thick = Rampart.Thickness(kind) / 2;
        bool InTheWay(Vector2 p) => !_terrain.Inside(p, 3) || ToRoad(p) < 0.2f + thick || _plan.ToWater(p) < 0.6f || castle?.Solids().Any(s => s.Distance(p) < thick) == true || castle?.Ring.Contains(p) == true || _quay?.Distance(p) < Quay.Apron + 1 || _plan.Plots.Any(q => q.Area.Distance(p) < thick + 1) || _plan.Bridges.Any(q => q.Area.Distance(p) < thick + 1);
        var ends = new List<Vector2>();
        if (gaps)
        {
            var whole = spans.ToList();
            spans.Clear();
            foreach (var (from, to) in whole)
            {
                int steps = Math.Max(1, (int)(Vector2.Distance(from, to) * 2));
                Vector2 At(int k) => Vector2.Lerp(from, to, k / (float)steps);
                for (int k = 0; k <= steps; k++)
                {
                    int begin = k;
                    while (k <= steps && !InTheWay(At(k))) k++;
                    // A stump shorter than this is not worth building.
                    if (k - 1 - begin >= Math.Min(steps, 4))
                    {
                        spans.Add((At(begin), At(k - 1)));
                        if (begin > 0) ends.Add(At(begin));
                        if (k <= steps) ends.Add(At(k - 1));
                    }
                    if (k > steps) break;
                    begin = k;
                    while (k < steps && InTheWay(At(k + 1))) k++;
                    var middle = (At(begin) + At(k)) / 2;
                    if (!trouble.Any(p => Vector2.Distance(p, middle) < 8)) trouble.Add(middle);
                }
            }
        }
        else for (int i = 0; i < spans.Count; i++)
        {
            var (from, to) = spans[i];
            int steps = Math.Max(1, (int)Vector2.Distance(from, to));
            for (int k = 0; k <= steps; k++)
            {
                var p = Vector2.Lerp(from, to, k / (float)steps);
                if (InTheWay(p)) { trouble.Add(p); break; }
            }
            for (int j = i + 2; j < spans.Count; j++)
                if ((i != 0 || j != spans.Count - 1) && Cut(from, to, spans[j].From, spans[j].To)) trouble.Add(from);
        }
        foreach (var gate in nodes.Select(n => n.Gate).OfType<WallGate>())
            if (!gaps && Obstructed(gate)) trouble.Add(gate.Area.Center);
        if (trouble.Count > 0 && !gaps) return null;

        // Towers spread evenly between gates and move to a corner if there is one nearby. Whatever corners are left get a joint.
        var towers = new List<Obb>();
        var joints = new List<Vector2>();
        int start = Math.Max(nodes.FindIndex(n => n.Gate is not null), 0);
        for (int done = 0; done < nodes.Count;)
        {
            int here = (start + done) % nodes.Count, count = 1;
            while (count < nodes.Count && nodes[(here + count) % nodes.Count].Gate is null) count++;
            // From one gate to the next, or all the way around.
            var stretch = new Polyline([nodes[here].Out, .. Enumerable.Range(1, count).Select(k => nodes[(here + k) % nodes.Count].In)]);
            var bends = new List<(float Along, Vector2 At)>();
            for (int k = 1; k < count; k++) bends.Add((stretch.Closest(nodes[(here + k) % nodes.Count].In).Along, nodes[(here + k) % nodes.Count].In));
            bool open = nodes[here].Gate is not null;
            int wanted = (int)MathF.Round(stretch.Length / plan.Spacing) - (open ? 1 : 0);
            if (!open) { wanted = Math.Max(wanted, 3); bends.Insert(0, (0, nodes[here].Out)); }
            var used = new HashSet<Vector2>();
            if (plan.EveryCorner)
            {
                foreach (var (along, at) in bends)
                    if (Tower(at, Facing(stretch, along)) is { } corner) { towers.Add(corner); used.Add(at); }
                // More of them only where two corners are far apart.
                float[] fixed_ = [0, .. bends.Select(b => b.Along), stretch.Length];
                for (int k = 1; k < fixed_.Length; k++)
                    for (int part = 1, parts = (int)((fixed_[k] - fixed_[k - 1]) / plan.Spacing + 0.35f); part < parts; part++)
                        if (fixed_[k - 1] + (fixed_[k] - fixed_[k - 1]) * part / parts is var between && Tower(stretch.At(between).Position, Facing(stretch, between)) is { } extra) towers.Add(extra);
                wanted = 0;
            }
            for (int t = open ? 1 : 0; t <= wanted - (open ? 0 : 1) && wanted > 0; t++)
            {
                float step = stretch.Length / (open ? wanted + 1 : wanted), at = t * step;
                var bend = bends.Where(b => MathF.Abs(b.Along - at) < step * 0.42f && !used.Contains(b.At)).OrderBy(b => MathF.Abs(b.Along - at)).Select(b => ((float, Vector2)?)b).FirstOrDefault();
                var (along, spot) = bend ?? (at, stretch.At(at).Position);
                if (Tower(spot, Facing(stretch, along)) is not { } tower) continue;
                towers.Add(tower);
                used.Add(spot);
            }
            joints.AddRange(bends.Select(b => b.At).Where(p => !used.Contains(p) && (!gaps || spans.Any(s => s.From == p || s.To == p))));
            done += count;
        }
        joints.AddRange(ends);
        var gates = nodes.Select(n => n.Gate).OfType<WallGate>().ToList();
        return new Rampart(kind, plan.Height, new Polygon([.. nodes.SelectMany(n => n.Gate is null ? new[] { n.In } : [n.In, n.Out])]), [.. spans.Where(s => Vector2.Distance(s.From, s.To) > 0.05f)], gates, towers, joints);

        // Null if the line passes at too sharp an angle.
        WallGate? GateAt(Crossing c)
        {
            Vector2 wall = ring.At(c.Along).Tangent, across = new(-c.Tangent.Y, c.Tangent.X);
            if (Vector2.Dot(wall, across) < 0) across = -across;
            if (Vector2.Dot(wall, across) < 0.5f) return null;
            return new WallGate(c.Kind, new Obb(c.At, new Vector2(c.Half, Rampart.GateDepth(kind, c.Kind)), MathF.Atan2(-across.Y, across.X)), c.Passage);
        }

        bool Obstructed(WallGate gate)
        {
            var box = gate.Area.Grow(0.8f);
            return box.Corners().Any(p => !_terrain.Inside(p, 0.5f)) || _plan.Plots.Any(p => p.Area.Overlaps(box)) || _plan.Bridges.Any(b => b.Area.Overlaps(box)) || _plan.Ponds.Any(w => w.Shore.Touches(box, 0.5f))
                || gate.Kind != GateKind.Water && _plan.Watercourses.Any(w => w.Touches(box, 0.3f)) || gate.Kind == GateKind.Water && (ToRoad(gate.Left) < 1 || ToRoad(gate.Right) < 1);
        }

        void Cross(Polyline road, GateKind gate, float passage)
        {
            bool? before = null;
            for (float s = 0; s <= road.Length; s += 0.5f)
            {
                var (p, t) = road.At(s);
                bool now = area.Contains(p);
                if (before is { } was && was != now) crossings.Add(new Crossing(gate, road, p, t, ring.Closest(p).Along, passage / 2 + Rampart.Jamb(kind, gate), passage));
                before = now;
            }
        }

        // Halfway between the two walls that meet there.
        static Vector2 Facing(Polyline line, float along)
        {
            Vector2 a = line.At(MathF.Max(along - 0.6f, 0)).Position, b = line.At(MathF.Min(along + 0.6f, line.Length)).Position, d = Vector2.Normalize(b - a);
            return new Vector2(-d.Y, d.X);
        }

        Obb? Tower(Vector2 at, Vector2 facing)
        {
            float half = Rampart.TowerHalf(kind);
            var spot = new Obb(at + facing * Rampart.TowerOut(kind), new Vector2(half), MathF.Atan2(facing.X, facing.Y));
            var room = spot.Grow(0.6f);
            bool free = room.Corners().Append(spot.Center).All(p => _terrain.Inside(p, 1) && ToRoad(p) > 0.4f && _plan.ToWater(p) > 0.4f && !(_quay?.Distance(p) < Quay.Apron + 1)) && !_plan.Plots.Any(p => p.Area.Overlaps(room))
                && !_plan.Bridges.Any(b => b.Area.Overlaps(room)) && !nodes.Any(n => n.Gate?.Area.Overlaps(room) == true) && !towers.Any(t => t.Grow(3).Overlaps(room));
            // On a steep bank its inner side would hang in the air.
            return free && spot.Corners().All(p => _terrain.HeightAt(p) > _terrain.HeightAt(at) - 1.9f) ? spot : null;
        }

    }

    private static bool Cut(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        static float Side(Vector2 p, Vector2 q, Vector2 r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        return Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0;
    }

    /// <summary>Walls step up and down hills panel by panel, and stay upright.</summary>
    private void PlaceWall()
    {
        DropHangingTowers();
        if (_plan.Rampart is { } city) PlaceWall(city, false);
        if (_plan.Castle is { Wall: { } own } castle)
        {
            _plan.Castle = castle with { Wall = own with { Buttresses = Buttresses(own) } };
            PlaceWall(_plan.Castle.Wall, true);
        }
    }

    /// <summary>Evenly spread along each stretch of the castle's wall that nothing else stands against.</summary>
    private List<Obb> Buttresses(Rampart wall)
    {
        var found = new List<Obb>();
        if (_recipe.Buttresses <= 0) return found;
        float half = Rampart.Thickness(wall.Kind) / 2;
        var others = wall.Towers.Concat(wall.Gates.Select(g => g.Area)).ToList();
        foreach (var (from, to) in wall.Runs)
        {
            var run = Rampart.Box(from, to, half);
            Obb At(float x) => new(run.ToWorld(x, half + Rampart.ButtressReach / 2), new Vector2(Rampart.ButtressHalf, Rampart.ButtressReach / 2), run.Yaw);
            bool Free(float x) => At(x) is var area && !others.Any(o => o.Grow(0.4f).Overlaps(area));
            float low = -run.Half.X + Rampart.ButtressHalf + 0.4f, high = -low;
            while (low < high && !Free(low)) low += 0.1f;
            while (low < high && !Free(high)) high -= 0.1f;
            int count = (int)MathF.Round((high - low) * _recipe.Buttresses / 10);
            for (int i = 0; i < count; i++)
            {
                var area = At(low + (high - low) * (i + 0.5f) / count);
                // Not in the moat, on a road, over a drop, or where the city wall arrives.
                float ground = _terrain.HeightAt(area.ToWorld(0, -area.Half.Y));
                if (area.Corners().All(p => _plan.ToWater(p) > 0.3f && ToRoad(p) > 0.3f && _terrain.HeightAt(p) > ground - 1.6f) && _plan.Rampart?.Solids().Any(s => s.Grow(0.3f).Overlaps(area)) != true) found.Add(area);
            }
        }
        return found;
    }

    private void PlaceWall(Rampart wall, bool castle)
    {
        static Quaternion Turn(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
        void Put(int model, Vector2 at, float height, float yaw, float stretch = 1) => _plan.Instances.Add(new Instance(model, new Vector3(at.X, height, at.Y), Turn(yaw), new Vector3(stretch, 1, 1)));
        int number = 0;
        var walk = new List<(Vector2 From, Vector2 To, float Height)>();
        // Next to a gatehouse a wall goes on into its solid sides; elsewhere a joint covers the corner between them.
        bool Solid(WallGate g) => g.Kind == GateKind.Street && (wall.Kind is CityWall.Ashlar or CityWall.Brick);
        var solid = wall.Gates.Where(Solid).SelectMany(g => new[] { g.Left, g.Right }).ToHashSet();
        foreach (var (start, end) in wall.Runs)
        {
            var way = Vector2.Normalize(end - start) * 0.7f;
            Vector2 from = solid.Contains(start) ? start - way : start, to = solid.Contains(end) ? end + way : end;
            float length = Vector2.Distance(from, to), yaw = Rampart.Box(from, to, 1).Yaw;
            // Brick panels have small buttresses of their own here and there, which would crowd the large ones.
            bool plain = castle && wall.Kind == CityWall.Brick && wall.Buttresses.Count > 0;
            int count = Math.Max(1, (int)MathF.Round(length / Rampart.PanelLength));
            for (int i = 0; i < count; i++)
            {
                Vector2 a = Vector2.Lerp(from, to, i / (float)count), b = Vector2.Lerp(from, to, (i + 1f) / count);
                walk.Add((a, b, (_terrain.HeightAt(a) + _terrain.HeightAt(b)) / 2));
                Put(_catalog.WallPanel(plain || Noise.Hash(number, 3, _seed) < 0.5f ? 0 : 1, castle), (a + b) / 2, (_terrain.HeightAt(a) + _terrain.HeightAt(b)) / 2, yaw, length / count / Rampart.PanelLength);
                number++;
            }
        }
        if (wall.Kind == CityWall.Palisade) JoinWalk(wall, walk, castle);
        // An earthwork is too thick for its corners to look the same from all sides, and its gates are solid enough to end at.
        bool earthwork = wall.Kind == CityWall.Timber, hanging = _recipe.Machicolations && RampartMesher.HasCorbels(wall.Kind);
        foreach (var joint in earthwork ? wall.Joints : wall.Joints.Concat(wall.Gates.Where(g => !Solid(g)).SelectMany(g => new[] { g.Left, g.Right }))) Put(_catalog.WallJoint(castle), joint, _terrain.HeightAt(joint), earthwork || hanging ? Outwards(joint) : 0);
        float Outwards(Vector2 corner)
        {
            var sum = Vector2.Zero;
            foreach (var (from, to) in wall.Runs) if (Vector2.Distance(from, corner) < 0.1f || Vector2.Distance(to, corner) < 0.1f) sum += Rampart.Box(from, to, 1).AxisZ;
            return MathF.Atan2(sum.X, sum.Y);
        }
        foreach (var buttress in wall.Buttresses)
        {
            var foot = buttress.ToWorld(0, -buttress.Half.Y - Rampart.Thickness(wall.Kind) / 2);
            Put(_catalog.Buttress(), foot, _terrain.HeightAt(foot), buttress.Yaw);
        }
        if (hanging) foreach (var (at, yaw) in Bartizans(wall)) Put(_catalog.Bartizan(castle), at, _terrain.HeightAt(at), yaw);
        foreach (var tower in wall.Towers)
        {
            var foot = tower.ToWorld(0, -Rampart.TowerOut(wall.Kind));
            Put(_catalog.WallTower(castle), foot, _terrain.HeightAt(foot), tower.Yaw);
            if (wall.Kind == CityWall.Palisade) Put(_catalog.WallJoint(castle), foot, _terrain.HeightAt(foot), 0); // it stands behind the logs, not in them
        }
        foreach (var gate in wall.Gates)
        {
            if (gate.Kind != GateKind.Water) { Put(_catalog.WallGate(gate.Kind, gate.Passage, castle), gate.Area.Center, _terrain.HeightAt(gate.Area.Center), gate.Area.Yaw); continue; }
            float bank = (_terrain.HeightAt(gate.Left) + _terrain.HeightAt(gate.Right)) / 2;
            var stream = _plan.Watercourses.MinBy(w => w.Closest(gate.Area.Center).Distance)!;
            // In steps, so that several gates can share a model.
            Put(_catalog.WaterGate(gate.Passage, MathF.Round((bank - stream.LevelNear(gate.Area.Center)) * 4) / 4, castle), gate.Area.Center, bank, gate.Area.Yaw);
        }
    }

    /// <summary>One in the middle of every long stretch between towers and gates.</summary>
    private static List<(Vector2 At, float Yaw)> Bartizans(Rampart wall)
    {
        const float least = 13;
        var found = new List<(Vector2, float)>();
        var others = wall.Towers.Concat(wall.Gates.Select(g => g.Area)).ToList();
        foreach (var (from, to) in wall.Runs)
        {
            float length = Vector2.Distance(from, to), free = 0;
            for (float s = 0; s <= length + 0.5f; s += 0.5f)
            {
                var p = Vector2.Lerp(from, to, MathF.Min(s / length, 1));
                bool end = s + 0.5f > length + 0.5f || others.Any(o => o.Grow(0.3f).Contains(p));
                if (!end) continue;
                if (s - free >= least) found.Add((Vector2.Lerp(from, to, (free + s) / 2 / length), Rampart.Box(from, to, 1).Yaw));
                free = s;
            }
        }
        return found;
    }

    /// <summary>Makes one walk of the pieces behind the panels, so that nothing falls through at a bend and nobody gets stuck at a ledge.</summary>
    private void JoinWalk(Rampart wall, List<(Vector2 From, Vector2 To, float Height)> panels, bool castle)
    {
        const float rise = 0.24f, tread = 0.3f;
        float up = RampartMesher.WalkHeight(wall.Height);
        for (int i = 0; i < panels.Count; i++)
        {
            var before = panels[i];
            int next = panels.FindIndex(p => Vector2.Distance(p.From, before.To) < 0.05f);
            if (next < 0) continue; // a gate or a gap
            var after = panels[next];
            Obb a = Rampart.Box(before.From, before.To, 1), b = Rampart.Box(after.From, after.To, 1);
            float drop = after.Height - before.Height, high = MathF.Max(before.Height, after.Height), low = MathF.Min(before.Height, after.Height);
            // The walk is on the side of -Z, so it opens where the wall turns towards +Z.
            bool open = Vector2.Dot(a.AxisX, b.AxisZ) < -0.02f;
            if (open)
            {
                var inwards = -Vector2.Normalize(a.AxisZ + b.AxisZ);
                _plan.Instances.Add(new Instance(_catalog.WalkLanding(castle), new Vector3(before.To.X, high + 0.012f + up, before.To.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-inwards.X, -inwards.Y)), Vector3.One));
            }
            if (high - low < 0.03f) continue;
            // Steps stand on the lower side. A turned block would face out of town, so before the ledge it is mirrored by moving it.
            var (lower, side) = drop > 0 ? (a, -1) : (b, 1);
            void Block(float from, float length, float top)
            {
                var foot = before.To + lower.AxisX * (side > 0 ? from : -from - length);
                _plan.Instances.Add(new Instance(_catalog.WalkStep(), new Vector3(foot.X, top + up, foot.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, lower.Yaw), new Vector3(length, top - low + 0.02f, 1)));
            }
            // The steps begin where the landing ends, or on the inside of a bend where the boards of the higher panel do.
            float edge = high - low <= rise ? 0.05f : 0.05f + RampartMesher.WalkDepth * (open ? MathF.Sqrt((1 + Vector2.Dot(a.AxisX, b.AxisX)) / 2) : MathF.Abs(Vector2.Dot(a.AxisX, b.AxisZ)));
            Block(0, edge, high - 0.004f);
            int steps = (int)MathF.Ceiling((high - low) / rise) - 1;
            for (int k = 1; k <= steps; k++) Block(edge + (steps - k) * tread, tread, low + (high - low) * k / (steps + 1));
        }
    }
}
