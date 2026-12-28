using System.Numerics;

namespace BadVillages.Core;

/// <summary>Draws the sketch for each village shape, looking for level ground and easy ways across the land.</summary>
internal sealed class Sketcher(VillageRecipe recipe, Terrain terrain, Rng rng)
{
    /// <summary>Metres between the points of a road. Enough to follow the land, few enough to edit by hand.</summary>
    private const float Spacing = 22;

    private readonly float _half = recipe.Size / 2, _verge = recipe.StreetWidth / 2 + 0.9f;
    private float Aversion => 160 * recipe.StreetBend;

    public Sketch Draw() => recipe.Shape switch
    {
        VillageShape.Crossroads => Crossroads(),
        VillageShape.Ring => Ring(),
        VillageShape.LongGreen => LongGreen(),
        VillageShape.Market => Market(),
        VillageShape.Shore => Shore(),
        VillageShape.Grod => Grod(),
        VillageShape.Port => Port(),
        VillageShape.Castle => CastleTown(),
        VillageShape.Fortress => Fortress(),
        _ => throw new ArgumentOutOfRangeException(nameof(recipe), recipe.Shape, "This shape has no sketch of its own."),
    };

    /// <summary>A sketch that gives the same road back, apart from a hand's width here and there.</summary>
    public static SketchShape Trace(Polyline road, SketchKind kind = SketchKind.Road, float spacing = Spacing * 0.6f)
    {
        int n = Math.Clamp((int)MathF.Round(road.Length / spacing), kind == SketchKind.Road ? 2 : 1, SketchShape.MostPoints - 1);
        return new SketchShape(kind, Enumerable.Range(0, n + 1).Select(i => road.At(road.Length * i / n).Position));
    }

    /// <summary>Two roads meeting in the middle. Sometimes the second one ends there.</summary>
    private Sketch Crossroads()
    {
        bool through = rng.Chance(0.7f);
        var (middle, angle, other) = Best(40, () =>
        {
            float a = rng.Range(0, MathF.PI);
            return (Off(0.12f), a, a + MathF.PI / 2 + rng.Signed() * 0.4f * recipe.StreetBend);
        }, t => Climb([.. from a in new[] { t.Item2, t.Item3, t.Item2 + MathF.PI, t.Item3 + MathF.PI } from d in new[] { 15f, 35, 55 } select t.Item1 + Direction(a) * d]));

        var arms = new List<List<Vector2>>();
        foreach (float a in new[] { angle, angle + MathF.PI, other, other + MathF.PI })
        {
            var start = middle + Direction(a) * 16;
            // Arms leave in their own direction and keep away from each other.
            var route = Way(start, Border(middle, Direction(a)), p => arms.Any(arm => arm.Any(q => Vector2.Distance(p, q) < 24)) ? 4 : 0);
            arms.Add([middle, .. route]);
        }
        var roads = new List<SketchShape> { new(SketchKind.Road, [.. Enumerable.Reverse(arms[1]), .. arms[0].Skip(1)]) };
        roads.Add(new(SketchKind.Road, through ? [.. Enumerable.Reverse(arms[3]), .. arms[2].Skip(1)] : arms[2]));
        return new Sketch(roads);
    }

    /// <summary>Houses all around a green, their fields spreading out behind them like a fan.</summary>
    private Sketch Ring()
    {
        // About two thirds of the homes should find room on the ring itself.
        float radius = Within(0.68f * recipe.Homes * (recipe.PlotWidth + recipe.Spacing) / MathF.Tau - _verge, 19, recipe.Size * 0.17f);
        const int n = 10;
        float turn = rng.Range(0, MathF.Tau), stretch = 1 + 0.35f * recipe.StreetBend * rng.Value();
        var bulge = Enumerable.Range(0, n).Select(_ => 1 + rng.Signed() * 0.13f * recipe.StreetBend).ToArray();
        Vector2 At(Vector2 centre, int i)
        {
            var d = Direction(MathF.Tau * i / n) * radius * bulge[i % n];
            return centre + Rotate(new Vector2(d.X * stretch, d.Y / stretch), turn);
        }
        var middle = Best(40, () => Off(0.14f), c => Climb([c, .. Enumerable.Range(0, n).Select(i => At(c, i)), .. Enumerable.Range(0, n).Select(i => c + (At(c, i) - c) * 1.8f)]));
        var ring = Enumerable.Range(0, n + 1).Select(i => At(middle, i % n)).ToList();
        var loop = new SketchShape(SketchKind.Road, ring);
        var shapes = new List<SketchShape> { loop };
        var inside = loop.ToLine();

        int first = rng.Index(n), ways = rng.Chance(0.5f) ? 3 : 2;
        foreach (int i in new[] { first, first + 4 + rng.Index(3), first + (rng.Chance(0.5f) ? 2 : 8) }.Take(ways))
        {
            var start = ring[i % n];
            var away = Vector2.Normalize(start - middle);
            var gate = start + away * 14;
            shapes.Add(new(SketchKind.Road, [start, .. Way(gate, Border(middle, away), p => inside.Closest(p).Distance < 16 || Vector2.Distance(p, middle) < radius ? 8 : 0)]));
        }
        float inset = (radius - _verge) / radius;
        shapes.Add(new(SketchKind.Green, ring.Take(n).Select(p => middle + (p - middle) * inset)));
        return new Sketch(shapes);
    }

    /// <summary>A paved square with a road around it, and streets leaving from the middle of its sides.</summary>
    private Sketch Market() => Market(null);

