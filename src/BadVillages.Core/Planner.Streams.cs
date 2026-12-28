using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// Streams, the bridges over them and the mill beside them. The order matters: the stream first shapes its valley, then
/// roads are graded and so dip into it, crossings are made level, and only at the end the channel is cut.
/// </summary>
public sealed partial class Planner
{
    private const float StreamDepth = 0.9f, BankHeight = 0.55f, BridgeClearance = 1.25f, LongestBridge = 26;

    /// <summary>Ponds a stream runs through get their level from it.</summary>
    private readonly Dictionary<SketchShape, float> _pondLevels = [];
    /// <summary>Stretches of road that cross water on solid ground, because a bridge would not work there.</summary>
    private readonly List<(Polyline Road, float Width)> _dams = [];
    private bool _channelsCut;

    /// <summary>Lets every stream fall from its higher end to its lower one and eases the land down to it.</summary>
    private void ShapeStreams()
    {
        var shapes = _plan.Sketch.Of(SketchKind.Stream).ToList();
        if (shapes.Count == 0) return;
        if (_terrain.LandStep > _recipe.StreamWidth * 0.45f)
        {
            _plan.Notes.Add($"The land has only one height every {_terrain.LandStep:0.#} m, too few for a stream of {_recipe.StreamWidth:0.#} m.");
            return;
        }
        var ponds = Pools().Select(s => (Shape: s, Shore: s.ToArea())).ToList();
        foreach (var shape in shapes)
        {
            var line = Course(shape);
            float beside = _recipe.StreamWidth / 2 + 1.5f;
            // Flowing water needs a direction.
            if (!line.IsLoop && EndLevel(line, false) < EndLevel(line, true)) line = new Polyline([.. line.Points.Reverse()]);
            int n = line.Points.Length;
            var levels = new float[n];
            var tops = new float[n];
            float now = Held(line.Points[0]) ?? float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var sides = Across(line, i, beside).Select(_terrain.HeightAt).ToList();
                tops[i] = Across(line, i, beside + 4).Select(_terrain.HeightAt).Max();
                now = levels[i] = MathF.Min(now, sides.Min() - BankHeight);
            }
            var fixedLevels = new float?[n];
            for (int i = 0; i < n; i++)
            {
                if (_plan.Watercourses.Any(w => w.Distance(line.Points[i]) < 0)) fixedLevels[i] = Held(line.Points[i]);
                if (_sea?.Distance(line.Points[i]) < 0) { fixedLevels[i] = _sea.Level; continue; }
                var pond = ponds.FirstOrDefault(w => w.Shore.Contains(line.Points[i]));
                if (pond.Shape is null) continue;
                int end = i;
                while (end + 1 < n && pond.Shore.Contains(line.Points[end + 1])) end++;
                if (!_pondLevels.TryGetValue(pond.Shape, out float level))
                    _pondLevels[pond.Shape] = level = MathF.Max(_sea?.Level ?? float.MinValue, MathF.Min(levels[end], Shore(pond.Shore).Min(_terrain.HeightAt) - 0.3f));
                for (; i <= end; i++) fixedLevels[i] = level;
                i = end;
            }
            if (line.IsLoop) Array.Fill(levels, MathF.Max(levels.Min(), _sea?.Level ?? float.MinValue)); // a moat stands still
            else
            {
                var falling = levels.ToArray();
                for (int i = 0; i < n; i++) levels[i] = Enumerable.Range(i - 4, 9).Average(k => falling[Math.Clamp(k, 0, n - 1)]);
                // Down to what it flows into, never below it on the way there, never above it afterwards.
                float ceiling = float.MaxValue, floor = _sea?.Level ?? float.MinValue;
                for (int i = 0; i < n; i++) { if (fixedLevels[i] is { } l) ceiling = MathF.Min(ceiling, l); levels[i] = MathF.Min(levels[i], ceiling); }
                for (int i = n - 1; i >= 0; i--) { if (fixedLevels[i] is { } l) floor = MathF.Max(floor, l); levels[i] = MathF.Max(levels[i], floor); }
            }
            var stream = new Watercourse(line, levels, _recipe.StreamWidth);
            _plan.Watercourses.Add(stream);

            // High banks need a wider valley.
            var fades = Enumerable.Range(0, n).Select(i => MathF.Max(4, (tops[i] - levels[i]) * 2.2f)).ToArray();
            fades = [.. Enumerable.Range(0, n).Select(i => Enumerable.Range(i - 5, 11).Average(k => fades[Math.Clamp(k, 0, n - 1)]))];
            float widest = fades.Max();
            _terrain.Edit((p, h) =>
            {
                var (distance, along) = stream.Closest(p);
                distance -= stream.Width / 2;
                if (distance > widest) return h;
                float fade = fades[Math.Clamp((int)MathF.Round(along / line.Length * (n - 1)), 0, n - 1)];
                return h + (stream.LevelAt(along) + BankHeight - h) * Curve.Smooth(fade, 0.8f, distance) * (_sea is null ? 1 : Curve.Smooth(-1, 5, _sea.Distance(p)));
            });
        }