    /// <param name="castle">The hill a castle stands on, how far it reaches, and where the market lies below it.</param>
    private Sketch Market((Vector2 Middle, float Reach, Vector2 Market)? castle)
    {
        float length = Within(24 + 0.36f * recipe.Homes, 30, recipe.Size * 0.19f) / 2, width = length * rng.Range(0.68f, 0.84f), skew = rng.Signed() * 0.1f * recipe.StreetBend;
        Vector2 At(Vector2 middle, float turn, float x, float z) => middle + Rotate(new Vector2(x * length + z * width * skew, z * width), turn);
        // Rounded corners, and points along the sides that keep them straight.
        float cx = 1 - 3.5f / length, cz = 1 - 3.5f / width;
        (float X, float Z)[] rim = [(1, 0), (1, cz), (cx, 1), (0, 1), (-cx, 1), (-1, cz), (-1, 0), (-1, -cz), (-cx, -1), (0, -1), (cx, -1), (1, -cz)];
        // One way out would lead to the castle. The planner lays that one, to its gate.
        var (middle, turn) = castle is { } hill ? (hill.Market, MathF.Atan2(hill.Middle.Y - hill.Market.Y, hill.Middle.X - hill.Market.X)) : Best(40, () => (Off(0.08f), rng.Range(0, MathF.PI)), t =>
            Climb([t.Item1, .. rim.Select(p => At(t.Item1, t.Item2, p.X, p.Z)), .. rim.Select(p => At(t.Item1, t.Item2, p.X * 2, p.Z * 2))]));
        var loop = rim.Select(p => At(middle, turn, p.X, p.Z)).ToList();
        var around = new SketchShape(SketchKind.Road, [.. loop, loop[0]]);
        var shapes = new List<SketchShape> { around };
        var line = around.ToLine();
        // Three or four ways out, never two next to each other missing.
        int closed = castle is not null ? 0 : rng.Chance(0.35f) ? rng.Index(4) : -1;
        for (int i = 0; i < 4; i++)
        {
            if (i == closed) continue;
            var start = loop[i * 3];
            var away = Vector2.Normalize(start - middle);
            shapes.Add(new(SketchKind.Road, [start, .. Way(start + away * 12, Border(middle, away), p => line.Closest(p).Distance < 12 || Vector2.Distance(p, middle) < width ? 8 : castle is { } c && Vector2.Distance(p, c.Middle) < c.Reach ? 12 : 0)]));
        }
        // Lanes from one street to the next make a town of it, with yards back to back in between.
        float reach = MathF.Min(length + 2 * recipe.PlotDepth * 0.72f + recipe.StreetWidth, _half * 0.62f);
        if (recipe.Settlement == Settlement.Town && recipe.Homes >= 30 && reach > length + 34)
        {
            var arms = shapes.Skip(1).Select(s => s.ToLine()).Select(s => s.Points.FirstOrDefault(p => Vector2.Distance(p, middle) >= reach)).ToList();
            for (int i = 0; i < arms.Count; i++)
            {
                Vector2 a = arms[i] - middle, b = arms[(i + 1) % arms.Count] - middle;
                float from = MathF.Atan2(a.Y, a.X), sweep = MathF.Atan2(b.Y, b.X) - from;
                // The corners were listed one way around, so this is the way to the next street.
                while (sweep <= 0) sweep += MathF.Tau;
                if (sweep is < 0.6f or > 4) continue;
                if (castle is not null && ((turn - from) % MathF.Tau + MathF.Tau) % MathF.Tau < sweep) continue;
                int parts = Math.Max(2, (int)MathF.Round(sweep / 0.6f));
                var bulge = Enumerable.Range(0, parts).Select(_ => 1 + rng.Range(-0.2f, 0.3f) * recipe.StreetBend).ToArray();
                shapes.Add(new(SketchKind.Road, Enumerable.Range(0, parts + 1).Select(k => k == 0 ? arms[i] : k == parts ? arms[(i + 1) % arms.Count]
                    : middle + Direction(from + sweep * k / parts) * reach * bulge[k])));
            }
        }
        shapes.Add(new(SketchKind.Square, loop));
        return new Sketch(shapes);
    }

    /// <summary>A castle on the best hill there is, and a market town at its foot.</summary>
    private Sketch CastleTown()
    {
        var (radius, below) = recipe.Settlement switch { Settlement.Hamlet => (21f, 66f), Settlement.Town => (28f, 98f), _ => (24f, 82f) };
        float slope = Castle.SlopeOf(recipe.CastleHill), reach = MathF.Max(_half - radius * 1.1f - slope - 4, 0);
        // High ground, level enough to build on, with room for a town below.
        var (middle, market) = Best(120, () =>
        {
            var away = Direction(rng.Range(0, MathF.Tau));
            var at = away * MathF.Min(below * rng.Range(0.72f, 0.92f), reach / MathF.Max(MathF.Abs(away.X), MathF.Abs(away.Y)));
            return (at, at - Rotate(away, rng.Signed() * 0.3f) * below);
        }, t => Climb([t.Item1, .. Enumerable.Range(0, 8).Select(i => t.Item1 + Direction(i * MathF.PI / 4) * radius)]) * 0.3f + Climb([t.Item2, .. Enumerable.Range(0, 6).Select(i => t.Item2 + Direction(i * MathF.PI / 3) * 30)]) * 0.5f
            - (terrain.HeightAt(t.Item1) - terrain.HeightAt(t.Item2)) * 4 + Vector2.Distance(t.Item2, Vector2.Zero) * 0.1f);
        // Six corners, one side of them straight across the way up.
        float towards = MathF.Atan2(market.Y - middle.Y, market.X - middle.X);
        var corners = Enumerable.Range(0, 6).Select(i => middle + Direction(towards + (i + 0.5f + (i is 0 or 5 ? 0 : rng.Signed() * 0.17f)) * MathF.PI / 3) * radius * (i is 0 or 5 ? 1.02f : rng.Range(0.92f, 1.14f)));
        var castle = new SketchShape(SketchKind.Castle, corners.ToList());
        return new Sketch([.. Market((middle, radius + slope + 4, market)).Shapes, castle]);
    }

    /// <summary>
    /// A citadel inside an eight-sided wall with water around it. One road leads through both gates, another goes round
    /// the citadel past the barracks. A road that passes in front of the bridge has room for a few houses.
    /// </summary>
    private Sketch Fortress()
    {
        var (radius, inner) = recipe.Settlement switch { Settlement.Hamlet => (50f, 17f), Settlement.Town => (72f, 25f), _ => (60f, 21f) };
        // From the middle to the water, and to the far side of it. Towers stand on the corners.
        float moat = radius + 5.5f + recipe.StreamWidth / 2, shore = recipe.Moat ? moat + recipe.StreamWidth / 2 + 2 : radius + 6, most = MathF.Max(_half - shore - 9, 0);
        var (middle, angle) = Best(60, () =>
        {
            float a = rng.Range(0, MathF.Tau);
            // Away from the side the road comes from, so that there is room in front of the gate.
            return (Vector2.Clamp(-Direction(a) * _half * 0.24f + Off(0.03f), new Vector2(-most), new Vector2(most)), a);
        }, t => Climb([t.Item1, .. Enumerable.Range(0, 16).Select(i => t.Item1 + Direction(i * MathF.PI / 8) * radius * (i % 2 == 0 ? 1.1f : 0.6f))]));
        Vector2 front = Direction(angle), across = new(-front.Y, front.X);
        Vector2 At(float x, float y) => middle + front * x + across * y;
        // One side of either ring lies straight across the road.
        IEnumerable<Vector2> Ring(float centre, float r, int sides) => Enumerable.Range(0, sides).Select(i => MathF.Tau * (i + 0.5f) / sides).Select(a => At(centre + MathF.Cos(a) * r, MathF.Sin(a) * r));

        const int corners = 8;
        float flat = MathF.Cos(MathF.PI / corners), back = -radius * (recipe.Settlement == Settlement.Hamlet ? 0.03f : 0.14f), gate = back + inner * MathF.Cos(MathF.PI / 6);
        // Behind the barracks are the wall and a narrow passage, in front of them a small yard.
        float walk = radius - (16.5f + recipe.StreetWidth / 2) / flat;
        float ahead = MathF.Max(MathF.Abs(front.X), MathF.Abs(front.Y)), room = _half / ahead - Vector2.Dot(middle, front);
        float crossing = shore + Within((room - shore) * 0.5f, 10, 42);
        var junction = At(crossing, 0);
        var ring = Ring(0, walk, corners).ToList();
        float Keep(Vector2 p) => Vector2.Distance(p, middle) < shore + 12 ? 8 : 0;
        List<Vector2> left = Way(junction - across * 16, Border(junction, -across), Keep), right = Way(junction + across * 16, Border(junction, across), Keep);
        var shapes = new List<SketchShape>
        {
            new(SketchKind.Road, [.. Enumerable.Reverse(left), junction, .. right]),
            new(SketchKind.Road, [junction, At(shore + 3, 0), At(radius * flat, 0), At(walk * flat, 0), At(gate + 12, 0), At(gate, 0), At(back + inner * 0.25f, 0)]),
            new(SketchKind.Road, [.. ring.SelectMany((p, i) => new[] { p, (p + ring[(i + 1) % corners]) / 2 }), ring[0]]),
        };
        if (recipe.Moat) shapes.Add(new(SketchKind.Stream, Enumerable.Range(0, 21).Select(i => MathF.Tau * (i % 20 + 0.5f) / 20).Select(a => At(MathF.Cos(a) * moat, MathF.Sin(a) * moat))));
        if (recipe.CityWall != CityWall.None) shapes.Add(new(SketchKind.Wall, Ring(0, radius, corners)));
        shapes.Add(new(SketchKind.Garrison, Ring(0, radius - 2.5f, corners)));
        shapes.Add(new(SketchKind.Castle, Ring(back, inner, 6)));
        return new Sketch(shapes);
    }

    /// <summary>The road splits around a long green with a pond and joins again. Chapels like to stand in the middle of it.</summary>
    private Sketch LongGreen()
    {
        float length = Within(0.44f * recipe.Homes * (recipe.PlotWidth + recipe.Spacing), 74, recipe.Size * 0.56f) / 2;
        // Wide enough for the chapel, if there is one and the land is large enough.
        float wide = Within(recipe.Landmark is Landmark.Chapel or Landmark.Both ? 23 : 17, 12, recipe.Size * 0.115f);
        float bow = rng.Signed() * 0.16f * recipe.StreetBend * length;
        var (middle, along) = Best(48, () => (Off(0.12f), Direction(rng.Range(0, MathF.Tau))), t =>
        {
            var side = new Vector2(-t.Item2.Y, t.Item2.X);
            return Climb([.. from a in new[] { -1f, -0.5f, 0, 0.5f, 1 } from b in new[] { -1f, 0, 1 } select t.Item1 + t.Item2 * a * length * 1.2f + side * b * (wide + 18)]);
        });
        var across = new Vector2(-along.Y, along.X);
        // t runs from -1 to 1 along the green, s from -1 to 1 across it.
        Vector2 At(float t, float s, float width, float reach) => middle + along * t * reach + across * (bow * (1 - t * t) + s * width * MathF.Pow(MathF.Max(MathF.Cos(t * MathF.PI / 2), 0), 0.75f));
        float[] steps = [-0.88f, -0.62f, -0.32f, 0, 0.32f, 0.62f, 0.88f];
        Vector2 west = At(-1, 0, 0, length), east = At(1, 0, 0, length);
        float Away(Vector2 p) => MathF.Abs(Vector2.Dot(p - middle, along)) < length ? 6 : 0;
        var arriving = Way(west - along * 12, Border(middle, -along), Away);
        var leaving = Way(east + along * 12, Border(middle, along), Away);
        var shapes = new List<SketchShape>
        {
            new(SketchKind.Road, [.. Enumerable.Reverse(arriving), west, .. steps.Select(t => At(t, 1, wide, length)), east, .. leaving]),
            new(SketchKind.Road, [west, .. steps.Select(t => At(t, -1, wide, length)), east]),
        };
        float inner = wide - _verge, reach = length - _verge * 2.6f;
        shapes.Add(new(SketchKind.Green, [At(-1, 0, 0, reach), .. steps.Select(t => At(t, 1, inner, reach)), At(1, 0, 0, reach), .. steps.Reverse().Select(t => At(t, -1, inner, reach))]));

        // The pond takes one end and leaves a strip of grass all around.
        float end = rng.Chance(0.5f) ? 1 : -1, half = MathF.Min(length * 0.23f, 17), deep = MathF.Min(inner * 0.86f - 3.2f, 11);
        var pond = At(end * 0.5f, 0, 0, length);
        shapes.Add(new(SketchKind.Pond, Enumerable.Range(0, 9).Select(i => pond + (along * MathF.Cos(MathF.Tau * i / 9) * half + across * MathF.Sin(MathF.Tau * i / 9) * deep) * rng.Range(0.86f, 1.06f))));
        return new Sketch(shapes);
    }