        float? Held(Vector2 p)
        {
            if (_sea?.Distance(p) < 0) return _sea.Level;
            foreach (var w in _plan.Watercourses) if (w.Closest(p) is var (d, along) && d < w.Width / 2) return w.LevelAt(along);
            foreach (var (shape, shore) in ponds) if (_pondLevels.TryGetValue(shape, out float level) && shore.Contains(p)) return level;
            return null;
        }

        float EndLevel(Polyline line, bool last)
        {
            var points = last ? line.Points[^Math.Min(5, line.Points.Length)..] : line.Points[..Math.Min(5, line.Points.Length)];
            return Held(last ? points[^1] : points[0]) ?? MathF.Max(_sea?.Level ?? float.MinValue, points.Average(_terrain.HeightAt) - BankHeight);
        }
    }

    /// <summary>The drawn line, calmed down so that banks do not fold over in sharp corners, and led off the land where it ends at the border.</summary>
    private Polyline Course(SketchShape shape)
    {
        var points = shape.ToLine().Points.ToList();
        int last = points.Count - 1;
        for (int pass = 0; pass < 6; pass++)
        {
            var before = points.ToArray();
            for (int i = 1; i < last; i++) points[i] = (before[i - 1] + 2 * before[i] + before[i + 1]) / 4;
            if (shape.IsLoop) points[0] = points[last] = (before[last - 1] + 2 * before[0] + before[1]) / 4;
        }
        if (!shape.IsLoop)
        {
            float beyond = _recipe.StreamWidth + 4;
            if (!_terrain.Inside(points[0], 1.5f)) points.Insert(0, points[0] + Vector2.Normalize(points[0] - points[1]) * beyond);
            if (!_terrain.Inside(points[^1], 1.5f)) points.Add(points[^1] + Vector2.Normalize(points[^1] - points[^2]) * beyond);
        }
        var line = new Polyline(points);
        int n = Math.Max(shape.IsLoop ? 4 : 2, (int)MathF.Round(line.Length / 2));
        var even = Enumerable.Range(0, n + 1).Select(i => line.At(line.Length * i / n).Position).ToArray();
        if (shape.IsLoop) even[^1] = even[0];
        return new Polyline(even);
    }

    /// <summary>The middle of a line and a spot on either side.</summary>
    private static Vector2[] Across(Polyline line, int point, float reach)
    {
        var (p, t) = line.At(line.Length * point / (line.Points.Length - 1));
        var side = new Vector2(-t.Y, t.X) * reach;
        return [p, p + side, p - side];
    }

    /// <summary>Finds every place where a road meets a stream and puts a level bridge there.</summary>
    private void BridgeStreams()
    {
        if (_plan.Watercourses.Count == 0) return;
        var ponds = Pools().Select(s => s.ToArea()).ToList();
        bool blocked = false;
        foreach (var street in _plan.Streets) Cross(street, _recipe.StreetWidth, _style.Bridge);
        foreach (var track in _plan.Tracks) Cross(track, _plan.LaneWidth, BridgeKind.Timber);
        // A dam next to a bridge would fill the channel under it, so that crossing becomes solid too.
        while (_plan.Bridges.FirstOrDefault(b => _dams.Any(d => b.Area.Samples(1).Any(p => d.Road.Closest(p).Distance < d.Width / 2 + 0.6f))) is { } buried)
        {
            _plan.Bridges.Remove(buried);
            _dams.Add((new Polyline([buried.Area.ToWorld(0, -buried.Area.Half.Y), buried.Area.ToWorld(0, buried.Area.Half.Y)]), buried.Area.Half.X * 2 - 1));
            blocked = true;
        }
        if (blocked) _plan.Notes.Add("A road runs along the stream or ends in it. It gets solid ground there instead of a bridge.");

        void Cross(Polyline road, float width, BridgeKind kind)
        {
            const float step = 0.5f;
            int n = Math.Max(1, (int)(road.Length / step));
            bool Near(int i)
            {
                var (p, t) = road.At(road.Length * i / n);
                var side = new Vector2(-t.Y, t.X) * width / 2;
                return _plan.Watercourses.Any(w => w.Distance(p) < 1 || w.Distance(p + side) < 1 || w.Distance(p - side) < 1);
            }
            var wet = Enumerable.Range(0, n + 1).Select(Near).ToArray();
            // Start counting on dry ground, so that no crossing is cut in two where a ring closes.
            int first = road.IsLoop ? Math.Max(0, Array.IndexOf(wet, false)) : 0;
            for (int k = 0; k <= n; k++)
            {
                if (!wet[(first + k) % (n + 1)]) continue;
                int end = k;
                for (int ahead = k; ahead <= Math.Min(n, end + 6); ahead++) if (wet[(first + ahead) % (n + 1)]) end = ahead;
                Bridge(road, width, kind, (first + k) * road.Length / n - 0.8f, (first + end) * road.Length / n + 0.8f);
                k = end;
            }
        }

        void Bridge(Polyline road, float width, BridgeKind kind, float from, float to)
        {
            Vector2 At(float s) => road.At(road.IsLoop ? (s % road.Length + road.Length) % road.Length : s).Position;
            Vector2 a = At(from), b = At(to), way = b - a;
            float length = MathF.Ceiling(way.Length() * 2) / 2;
            var area = new Obb((a + b) / 2, new Vector2(width / 2 + 0.5f, length / 2), MathF.Atan2(way.X, way.Y));
            var chord = new Polyline([a, b]);
            int samples = Math.Max(2, (int)(to - from));
            var inner = Enumerable.Range(0, samples + 1).Select(i => At(from + (to - from) * i / samples)).ToList();
            // A road that only brushes the stream needs firm ground, not a bridge.
            bool brushes = inner.All(p => _plan.Watercourses.All(w => w.Distance(p) > 0));
            bool ends = !road.IsLoop && (from < 0 || to > road.Length);
            if (brushes || ends || length > LongestBridge || length < 2 || inner.Any(p => chord.Closest(p).Distance > 1.5f) || _plan.Bridges.Any(o => o.Area.Grow(4).Overlaps(area)) || area.Corners().Any(p => !_terrain.Inside(p, 0)) || ponds.Any(w => w.Touches(area, 0.5f)))
            {
                _dams.Add((new Polyline(inner), width));
                blocked |= !brushes;
                return;
            }
            float level = area.Samples(1).Max(p => _plan.Watercourses.MinBy(w => w.Closest(p).Distance)!.LevelNear(p));
            float before = (_terrain.HeightAt(a) + _terrain.HeightAt(b)) / 2, deck = MathF.Max(before, level + BridgeClearance);
            float fade = MathF.Max(8, (deck - MathF.Min(_terrain.HeightAt(a), _terrain.HeightAt(b))) * 7), core = width / 2 + 0.9f;
            _terrain.Edit((p, h) =>
            {
                float away = area.Distance(p);
                return away > fade ? h : h + (deck - h) * Curve.Smooth(fade, 0.8f, away) * Curve.Smooth(core + 4, core, road.Closest(p).Distance)
                    * _plan.Bridges.Select(o => Curve.Smooth(0.5f, 4, o.Area.Distance(p))).DefaultIfEmpty(1).Min();
            });
            _plan.Bridges.Add(new Bridge(area, deck, kind));
        }
    }

    /// <summary>Yards, lanes and other streams may have moved the ground at the ends of a bridge a little.</summary>
    private void MeetBridges()
    {
        foreach (var b in _plan.Bridges)
            _terrain.Edit((p, h) =>
            {
                if (b.Area.Distance(p) > 3.5f) return h;
                var local = b.Area.ToLocal(p);
                var off = Vector2.Max(new Vector2(MathF.Abs(local.X) - b.Area.Half.X + 0.3f, MathF.Abs(MathF.Abs(local.Y) - b.Area.Half.Y) - 0.6f), Vector2.Zero);
                return h + (b.Deck - h) * Curve.Smooth(2.8f, 0.4f, off.Length()) * Curve.Smooth(0.4f, 1.2f, _plan.ToWater(p));
            });
    }

    /// <summary>Now that the ground is final, every bridge gets feet that reach it.</summary>
    private void BuildBridges()
    {
        for (int i = 0; i < _plan.Bridges.Count; i++)
        {
            var b = _plan.Bridges[i];
            float drop = b.Deck - _terrain.RangeIn(b.Area.Grow(0.3f)).Min + 0.4f;
            _plan.Bridges[i] = b with { Model = _catalog.Bridge(b.Kind, b.Area.Half.X * 2, b.Area.Half.Y * 2, MathF.Max(2.5f, MathF.Ceiling(drop * 2) / 2)) };
        }
    }

    private void CutChannels()
    {
        _channelsCut = true;
        if (_plan.Watercourses.Count == 0) return;
        foreach (var stream in _plan.Watercourses)
            _terrain.Edit((p, h) =>
            {
                var (distance, along) = stream.Closest(p);
                distance += -stream.Width / 2 + Noise.Value(p.X / 3.1f, p.Y / 3.1f, _seed + 640) * 0.25f;
                if (distance > 3) return h;
                float level = stream.LevelAt(along);
                bool pond = _plan.Ponds.Any(w => w.Shore.Distance(p, 2) < 0.4f) || _sea?.Distance(p) < 3;
                float bed = level + 0.3f - (0.3f + StreamDepth) * Curve.Smooth(0.9f, -1.4f, distance) + MathF.Max(0, distance) * 1.2f;
                float cut = MathF.Min(h, bed);
                // Where a road took the bank down, it comes back up.
                if (distance > 0.2f && !pond && !_plan.Watercourses.Any(w => w != stream && w.Distance(p) < 0.5f)) cut = MathF.Max(cut, MathF.Min(bed, level + 0.2f));
                return h + (cut - h) * Dry(p);
            });

        // 0 on a dam, 1 away from it.
        float Dry(Vector2 p) => _dams.Count == 0 ? 1 : _dams.Min(d => Curve.Smooth(0.6f, 2.6f, d.Road.Closest(p).Distance - d.Width / 2));
    }

    /// <summary>Like ponds, streams give way if the ground beside them ended up lower than planned.</summary>
    private void SettleStreams()
    {
        for (int k = _plan.Watercourses.Count - 1; k >= 0; k--)
        {
            var stream = _plan.Watercourses[k];
            int n = stream.Levels.Length;
            float now = float.MaxValue;
            int inside = 0, wet = 0;
            var levels = new float[n];
            for (int i = 0; i < n; i++)
            {
                now = MathF.Min(now, stream.Levels[i]);
                foreach (var p in Across(stream.Line, i, stream.Width / 2 + 1.1f).Skip(1))
                    if (_terrain.Inside(p, 1) && !(_sea?.Distance(p) < 5) && !_plan.Ponds.Any(w => w.Shore.Distance(p, 5) < 2) && !_plan.Watercourses.Any(w => w.Distance(p) < 1)) now = MathF.Min(now, _terrain.HeightAt(p) - 0.04f);
                if (_sea is not null) now = MathF.Max(now, _sea.Level);
                levels[i] = now;
                if (!_terrain.Inside(stream.Line.Points[i], 12)) continue;
                inside++;
                if (_terrain.HeightAt(stream.Line.Points[i]) < now) wet++;
            }
            if (stream.Line.IsLoop) Array.Fill(levels, now);
            stream.Levels = levels;
            if (wet * 2 >= inside) continue;
            _plan.Watercourses.RemoveAt(k);
            _plan.Notes.Add("A stream could not be dug here.");
        }
    }

    // ---------------------------------------------------------------- the mill

    /// <summary>A mill with its back to a straight piece of stream, on the side a street can be reached from.</summary>
    private bool PlaceWatermill()
    {
        if (_plan.Watercourses.Count == 0 || _plan.Streets.Count == 0) return false;
        var plan = _catalog.Models[_catalog.Watermill].Plan!;
        var half = new Vector2(plan.Half.X + 1.5f, plan.Half.Y + 3);
        var heart = Heart();
        var spots = new List<(float Cost, Obb Area)>();
        // The water around a fortress stands still, and soldiers keep the far bank clear.
        foreach (var stream in _plan.Watercourses.Where(w => Garrisons.Count == 0 || !w.Line.IsLoop))
            for (float s = 10; s < stream.Line.Length - 10; s += 3)
                foreach (int side in (int[])[1, -1])
                {
                    var p = stream.Line.At(s).Position;
                    var t = Vector2.Normalize(stream.Line.At(s + 4.5f).Position - stream.Line.At(s - 4.5f).Position);
                    var away = new Vector2(-t.Y, t.X) * side;
                    var bends = Enumerable.Range(-3, 7).Select(k => Vector2.Dot(stream.Line.At(s + k * 1.5f).Position - p, away)).ToList();
                    if (bends.Max() - bends.Min() > 0.8f) continue;
                    var area = new Obb(p + away * (stream.Width / 2 + 1.1f + bends.Max() + half.Y), half, MathF.Atan2(away.X, away.Y));
                    if (WallTouches(area, 2)) continue;
                    if (area.Corners().Any(c => !_terrain.Inside(c, 4)) || _plan.Bridges.Any(o => o.Area.Grow(2.5f).Overlaps(area))) continue;
                    if (_plan.Commons.Any(g => g.Touches(area, 1)) || _plan.Ponds.Any(w => w.Shore.Touches(area, 2.5f)) || area.Samples(2).Any(q => _plan.ToWater(q) < 0.6f)) continue;
                    if (_plan.Streets.Any(r => r.Points.Any(q => area.Distance(q) < _recipe.StreetWidth / 2 + 2.5f)) || _plan.Tracks.Any(r => r.Points.Any(q => area.Distance(q) < _plan.LaneWidth / 2 + 1))) continue;
                    var front = area.ToWorld(0, half.Y + 0.5f);
                    var (street, distance, along) = _plan.Nearest(front);
                    var end = street.At(along).Position;
                    if (distance > 70 || Enumerable.Range(0, 21).Any(k => _plan.ToWater(Vector2.Lerp(front, end, k / 20f)) < 1.5f)) continue;
                    var (low, high) = _terrain.RangeIn(area);
                    if (high - low > 2.2f) continue;
                    spots.Add(((high - low) * 1.5f + MathF.Abs(distance - 14) * 0.08f + (heart is { } h && Vector2.Distance(h, area.Center) < 28 ? 1.5f : 0), area));
                }
        foreach (var (_, area) in spots.OrderBy(s => s.Cost).Take(14))
        {
            var front = area.ToWorld(0, half.Y + 0.5f);
            if (LayLane(front, _ => front, area.Contains) is not { } lane) continue;
            GradeRoad(lane, _plan.LaneWidth, []);
            _plan.Lane = lane;
            _plan.Tracks.Add(lane);
            _plan.Lanes.Add(lane);
            _plan.Plots.Add(new Plot(FreeId, PlotKind.Watermill, area));
            return true;
        }
        if (spots.Count > 0 || Garrisons.Count == 0 || _plan.Watercourses.Any(w => !w.Line.IsLoop)) _plan.Notes.Add("No room for a watermill on the stream. The mill stands on a hill instead.");
        return false;
    }

    /// <summary>The wheel hangs in the water behind the mill and turns the way the water pushes it.</summary>
    private void HangWheel(PlacedBuilding mill)
    {
        var f = mill.Footprint;
        var back = f.ToWorld(0, -f.Half.Y);
        // Away from the water, where only people put one, the mill has no wheel.
        if (_plan.Watercourses.MinBy(w => w.Closest(back).Distance) is not { } stream) return;
        var (distance, along) = stream.Closest(back);
        if (_recipe.ByHand && distance - stream.Width / 2 is < -0.5f or > 3) { _plan.Notes.Add("The watermill stands too far from its stream for a wheel. Move its back to the water."); return; }
        var hub = f.ToWorld(0, -f.Half.Y - (distance - stream.Width / 2) - BuildingMesher.WheelWidth / 2 - 0.3f);
        // Turning from X to Y, the lower half of the wheel moves towards +X.
        bool turned = Vector2.Dot(stream.Line.At(along).Tangent, f.AxisX) < 0;
        float y = stream.LevelAt(along) + BuildingMesher.WheelRadius - 0.35f;
        _plan.Instances.Add(new Instance(_catalog.Wheel(turned), new Vector3(hub.X, y, hub.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, f.Yaw + (turned ? MathF.PI : 0)), Vector3.One));
    }

    /// <summary>Bushes and a few trees along the banks.</summary>
    private void PlantBanks()
    {
        if (_recipe.Trees <= 0) return;
        var rng = Stream(620);
        foreach (var stream in _plan.Watercourses)
            for (float s = 2; s < stream.Line.Length; s += 2.5f)
                foreach (int side in (int[])[1, -1])
                {
                    float chance = rng.Value(), out_ = rng.Range(1.8f, 3.4f), turn = rng.Range(0, MathF.Tau), scale = rng.Range(0.6f, 1.05f);
                    if (chance > _recipe.Trees * 0.36f) continue;
                    var (p, t) = stream.Line.At(s);
                    p += new Vector2(-t.Y, t.X) * side * (stream.Width / 2 + out_);
                    if (_plan.ToWater(p) < 1.2f) continue;
                    if (chance < _recipe.Trees * 0.06f) Prop(_catalog.Models[_catalog.Trees[0]].Name, p, turn, new Vector2(1.2f), scale + 0.15f, new Vector2(0.35f));
                    else Prop("Bush", p, turn, new Vector2(1), scale);
                }
    }
}