    /// <summary>
    /// A stream from border to border, past the heart of the village. It looks for low ground, keeps off greens and
    /// junctions, and crosses roads the short way.
    /// </summary>
    /// <param name="sea">Where it ends, if there is one.</param>
    public SketchShape Stream(Sketch village, IReadOnlyList<Polyline> streets, Sea? sea = null)
    {
        var greens = village.Of(SketchKind.Green).Concat(village.Of(SketchKind.Square)).Concat(village.Of(SketchKind.Pond)).Concat(village.Of(SketchKind.Rows)).Select(s => s.ToArea()).ToList();
        // A quay and a stream each want the shore for themselves.
        var quay = village.Quay?.ToLine();
        var heart = greens.Count > 0 ? greens[0].Centre : streets[0].At(streets[0].Length / 2).Position;
        var (from, to) = Best(80, () =>
        {
            if (sea is not null)
            {
                var mouth = sea.Coast.At(sea.Coast.Length * rng.Range(0.12f, 0.88f)).Position;
                var inland = sea.Inland(mouth);
                return (Border(mouth, Rotate(inland, rng.Signed() * 0.6f)), mouth - inland * 7);
            }
            var along = Direction(rng.Range(0, MathF.PI));
            var middle = heart + new Vector2(-along.Y, along.X) * recipe.Size * rng.Range(0.15f, 0.3f) * (rng.Chance(0.5f) ? 1 : -1);
            return (Border(middle, along), Border(middle, -along));
        }, t =>
        {
            var line = Enumerable.Range(0, 41).Select(i => Vector2.Lerp(t.Item1, t.Item2, i / 40f)).ToList();
            // One bridge is what makes it pretty; more of them only eat up plots.
            int near = line.Count(p => streets.Any(s => s.Closest(p).Distance < 7));
            int crossings = Enumerable.Range(1, 40).Count(i => streets.Any(s => Crosses(s, line[i - 1], line[i])));
            return line.Average(terrain.HeightAt) * 0.6f + (crossings == 0 ? 60 : (crossings - 1) * 2.5f) + near * 0.3f + line.Count(p => greens.Any(g => g.Distance(p, 20) < 5)) * 1.5f
                + (Vector2.Distance(t.Item1, t.Item2) < recipe.Size * 0.6f ? 5 : 0) + (quay is null ? 0 : 8 * line.Count(p => quay.Closest(p).Distance < Quay.Apron + 4)) + line.Count(p => Edge(p) < 18 && streets.Any(s => s.Closest(p).Distance < 14)) * 10;
        });

        var known = new Dictionary<Vector2, float>();
        float low = float.MaxValue, high = float.MinValue;
        for (int i = 0; i < 400; i++)
        {
            float h = terrain.HeightAt(new Vector2(i % 20 / 19f - 0.5f, i / 20 / 19f - 0.5f) * recipe.Size);
            (low, high) = (MathF.Min(low, h), MathF.Max(high, h));
        }
        float Penalty(Vector2 p)
        {
            if (known.TryGetValue(p, out float cost)) return cost;
            var roads = streets.Select(s => s.Closest(p).Distance).ToList();
            cost = 1.6f * (terrain.HeightAt(p) - low) / MathF.Max(high - low, 0.5f);
            if (roads.Min() < _verge + 7) cost += Edge(p) < 18 ? 60 : 4; // a bridge needs road on both sides
            if (sea?.Distance(p) < 3 && Vector2.Distance(p, to) > 14) cost += 30;
            if (quay?.Closest(p).Distance < Quay.Apron + 4) cost += 30;
            if (roads.Count(d => d < 24) > 1) cost += 10;
            if (greens.Any(g => g.Distance(p, 20) < recipe.StreamWidth / 2 + _verge * 2 + 3)) cost += 20;
            cost += 3 * Curve.Smooth(_half * 0.16f, 0, Edge(p)) * Curve.Smooth(8, 30, MathF.Min(Vector2.Distance(p, from), Vector2.Distance(p, to)));
            return known[p] = cost;
        }
        var course = PathFinder.Soften(PathFinder.Route(terrain, from, to, 4, 30, Penalty)!, 20, 2);
        int n = Math.Max(3, (int)MathF.Round(course.Length / 15));
        return new SketchShape(SketchKind.Stream, Enumerable.Range(0, n + 1).Select(i =>
        {
            var (p, t) = course.At(course.Length * i / n);
            float wander = rng.Signed() * 2.6f;
            // Straight under bridges, a little restless elsewhere.
            return i == 0 || i == n || streets.Any(s => s.Closest(p).Distance < 17) ? p : p + new Vector2(-t.Y, t.X) * wander;
        }));

        float Edge(Vector2 p) => _half - MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y));

        static bool Crosses(Polyline street, Vector2 a, Vector2 b)
        {
            for (int i = 1; i < street.Points.Length; i++)
            {
                Vector2 c = street.Points[i - 1], d = street.Points[i];
                if (Side(a, b, c) != Side(a, b, d) && Side(c, d, a) != Side(c, d, b)) return true;
            }
            return false;
        }

        static bool Side(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X) > 0;
    }

    /// <summary>
    /// A coast beside a village that is already drawn: as far away as the sea's share of the land asks for, over low
    /// ground, with as little of the village under water as can be. Headlands on both sides make a bay of it.
    /// </summary>
    public SketchShape Coast(Sketch village, IReadOnlyList<Polyline> streets)
    {
        var areas = village.Shapes.Where(s => s.IsArea).Select(s => s.ToArea()).ToList();
        var ways = streets.SelectMany(s => s.Points).ToList();
        var (angle, _) = Best(48, () => (Angle: rng.Range(0, MathF.Tau), 0), t =>
        {
            var line = Bay(t.Angle, 0);
            var sea = Direction(t.Angle);
            float Out(Vector2 p) => Vector2.Dot(p - line[line.Count / 2], sea);
            int drowned = ways.Count(p => Out(p) > -recipe.Beach);
            return line.Where(p => terrain.Inside(p, 0)).Select(terrain.HeightAt).DefaultIfEmpty(99).Average() * 1.2f + 60f * drowned / Math.Max(ways.Count, 1)
                + areas.Sum(a => a.Points.Any(p => Out(p) > -recipe.Beach - 4) ? 40 : 0);
        });
        return new SketchShape(SketchKind.Coast, Bay(angle, 1));
    }

    /// <summary>How far from the middle a straight coast has to lie for the sea to get its share.</summary>
    private float Waterline(Vector2 sea)
    {
        // Slide the line inland until enough of the land lies behind it.
        float low = 0, high = _half * 1.4f;
        for (int k = 0; k < 12; k++)
        {
            float at = (low + high) / 2;
            int wet = 0;
            for (int i = 0; i < 1600; i++) if (Vector2.Dot(new Vector2(i % 40 + 0.5f, i / 40 + 0.5f) / 40 * recipe.Size - new Vector2(_half), sea) > at) wet++;
            if (wet > recipe.SeaShare * 1600) low = at; else high = at;
        }
        return low;
    }

    /// <summary>A bay between two headlands, crossing the land with the sea in the given direction.</summary>
    private List<Vector2> Bay(float angle, float rough)
    {
        Vector2 sea = Direction(angle), along = new(-sea.Y, sea.X);
        float low = Waterline(sea);
        const int n = 9;
        float deep = recipe.Size * 0.045f, reach = _half * 1.5f;
        return [.. Enumerable.Range(0, n).Select(i =>
        {
            float t = i / (n - 1f) * 2 - 1;
            float offset = low + deep * (0.8f - 2.1f * MathF.Exp(-t * t * 9)) + (rough > 0 ? rng.Signed() * recipe.Size * 0.016f : 0);
            return sea * offset + along * t * reach;
        }).Where(p => terrain.Inside(p, -recipe.Size * 0.19f))];
    }

    /// <summary>A street along a bay and a road that leads inland. Larger places get more streets behind the first.</summary>
    private Sketch Shore()
    {
        var angle = Best(32, () => rng.Range(0, MathF.Tau), a => Bay(a, 0).Where(p => terrain.Inside(p, 0)).Select(terrain.HeightAt).DefaultIfEmpty(99).Average() + 0.4f * MathF.Sqrt(Climb([.. Bay(a, 0).Where(p => terrain.Inside(p, 0)).Select(p => p - Direction(a) * 30)])));
        var coast = new Sketch([new SketchShape(SketchKind.Coast, Bay(angle, 1))]).Fit(recipe.Size).Shapes[0];
        var shapes = new List<SketchShape> { coast };
        if (Sea.From(coast, recipe.Size, out _) is not { } sea) return new Sketch(shapes);
        // Room for the beach, the huts and the tracks between them.
        float first = recipe.Beach + (recipe.Huts > 0 ? 15 : 7) + recipe.StreetWidth / 2;
        var front = Beside(sea, first);
        shapes.Add(new(SketchKind.Road, front));
        var street = shapes[^1].ToLine();
        var (middle, _) = street.At(street.Length * rng.Range(0.44f, 0.56f));
        var inland = sea.Inland(middle);
        var way = Way(middle + inland * 14, Border(middle, Rotate(inland, rng.Signed() * 0.3f * recipe.StreetBend)), p => street.Closest(p).Distance < 12 ? 8 : 0);
        shapes.Add(new(SketchKind.Road, [middle, .. way]));
        // A back street for every ten homes or so that the first two have no room for.
        float behind = 2 * recipe.PlotDepth * 0.95f + recipe.StreetWidth + 4;

        for (int k = 1; k <= (int)MathF.Ceiling((recipe.Homes - 16) / 16) && first + behind * k < recipe.Size * (1 - recipe.SeaShare) - 30; k++)
        {
            var line = Beside(sea, first + behind * k);
            if (line.Count > 2) shapes.Add(new(SketchKind.Road, line));
        }
        return new Sketch(shapes);
    }

    /// <summary>
    /// A headland in a lake with a rampart along its edge and nothing but rows of houses inside. The only way in is over
    /// the neck of the headland; farms, chapel and trades lie along a road on the shore behind it.
    /// </summary>
    private Sketch Grod()
    {
        // The lake lies towards one side of the land, so that both arms of water reach the border.
        float angle = Best(16, () => rng.Index(4) * MathF.PI / 2 + rng.Signed() * 0.14f, a => Bay(a, 0).Where(p => terrain.Inside(p, 0)).Select(terrain.HeightAt).DefaultIfEmpty(99).Average());
        Vector2 lake = Direction(angle), across = new(-lake.Y, lake.X);
        // From the edge of the houses' quarter to the middle of the rampart, and on to the water.
        float wall = Rampart.Thickness(recipe.CityWall == CityWall.None ? CityWall.Palisade : recipe.CityWall) / 2 + 1.7f, shore = wall * 2 + 1.5f + MathF.Min(recipe.Beach, recipe.Size * 0.05f);
        const float neck = 14, moat = 15, side = 15;
        float beyond = Within(recipe.Size * 0.155f, 15, 34); // a pier needs 34
        float mostB = MathF.Max(15, (recipe.Size - 62 - moat - beyond) / 2 - shore), mostA = MathF.Max(17, _half - side - shore), a, b;
        var house = BuildingPlan.RowhouseHalf(recipe);
        int trades = System.Numerics.BitOperations.PopCount((uint)recipe.Trades);
        // Most people live inside. The rest farm outside.
        int wanted = Math.Max(3, (int)MathF.Ceiling((recipe.Homes - trades) * 0.86f));
        // The least that could hold them, if every corner were used.
        b = MathF.Max(13, MathF.Sqrt(wanted * house.X * 2 * (house.Y * 2 + recipe.StreetWidth + 2.3f) / (1.3f * MathF.PI)));
        List<Vector2> oval;
        // The sea takes the smaller part of the land, so a lake around a small headland must not become the larger one.
        float Water(float a, float b) => ((beyond + 2 * (b + shore) + moat) * recipe.Size - MathF.PI * (a + shore) * (b + shore)) / (recipe.Size * recipe.Size);
        while (true)
        {
            a = MathF.Min(b * 1.3f, mostA);
            while (a < mostA && Water(a, MathF.Min(b, mostB)) > 0.46f) a = MathF.Min(a + 1, mostA);
            float turn = 0.25f * recipe.StreetBend;
            (float half, float deep) = (a, MathF.Min(b, mostB));
            oval = [.. Enumerable.Range(0, 16).Select(i => MathF.Tau * i / 16).Select(t => across * (MathF.Cos(t) * half) + lake * (MathF.Sin(t) * deep * (1 + turn * 0.3f * MathF.Cos(2 * t))))];
            int room = RowQuarter.Lay(new SketchShape(SketchKind.Rows, oval).ToArea(), recipe.StreetWidth, house, -lake * 500)?.Plots.Count ?? 0;
            b *= 1.03f;
            if (room >= wanted || b > mostB && b * 1.3f > mostA) { (a, b) = (half, deep); break; }
        }
        var middle = lake * (_half - beyond - shore - b) + across * MathF.Max(0, _half - a - shore - side) * rng.Signed() * 0.4f;
        Vector2 At(float t, float out_) => middle + across * (MathF.Cos(t) * (a + out_)) + lake * (MathF.Sin(t) * (b + out_));
        Vector2 Off(float x, float y) => middle + across * x + lake * y;

        var shapes = new List<SketchShape>();
        // Along the shore behind, down one side of the neck, around the headland and back.
        float mainland = -(b + shore + moat), start = MathF.Asin(Math.Clamp(neck / (a + shore), 0, 1));
        int parts = Math.Max(10, (int)(MathF.Tau * (a + shore) / 16));
        float Ripple(float most) => rng.Signed() * most;
        float far = recipe.Size;
        shapes.Add(new(SketchKind.Coast,
        [
            .. new[] { -far, -far * 0.6f, -MathF.Max(a * 0.8f, 46), -neck * 2.1f }.Select(x => Off(x, mainland + (x < -neck * 3 ? Ripple(5) : 0))), Off(-neck * 1.05f, mainland + moat * 0.3f),
            .. Enumerable.Range(0, parts + 1).Select(i => -MathF.PI / 2 - start - (MathF.Tau - 2 * start) * i / parts).Select(t => At(t, shore + Ripple(1.2f))),
            Off(neck * 1.05f, mainland + moat * 0.3f), .. new[] { neck * 2.1f, MathF.Max(a * 0.8f, 46), far * 0.6f, far }.Select(x => Off(x, mainland + (x > neck * 3 ? Ripple(5) : 0))),
        ]));
        shapes[0] = new(SketchKind.Coast, shapes[0].Points.Where(p => terrain.Inside(p, -recipe.Size * 0.2f)));

        // The road on the shore, and the one that leaves it for the gate.
        float bottom = -Vector2.Dot(Border(middle, -lake) - middle, lake);
        var junction = Off(0, -(bottom + -mainland) / 2);
        var line = shapes[0].ToLine();
        float Wet(Vector2 p) => line.Closest(p).Distance < recipe.Beach + 12 ? 6 : 0;
        List<Vector2> left = Way(junction - across * 16, Border(junction, -across), Wet), right = Way(junction + across * 16, Border(junction, across), Wet);
        shapes.Add(new(SketchKind.Road, [.. Enumerable.Reverse(left), junction, .. right]));
        float inside = b - recipe.StreetWidth / 2 - 0.3f;
        shapes.Add(new(SketchKind.Road, [Off(0, -inside), Off(0, -b - shore), Off(0, mainland - 2), junction]));
        // A small gate on the far side, where the boats are.
        shapes.Add(new(SketchKind.Track, [Off(0, inside), Off(0, b + shore / 2), Off(0, b + shore - 2)]));
        shapes.Add(new(SketchKind.Rows, oval.Select(p => p + middle)));
        if (recipe.CityWall != CityWall.None)
        {
            // An even number of corners, turned so that both gates sit in the middle of a straight.
            int corners = Math.Max(6, (int)MathF.Round(MathF.PI * (a + b) / 26)) * 2;
            float sag = wall / MathF.Cos(MathF.PI / corners) + (a + wall) * (1 / MathF.Cos(MathF.PI / corners) - 1);
            shapes.Add(new(SketchKind.Wall, Enumerable.Range(0, corners).Select(i => At(-MathF.PI / 2 + MathF.Tau * (i + 0.5f) / corners, sag))));
        }
        return new Sketch(shapes);
    }

    /// <summary>
    /// A quay in three straight runs around a shallow harbour, with a street along it. A market square opens to that street,
    /// and further streets lie behind. Beaches go on where the quay ends.
    /// </summary>
    private Sketch Port()
    {
        // Low ground, so that nobody has to live on a cliff.
        var angle = Best(32, () => rng.Range(0, MathF.Tau), a => Bay(a, 0).Where(p => terrain.Inside(p, 0)).Select(terrain.HeightAt).DefaultIfEmpty(99).Average() + 0.4f * MathF.Sqrt(Climb([.. Bay(a, 0).Where(p => terrain.Inside(p, 0)).Select(p => p - Direction(a) * 30)])));
        Vector2 sea = Direction(angle), along = new(-sea.Y, sea.X);
        bool town = recipe.Settlement == Settlement.Town;
        float line = Waterline(sea) - recipe.Size * 0.02f, half = Within(46 + recipe.Homes * 1.8f, 40, recipe.Size * 0.56f) / 2, shift = rng.Signed() * recipe.Size * 0.04f;
        const float bend = 0.58f;
        float dip = half * (1 - bend) * rng.Range(0.32f, 0.48f);
        Vector2 At(float x, float y) => along * (shift + x) + sea * (line + y);
        Vector2[] edge = [At(-half, dip / 2), At(-half * bend, -dip / 2), At(half * bend, -dip / 2), At(half, dip / 2)];
        float far = _half * 1.5f, rough = recipe.Size * 0.014f;
        // The coast goes through the same points, so that something sensible is left if somebody deletes the quay.
        float[] steps = [14, 34, 62, 96, 140, far];
        Vector2 Beach(int side, float out_) => At(side * (half + out_), dip / 2 + 3 + out_ * 0.03f + rng.Signed() * rough);
        List<Vector2> left = [.. steps.Select(s => Beach(-1, s))], right = [.. steps.Select(s => Beach(1, s))];
        var coast = Enumerable.Reverse(left).Concat(edge).Concat(right).Where(p => terrain.Inside(p, -recipe.Size * 0.19f)).ToList();
        var shapes = new List<SketchShape> { new(SketchKind.Coast, coast), new(SketchKind.Quay, edge) };

        // The street stays beside the quay and then keeps clear of the beach and its huts.
        float street = Quay.Apron + recipe.StreetWidth / 2 + 0.2f, clear = MathF.Max(street + 7, recipe.Beach + (recipe.Huts > 0 ? 15 : 7) + recipe.StreetWidth / 2), front = -dip / 2 - street;
        float width = Within(5 + recipe.Homes * 0.27f, 0, MathF.Min(half * bend - 6, 24)), depth = width * 1.5f;
        bool market = width >= 9;
        List<Vector2> quayside = [At(-half * bend, front), .. market ? [At(-width, front), At(0, front), At(width, front)] : new[] { At(0, front) }, At(half * bend, front)];
        List<Vector2> Onwards(int side)
        {
            Vector2 last = At(side * half, dip / 2 - street), next = At(side * (half + 24), dip / 2 - clear);
            var road = new List<Vector2> { last };
            if (!terrain.Inside(next, 6)) { road.Add(Border(last, along * side)); return road; }
            road.Add(next);
            var border = Border(next, Vector2.Normalize(along * side - sea * 0.12f));
            if (Vector2.Distance(next, border) > 4) road.Add(border);
            return road;
        }
        quayside.InsertRange(0, Enumerable.Reverse(Onwards(-1)));
        quayside.AddRange(Onwards(1));
        shapes.Add(new(SketchKind.Road, quayside));

        // Around the square, from the quayside and back to it.
        float back = front;
        if (market)
        {
            float middle = front - depth / 2, cx = 1 - 3.5f / width, cz = 1 - 3.5f / (depth / 2);
            Vector2 Rim(float x, float z) => At(x * width, middle + z * depth / 2);
            shapes.Add(new(SketchKind.Road, [Rim(1, 1), Rim(1, 0.5f), Rim(1, 0), Rim(1, -cz), Rim(cx, -1), Rim(0, -1), Rim(-cx, -1), Rim(-1, -cz), Rim(-1, 0), Rim(-1, 0.5f), Rim(-1, 1)]));
            shapes.Add(new(SketchKind.Square, [Rim(1, 0), Rim(1, cz), Rim(cx, 1), Rim(0, 1), Rim(-cx, 1), Rim(-1, cz), Rim(-1, 0), Rim(-1, -cz), Rim(-cx, -1), Rim(0, -1), Rim(cx, -1), Rim(1, -cz)]));
            back = front - depth;
        }
        // Back to back yards lie between one street and the next.
        float behind = (town ? 2 * recipe.PlotDepth * 0.7f : 2 * recipe.PlotDepth * 0.95f) + recipe.StreetWidth + 4;
        float inland = -Vector2.Dot(Border(At(0, 0), -sea) - At(0, 0), sea);
        int rows = (int)MathF.Ceiling((recipe.Homes - (town ? 14 : 7)) / (town ? 22 : 12));
        var crossings = new List<float>();
        for (int k = 1; k <= rows && -front + behind * k < inland - 26; k++) crossings.Add(MathF.Min(front - behind * k, back - 20));
        var road = new List<Vector2> { At(0, back) };
        road.AddRange(crossings.Select(y => At(0, y)));
        if (road.Count == 1) road.Add(At(0, back - 16));
        if (terrain.Inside(road[^1], 14)) road.AddRange(Way(road[^1] - sea * 6, Border(road[^1], Rotate(-sea, rng.Signed() * 0.25f * recipe.StreetBend)), _ => 0));
        shapes.Add(new(SketchKind.Road, road));
        foreach (float y in crossings)
        {
            List<Vector2> Side(int side)
            {
                var from = At(side * 26, y + rng.Signed() * 3 * recipe.StreetBend);
                return terrain.Inside(from, 20) ? Way(from, Border(from, along * side), p => Vector2.Dot(p, sea) - line - y is var off && MathF.Abs(off) > 9 ? MathF.Min(MathF.Abs(off) - 9, 12) : 0) : [from];
            }
            shapes.Add(new(SketchKind.Road, [.. Enumerable.Reverse(Side(-1)), At(0, y), .. Side(1)]));
        }
        // Lanes that lead from the quay into the town.
        if (crossings.Count > 0 && half * bend > width + 34)
            foreach (int side in (int[])[1, -1])
            {
                float x = side * MathF.Min(half * bend + 6, half - 6);
                var line0 = shapes[2].ToLine();
                var line1 = shapes.Where(s => s.Kind == SketchKind.Road).Skip(market ? 3 : 2).First().ToLine();
                Vector2 a = line0.Points.MinBy(p => Vector2.Distance(p, At(x, front))), b = line1.Points.MinBy(p => Vector2.Distance(p, At(x, crossings[0])));
                shapes.Add(new(SketchKind.Road, [a, Vector2.Lerp(a, b, 0.5f) + along * rng.Signed() * 3 * recipe.StreetBend, b]));
            }
        return new Sketch(shapes);
    }

    /// <summary>A line that keeps the same distance from the coast, from border to border.</summary>
    private List<Vector2> Beside(Sea sea, float distance)
    {
        var line = new List<Vector2>();
        float step = MathF.Max(sea.Coast.Length / 60, 2);
        for (float s = 0; s <= sea.Coast.Length; s += step)
        {
            var (p, t) = sea.Coast.At(s);
            var side = new Vector2(-t.Y, t.X);
            if (Vector2.Dot(side, sea.Inland(p)) < 0) side = -side;
            p += side * distance;
            if (terrain.Inside(p, 0)) line.Add(p);
        }
        if (line.Count < 2) return line;
        // Calm, so that the street does not repeat every bump of the coast.
        for (int pass = 0; pass < 14; pass++)
        {
            var before = line.ToArray();
            for (int i = 1; i < line.Count - 1; i++) line[i] = (before[i - 1] + 2 * before[i] + before[i + 1]) / 4;
        }
        var road = new Polyline([Border(line[0], Vector2.Normalize(line[0] - line[1])), .. line, Border(line[^1], Vector2.Normalize(line[^1] - line[^2]))]);
        int n = Math.Max(2, (int)MathF.Round(road.Length / Spacing));
        return [.. Enumerable.Range(0, n + 1).Select(i => road.At(road.Length * i / n).Position)];
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>At least the minimum, unless the land is too small for it.</summary>
    private static float Within(float value, float min, float max) => MathF.Min(MathF.Max(value, min), max);
    private Vector2 Off(float share) => new Vector2(rng.Signed(), rng.Signed()) * recipe.Size * share;
    private static Vector2 Direction(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));
    private static Vector2 Rotate(Vector2 p, float angle) => new(p.X * MathF.Cos(angle) - p.Y * MathF.Sin(angle), p.X * MathF.Sin(angle) + p.Y * MathF.Cos(angle));

    /// <summary>Of a few random tries, the one with the lowest cost.</summary>
    private static T Best<T>(int tries, Func<T> make, Func<T, float> cost)
    {
        var all = Enumerable.Range(0, tries).Select(_ => make()).ToList();
        return all.MinBy(cost)!;
    }

    /// <summary>How uneven some spots are together.</summary>
    private float Climb(IReadOnlyList<Vector2> spots)
    {
        var heights = spots.Select(terrain.HeightAt).ToList();
        float mean = heights.Average();
        return heights.Sum(h => (h - mean) * (h - mean));
    }

    /// <summary>Where a ray leaves the land.</summary>
    private Vector2 Border(Vector2 from, Vector2 direction)
    {
        float reach = float.MaxValue;
        if (MathF.Abs(direction.X) > 1e-4f) reach = MathF.Min(reach, ((direction.X > 0 ? _half : -_half) - from.X) / direction.X);
        if (MathF.Abs(direction.Y) > 1e-4f) reach = MathF.Min(reach, ((direction.Y > 0 ? _half : -_half) - from.Y) / direction.Y);
        return Vector2.Clamp(from + direction * reach, new Vector2(-_half), new Vector2(_half));
    }

    /// <summary>The easy way across the land, as the points of a road.</summary>
    private List<Vector2> Way(Vector2 from, Vector2 to, Func<Vector2, float> penalty)
    {
        if (Vector2.Distance(from, to) < 12 || !terrain.Inside(from, 0)) return [to];
        float Edge(Vector2 p) => 2.5f * Curve.Smooth(_half * 0.2f, 0, _half - MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y))) * Curve.Smooth(10, 40, Vector2.Distance(p, to));
        var road = PathFinder.Soften(PathFinder.Route(terrain, from, to, 4, Aversion, p => penalty(p) + Edge(p))!, Spacing, 2);
        int n = Math.Max(1, (int)MathF.Round(road.Length / Spacing));
        return [.. Enumerable.Range(0, n + 1).Select(i => road.At(road.Length * i / n).Position)];
    }
}
