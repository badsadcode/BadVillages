using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// Lays a village out, coarse to fine: street, plots, buildings, then the ground is graded to fit them, and only then
/// come paths, fences and props, which need the final heights.
/// </summary>
public sealed partial class Planner
{
    private const float FloorAboveGround = 0.22f, MaxDropUnderBuilding = 0.7f;

    private readonly VillageRecipe _recipe;
    private readonly BuildingStyle _style;
    private readonly Catalog _catalog;
    private readonly Terrain _terrain;
    private readonly VillagePlan _plan;
    private readonly ulong _seed;
    private readonly float _room;

    /// <param name="land">Existing ground to build on. Without it the recipe makes its own hills.</param>
    public static VillagePlan Plan(VillageRecipe recipe, Land? land = null) => Walled(recipe.Checked(), land);

    /// <summary>Close to the end of the land a wall can run out of room. Then the plots move in a little.</summary>
    private static VillagePlan Walled(VillageRecipe recipe, Land? land)
    {
        // A gród and a fortress come with the line of their wall, like a sketch that has one.
        if (recipe.CityWall == CityWall.None || recipe.Shape is VillageShape.Grod or VillageShape.Fortress || recipe.Shape == VillageShape.Drawn && recipe.Sketch?.Wall is not null) return Plan(recipe, land, true, 3);
        VillagePlan? first = null;
        foreach (float room in (float[])[15, 24, 34])
        {
            var plan = Plan(recipe, land, true, room);
            if (plan.Rampart is not null) return plan;
            first ??= plan;
        }
        return first!;
    }


    /// <param name="room">Metres from plots to the end of the land.</param>
    private static VillagePlan Plan(VillageRecipe recipe, Land? land, bool trades, float room)
    {
        var plan = new Planner(recipe, land, trades, room).Run();
        // Somebody who places buildings gets the ones they placed.
        if (recipe.ByHand) return plan;
        if (plan.Homes >= 3 || !trades || !plan.Plots.Any(p => p.Kind is PlotKind.Smithy or PlotKind.Tavern)) return plan;
        // In a hamlet or on cramped land they would take the place of the people they serve.
        var without = Plan(recipe, land, false, room);
        if (without.Homes <= plan.Homes) return plan;
        without.Notes.Add("Too few homes fit for a smithy or a tavern, so there is none.");
        return without;
    }

    private Planner(VillageRecipe recipe, Land? land, bool trades, float room)
    {
        _room = room;
        _recipe = recipe;
        _seed = recipe.Seed;
        _style = recipe.Materials?.Tone(BuildingStyle.Find(recipe.Style)) ?? BuildingStyle.Find(recipe.Style);
        _catalog = new Catalog(trades ? recipe : recipe with { Trades = Trades.None }, _style);
        _terrain = Terrain.Create(recipe, land);
        var (sketch, streets) = ReadSketch();
        _plan = new VillagePlan
        {
            Recipe = recipe, Style = _style, Catalog = _catalog, Terrain = _terrain, Sketch = sketch, Streets = streets,
            Tracks = [.. sketch.Of(SketchKind.Track).Select(s => s.ToLine()).SelectMany(OnLand)], Greens = [.. sketch.Of(SketchKind.Green).Where(Dry).Select(s => s.ToArea())],
            Squares = [.. sketch.Of(SketchKind.Square).Where(Dry).Select(s => s.ToArea())], Sea = _sea, Quay = _quay, Quarters = _quarters, Garrisons = [.. sketch.Of(SketchKind.Garrison).Where(Dry).Select(s => s.ToArea())],
        };
    }

    private VillagePlan Run()
    {
        _plan.Notes.AddRange(_catalog.Notes);
        ShapeSea();
        ShapeQuay(false);
        LevelGarrisons();
        ShapeStreams();
        NoteQuarters();
        LevelQuarters();
        RaiseHill();
        GradeRoads();
        LevelSquares();
        BridgeStreams();
        DigPonds();
        CutChannels();
        ShapeHill(6);
        BuildCastleWall();
        PlaceCourtyard();
        // A wall somebody drew stands where they drew it, and everything else makes room.
        BuildDrawnWall();
        PlaceGarrisons();
        // Piers and huts take the beach, and their tracks lead up to the street, before plots fill the way.
        PlaceHarbour();
        // Where there is a stream to turn it, the mill is a watermill, and it picks its spot before the homes do.
        bool mill = _recipe.Landmark is Landmark.Windmill or Landmark.Both && !_recipe.ByHand, watermill = mill && PlaceWatermill();
        PlacePlaced();
        DividePlots();
        if (mill && !watermill) PlaceWindmill();
        if (_recipe.ByHand) _plan.Plots.Sort((a, b) => a.Id.CompareTo(b.Id));
        foreach (var plot in _plan.Plots.ToList()) PlaceBuildings(plot);
        // Now it is known what there is to protect. The wall wants even ground, and the houses inside have the last word on theirs.
        RaiseWall();
        // Twice, because easing the slope under one building can tilt the ground of the next.
        LevelGround();
        LevelGround();
        foreach (var plot in _plan.Plots.Where(p => p.Kind is not (PlotKind.Green or PlotKind.Warehouse or PlotKind.Windmill or PlotKind.Watermill or PlotKind.Hut or PlotKind.Castle or PlotKind.Garrison))) EaseEntrance(plot);
        MeetBridges();
        _terrain.SnapToLand();
        KeepCoast();
        ShapeQuay(true);
        SettlePonds();
        SettleStreams();
        BuildBridges();
        BuildPiers();
        SetFloors();
        _occupied = new Occupancy(_terrain);
        MarkRoads();
        foreach (var plot in _plan.Plots.ToList()) FurnishPlot(plot);
        FurnishGreens();
        FurnishSquares();
        FurnishQuarters();
        FurnishCastle();
        FurnishGarrisons();
        FurnishShore();
        PlantBanks();
        Flourish();
        LayFields();
        Scatter();
        RemoveUnreachable();
        PlaceInstances();
        BuildQuay();
        LayLogs();
        PlaceBreakwater();
        FallIntoRuin();
        PlaceAncients();
        if (_recipe.ByHand && !_recipe.AddHomes) { }
        else if (_plan.Streets.Count == 0) _plan.Notes.Add("Homes need a road. Draw one to start the village.");
        else if (_plan.Households < (int)_recipe.Homes) _plan.Notes.Add($"{_plan.Households} of {(int)_recipe.Homes} homes fit. More land, narrower plots or gentler hills make room.");
        return _plan;
    }

    private Rng Stream(int salt) => new(Rng.Key(_seed, salt));

    // ---------------------------------------------------------------- plots

    /// <summary>One side of a street in one direction, being filled plot by plot from the heart of the village outwards.</summary>
    private sealed class Row(Polyline street, int side, int way, float start)
    {
        private readonly float _start = start;

        public Polyline Street => street;
        public int Side => side;
        public int Way => way;
        /// <summary>How far along the street this side is taken.</summary>
        public float Taken { get; set; } = start;
        public int Turns { get; set; }
        public bool Full { get; set; }
        /// <summary>Whether this point is past the end of the road, or halfway around a ring, where the other way takes over.</summary>
        public bool Past(float at, float width) => street.IsLoop ? MathF.Abs(at - _start) > street.Length / 2 : way == 0 ? at > street.Length - width / 2 - 5 : at < width / 2 + 5;
        /// <summary>Whether it is too close to the end the row starts from.</summary>
        public bool Before(float at, float width) => !street.IsLoop && (way == 0 ? at < width / 2 + 5 : at > street.Length - width / 2 - 5);
    }

    private void DividePlots()
    {
        // Rows come first, because nothing else may stand in their quarters.
        int inRows = _quarters.Count == 0 ? 0 : PlaceRows((int)_recipe.Homes - (_plan.Streets.Count == _inner.Count ? 0 : _catalog.Trades.Count));
        var streets = _inner.Count == 0 ? _plan.Streets : [.. _plan.Streets.Where(s => !_inner.Contains(s))];
        if (streets.Count == 0 || _recipe.ByHand && !_recipe.AddHomes) return;
        var rng = Stream(300);
        var heart = Heart();
        float Start(Polyline street) => heart is { } h ? street.Closest(h).Along : street.Length / 2;
        float first = Start(streets[0]) + rng.Signed() * 8;
        float verge = _recipe.StreetWidth / 2 + 1.1f;
        int chapelSide = rng.Chance(0.5f) ? 1 : -1;
        var rows = new List<Row>();
        foreach (var street in streets)
            foreach (int side in (int[])[1, -1])
                for (int way = 0; way < 2; way++) rows.Add(new Row(street, side, way, street == streets[0] ? first : Start(street)));
        if (!_recipe.ByHand && _recipe.Landmark is Landmark.Chapel or Landmark.Both && !_inGarrison.Contains(_catalog.Chapel))
        {
            var plan = _catalog.Models[_catalog.Chapel].Plan!;
            float width = plan.Half.X * 2 + 11, depth = plan.Half.Y * 2 + 10;
            if (!ChapelOnGreen(width, depth) && !(_quay is not null && streets.Where(s => s != QuayStreet(streets)).Any(s => Centre(PlotKind.Chapel, chapelSide, width, depth, s) || Centre(PlotKind.Chapel, -chapelSide, width, depth, s))) && !Centre(PlotKind.Chapel, chapelSide, width, depth) && !(_sea is not null && Centre(PlotKind.Chapel, -chapelSide, width, depth)) && !Elsewhere(PlotKind.Chapel, width, depth)) _plan.Notes.Add("No level spot for the chapel beside the street.");
        }
        if (!_plan.Commons.Any() && !_recipe.ByHand) Centre(PlotKind.Green, -chapelSide, 15, 13);
        // The street along a quay belongs to the harbour: its tavern first, then the warehouses, and homes in what is left.
        var harbour = QuayStreet(streets);
        // The tavern wants to be in the middle of things. The smithy is one of the plots along the way.
        if (!_recipe.ByHand && _catalog.Trades.TryGetValue(Trades.Tavern, out int tavern) && _catalog.Models[tavern].Plan is { } inn)
        {
            float width = inn.Half.X * 2 + 4, depth = inn.Half.Y * 2 + 12;
            if (!(harbour is not null && (Centre(PlotKind.Tavern, chapelSide, width, depth, harbour) || Centre(PlotKind.Tavern, -chapelSide, width, depth, harbour))) && !Centre(PlotKind.Tavern, -chapelSide, width, depth) && !Centre(PlotKind.Tavern, chapelSide, width, depth) && !(_sea is not null && Elsewhere(PlotKind.Tavern, width, depth))) _plan.Notes.Add("No level spot for the tavern beside the street.");
        }
        if (_recipe.ByHand) { }
        else if (harbour is not null) PlaceWarehouses(harbour);
        else if (_quay is not null && _recipe.Warehouses > 0) _plan.Notes.Add("No road runs along the quay, so it has no warehouses.");
        var smithy = !_recipe.ByHand && _catalog.Trades.TryGetValue(Trades.Smithy, out int forge) && !_inGarrison.Contains(forge) ? _catalog.Models[forge].Plan : null;

        // Along a shore level ground is rare, so the smithy looks for its spot before the homes as well.
        if (_sea is not null && smithy is not null)
        {
            if (!streets.Any(street => ((int[])[-chapelSide, chapelSide]).Any(side => Centre(PlotKind.Smithy, side, smithy.Half.X * 2 + 4, smithy.Half.Y * 2 + 10, street)))) _plan.Notes.Add("No level spot for the smithy beside the street.");
            smithy = null;
        }

        // The smith and the innkeeper live where they work, so each takes the place of one home.
        bool town = _recipe.Settlement == Settlement.Town, hamlet = _recipe.Settlement == Settlement.Hamlet;
        int previous = -1;
        int homes = (int)_recipe.Homes - _plan.Plots.Count(p => p.Kind is PlotKind.Tavern or PlotKind.Smithy) - inRows, built = _recipe.ByHand ? _plan.Homes - inRows : 0;
        while (built < homes && rows.Where(r => !r.Full).MinBy(Rank) is { } row)
        {
            row.Turns++;
            float sign = row.Way == 0 ? 1 : -1, width = _recipe.PlotWidth * rng.Range(0.88f, 1.15f), depth = _recipe.PlotDepth * rng.Range(0.88f, 1.1f);
            var kind = rng.Chance(_recipe.Farms) ? PlotKind.Farm : PlotKind.Home;
            if (kind == PlotKind.Home) depth *= 0.82f;
            bool trade = smithy is not null && built >= (town ? homes / 2 : Math.Min(3, homes / 2));
            float[] shrinks = trade ? [1] : [1, 0.85f, 0.72f];
            float setback = hamlet && !trade ? rng.Value() * rng.Value() * 16 : 0, turn = hamlet && !trade ? rng.Signed() * 0.2f : 0;
            int model = -1;
            // A town's farms lie at its edge, where the houses end.
            if (town && !trade && built < homes * (1 - _recipe.Farms))
            {
                do model = _catalog.Townhouses[rng.Index(_catalog.Townhouses.Count)]; while (model == previous && _catalog.Townhouses.Count > 1);
                var house = _catalog.Models[model].Plan!;
                depth = _recipe.PlotDepth * rng.Range(0.62f, 0.8f);
                (kind, width) = (PlotKind.Townhouse, house.Half.X * 2 + house.Clearance);
                // On corners there is no room for a yard, only for the house.
                shrinks = [1, (house.Half.Y * 2 + 3.2f) / depth];
            }
            else if (town && !trade) (kind, depth) = (PlotKind.Farm, _recipe.PlotDepth);
            if (trade) (kind, width, depth) = (PlotKind.Smithy, smithy!.Half.X * 2 + 4, smithy.Half.Y * 2 + 10);
            float gap = _recipe.Spacing * rng.Range(0.6f, 1.4f);
            // Rows of houses, with a passage to the yards here and there.
            if (kind == PlotKind.Townhouse) gap = _recipe.Spacing - 0.2f + (rng.Chance(0.16f) ? 1.3f : 0);
            bool placed = false;
            while (!placed)
            {
                float at = row.Taken + sign * (gap + width / 2);
                if (row.Past(at, width)) break;
                if (!row.Before(at, width)) foreach (float shrink in shrinks)
                    if (TryPlot(row.Street, kind, row.Side, at, width, depth * shrink, setback, turn, model)) { previous = model; placed = true; break; }
                row.Taken += sign * (placed ? gap + width : town ? 1.5f : 3);
            }
            if (!placed) row.Full = true;
            else if (trade) { smithy = null; homes--; }
            else built++;
        }
        if (smithy is not null) _plan.Notes.Add("No level spot for the smithy beside the street.");

        // A single street grows evenly to all sides. Several fill up from the heart of the village.
        float Rank(Row row) => heart is { } h ? Vector2.Distance(At(row.Street, row.Taken).Position, h) : row.Turns;

        static (Vector2 Position, Vector2 Tangent) At(Polyline street, float at) => street.At(street.IsLoop ? (at % street.Length + street.Length) % street.Length : at);

        // Where many streets meet, the next one may have what the first one lacks. Along a shore one side is mostly beach.
        bool Elsewhere(PlotKind kind, float width, float depth) => (_recipe.Settlement == Settlement.Town || _sea is not null) &&
            streets.Any(street => ((int[])[1, -1]).Any(side => Centre(kind, side, width, depth, street)));

        void PlaceWarehouses(Polyline street)
        {
            int wanted = (int)_recipe.Warehouses, built = 0;
            if (wanted == 0) return;
            float middle = street.Closest(_quay!.Edge.At(_quay.Length / 2).Position).Along;
            for (float shift = 0; shift < _quay.Length / 2 + 25 && built < wanted; shift += 1)
                foreach (float at in new[] { middle + shift, middle - shift })
                    foreach (int side in (int[])[1, -1])
                    {
                        int model = _catalog.Warehouses[built % _catalog.Warehouses.Count];
                        var house = _catalog.Models[model].Plan!;
                        if (built < wanted && at > 5 && at < street.Length - 5 && TryPlot(street, PlotKind.Warehouse, side, at, house.Half.X * 2 + house.Clearance * 2 + 0.6f, house.Half.Y * 2 + 3.4f, model: model)) built++;
                    }
            if (built < wanted) _plan.Notes.Add($"{built} of {wanted} warehouses fit along the quay.");
        }

        bool Centre(PlotKind kind, int side, float width, float depth, Polyline? street = null)
        {
            float middle = street is null ? first : Start(street);
            street ??= streets[0];
            // The most level spot wins, with a small preference for the middle of the village.
            float? best = null;
            float lowest = float.MaxValue;
            for (float shift = -40; shift <= 40; shift += 5)
            {
                if (!TryPlot(street, kind, side, middle + shift, width, depth)) continue;
                var (min, max) = _terrain.RangeIn(_plan.Plots[^1].Area);
                _plan.Plots.RemoveAt(_plan.Plots.Count - 1);
                if (max - min + MathF.Abs(shift) * 0.03f < lowest) (best, lowest) = (shift, max - min + MathF.Abs(shift) * 0.03f);
            }
            if (best is not { } chosen || !TryPlot(street, kind, side, middle + chosen, width, depth)) return false;
            // Homes start beside it. Where frontage is short, they fill every gap instead.
            if (_sea is null) foreach (var row in rows.Where(r => r.Street == street && r.Side == side)) row.Taken = middle + chosen + (row.Way == 0 ? width : -width) / 2;
            return true;
        }

        bool TryPlot(Polyline street, PlotKind kind, int side, float at, float width, float depth, float setback = 0, float turn = 0, int model = -1)
        {
            var (position, tangent) = At(street, at);
            var away = new Vector2(-tangent.Y, tangent.X) * side;
            // Local +Z points back at the street.
            var area = new Obb(position + away * (verge + setback + depth / 2), new Vector2(width, depth) / 2, MathF.Atan2(-away.X, -away.Y) + turn);
            // Around a corner a row of houses starts anew.
            float bent = kind == PlotKind.Warehouse ? 0.35f : 0.16f;
            if (model >= 0 && (MathF.Abs(Vector2.Dot(At(street, at - width / 2).Tangent, away)) > bent || MathF.Abs(Vector2.Dot(At(street, at + width / 2).Tangent, away)) > bent)) return false;
            if (area.Corners().Any(c => !_terrain.Inside(c, _room))) return false;
            if (_plan.Plots.Any(p => p.Area.Grow(0.25f).Overlaps(area))) return false;
            if (_plan.Streets.Any(s => s.Points.Any(p => area.Distance(p) < _recipe.StreetWidth / 2 + 0.4f))) return false;
            if (_plan.Tracks.Any(s => s.Points.Any(p => area.Distance(p) < _plan.LaneWidth / 2 + 0.4f))) return false;
            if (_plan.Commons.Any(g => g.Touches(area, 0.2f)) || _plan.Ponds.Any(w => w.Shore.Touches(area, 1.5f)) || _plan.Watercourses.Any(w => w.Touches(area, 1.8f)) || _plan.Bridges.Any(b => b.Area.Grow(0.6f).Overlaps(area))) return false;
            if (InGarrison(area) || WallTouches(area, 1.2f) || _sea?.Touches(area, _recipe.Beach + 1) == true || OnApron(area) || _plan.Castle is { } castle && castle.Area.Touches(area, castle.Clear)) return false;
            // The way from the gate must not cross somebody else's yard.
            if (setback + MathF.Abs(turn) > 0 && _plan.Nearest(area.ToWorld(0, depth / 2)) is var way && _plan.Plots.Any(p => new Polyline([area.ToWorld(0, depth / 2), way.Street.At(way.Along).Position]) is var walk && Enumerable.Range(0, 9).Any(i => p.Area.Distance(walk.At(walk.Length * i / 8).Position) < 2.5f))) return false;
            float front = _terrain.HeightAt(area.ToWorld(0, depth / 2)), back = _terrain.HeightAt(area.ToWorld(0, -depth / 2));
            float left_ = _terrain.HeightAt(area.ToWorld(-width / 2, 0)), right_ = _terrain.HeightAt(area.ToWorld(width / 2, 0));
            if (MathF.Abs(front - back) / depth > 0.42f || MathF.Abs(left_ - right_) / width > 0.36f) return false;
            // The land falls towards the sea, and a smithy has a ramp instead of steps.
            if (_sea is not null && kind == PlotKind.Smithy && _terrain.RangeIn(area) is var (low, high) && high - low > 2.3f) return false;
            if (model >= 0) _chosen[FreeId] = model;
            _plan.Plots.Add(new Plot(FreeId, kind, area));
            return true;
        }
    }

    /// <summary>The house a town plot was made to measure for.</summary>
    private readonly Dictionary<int, int> _chosen = [];

    /// <summary>Mills want wind: the highest free spot not too far from the street, with a track leading up.</summary>
    private void PlaceWindmill()
    {
        if (_plan.Streets.Count == 0) return;
        float half = 7.5f;
        Vector2? best = null;
        float bestScore = float.MinValue;
        for (float z = -_recipe.Size / 2 + 20; z <= _recipe.Size / 2 - 20; z += 4)
            for (float x = -_recipe.Size / 2 + 20; x <= _recipe.Size / 2 - 20; x += 4)
            {
                var p = new Vector2(x, z);
                float street = _plan.Nearest(p).Distance;
                if (street < 20 || _plan.Plots.Any(q => q.Area.Distance(p) < half * 1.5f)) continue;
                if (Garrisons.Any(g => g.Distance(p, 40) < half * 1.6f + 6) || _plan.ToWater(p) < half * 1.6f || _plan.Rampart is { } wall && MathF.Abs(wall.Ring.Distance(p, 40)) < half * 1.6f + 3 || _plan.Castle is { } castle && castle.Area.Distance(p, 40) < half * 1.5f + castle.Clear || _plan.Commons.Any(g => g.Distance(p, 20) < half * 1.5f) || _plan.Tracks.Any(t => t.Closest(p).Distance < half * 1.6f)) continue;
                float score = _terrain.HeightAt(p) - street * 0.035f - _terrain.SlopeAt(p) * 8;
                if (score > bestScore) (best, bestScore) = (p, score);
            }
        if (best is not { } spot) { _plan.Notes.Add("No free hill for the windmill."); return; }

        if (LayLane(spot, start => spot - Vector2.Normalize(spot - start) * (half + 0.5f), p => Vector2.Distance(p, spot) < half - 1) is not { } lane)
        {
            _plan.Notes.Add("The windmill's hill cannot be reached from the street.");
            return;
        }
        GradeRoad(lane, _plan.LaneWidth, []);
        _plan.Lane = lane;
        _plan.Lanes.Add(lane);
        _plan.Tracks.Add(lane);
        var facing = Vector2.Normalize(lane.Points[^1] - spot);
        var plot = new Plot(FreeId, PlotKind.Windmill, new Obb(spot, new Vector2(half), MathF.Atan2(facing.X, facing.Y)));
        _plan.Plots.Add(plot);
    }

    /// <summary>A track from the nearest street, or null if there is no way around plots and water.</summary>
    /// <param name="end">Where it ends, given where it starts.</param>
    private Polyline? LayLane(Vector2 spot, Func<Vector2, Vector2> end, Func<Vector2, bool> blocked)
    {
        var (nearest, _, along) = _plan.Nearest(spot);
        foreach (float shift in (float[])[0, 15, -15, 30, -30, 50, -50, 75, -75, 100, -100])
        {
            var start = nearest.At(along + shift).Position;
            var route = PathFinder.Route(_terrain, start, end(start), 2, 60, p =>
                !_terrain.Inside(p, 3) || _plan.Plots.Any(q => q.Area.Distance(p) < 1.9f) || blocked(p) || _plan.Castle?.Area.Distance(p) < 3 || _plan.ToWater(p) < 2.5f || AtWall(p, 2.6f) ? float.PositiveInfinity : 0);
            if (route is null) continue;
            var lane = PathFinder.Soften(route, 9, 1.5f);
            // Smoothing may cut a corner across a plot; then keep the exact route.
            return lane.Points.Any(p => _plan.Plots.Any(q => q.Area.Distance(p) < 1.4f) || _plan.ToWater(p) < 1.8f || AtWall(p, 2)) ? new Polyline(route) : lane;
        }
        return null;
    }

    // ---------------------------------------------------------------- buildings

    private void PlaceBuildings(Plot plot)
    {
        var rng = Stream(1000 + plot.Id);
        var a = plot.Area;
        if (_placed.TryGetValue(plot.Id, out var placed))
        {
            foreach (var b in placed.Buildings) Add(plot, _catalog.NeedBuilding(b.Model), b.X, b.Z, b.Turn * MathF.PI / 180);
            return;
        }
        switch (plot.Kind)
        {
            case PlotKind.Chapel: Add(plot, _catalog.Chapel, 0, a.Half.Y - 5.5f - Half(_catalog.Chapel).Y, 0); return;
            case PlotKind.Windmill: Add(plot, _catalog.Mill, 0, 0, 0); return;
            case PlotKind.Watermill: Add(plot, _catalog.Watermill, 0, Half(_catalog.Watermill).Y - a.Half.Y, 0); return;
            case PlotKind.Smithy: Add(plot, _catalog.Trades[Trades.Smithy], 0, a.Half.Y - 6 - Half(_catalog.Trades[Trades.Smithy]).Y, 0); return;
            case PlotKind.Tavern: Add(plot, _catalog.Trades[Trades.Tavern], 0, a.Half.Y - 7.5f - Half(_catalog.Trades[Trades.Tavern]).Y, 0); return;
            case PlotKind.Green: return;
            case PlotKind.Castle or PlotKind.Garrison: Add(plot, _chosen[plot.Id], 0, -Forecourt / 2, 0); return;
            case PlotKind.Hut: Add(plot, _chosen[plot.Id], 0, 0, 0); return;
            case PlotKind.Rowhouse: Add(plot, _chosen[plot.Id], 0, a.Half.Y - RowQuarter.Front - Half(_chosen[plot.Id]).Y, 0); return;
            case PlotKind.Warehouse: Add(plot, _chosen[plot.Id], 0, a.Half.Y - 1.6f - Half(_chosen[plot.Id]).Y, 0); return;
            case PlotKind.Townhouse: Add(plot, _chosen[plot.Id], 0, a.Half.Y - rng.Range(1.15f, 1.5f) - Half(_chosen[plot.Id]).Y, 0); return;
        }

        // The house: long side or narrow side to the street, always with the door towards the street or the yard.
        PlacedBuilding? house = null;
        for (int attempt = 0; attempt < 12 && house is null; attempt++)
        {
            int model = _catalog.Houses[rng.Index(_catalog.Houses.Count)];
            var plan = _catalog.Models[model].Plan!;
            float keep = plan.Clearance + 0.7f, setback = rng.Range(1.6f, 3.2f), roomForDoor = (plan.Hall.Porch ? 1.3f : 0) + 3.3f;
            if (rng.Chance(_style.House.GableToStreet) && _recipe.HomeShape != HomeShape.Drawn || plan.Turned)
            {
                // Turned a quarter: its front looks along the plot, so it moves to the opposite edge to leave a yard.
                int turn = rng.Chance(0.5f) && !plan.Turned ? 1 : -1;
                float x = -turn * (a.Half.X - keep - plan.Half.Y), z = a.Half.Y - setback - plan.Clearance - plan.Half.X;
                if (a.Half.X * 2 - keep - plan.Half.Y * 2 < roomForDoor + 1) continue;
                house = Try(model, x, z, turn * MathF.PI / 2);
            }
            else
            {
                float room = a.Half.X - keep - plan.Half.X;
                if (room < 0) continue;
                house = Try(model, rng.Signed() * room, a.Half.Y - MathF.Max(setback + plan.Clearance, roomForDoor) - plan.Half.Y, 0);
            }
        }
        if (house is null) { _plan.Plots.Remove(plot); return; }

        if (plot.Kind != PlotKind.Farm) return;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            int model = _catalog.Barns[rng.Index(_catalog.Barns.Count)];
            var plan = _catalog.Models[model].Plan!;
            bool turned = rng.Chance(0.35f);
            int turn = rng.Chance(0.5f) ? 1 : -1;
            float keep = plan.Clearance + 0.6f, hx = turned ? plan.Half.Y : plan.Half.X, hz = turned ? plan.Half.X : plan.Half.Y;
            float room = a.Half.X - keep - hx;
            if (room < 0) continue;
            float x = turned ? -turn * room : rng.Signed() * room;
            if (Try(model, x, -a.Half.Y + keep + hz, turned ? turn * MathF.PI / 2 : 0) is not null) return;
        }

        PlacedBuilding? Try(int model, float x, float z, float turn)
        {
            var building = Locate(plot, model, x, z, turn);
            var plan = building.Plan;
            if (building.Footprint.Corners().Any(c => !a.Grow(-0.4f).Contains(c))) return null;
            var door = building with { ApproachLength = plan.Kind == BuildingKind.Barn ? 3 : 1.6f };
            if (!a.Grow(-0.8f).Contains(door.Foot)) return null;
            foreach (var other in _plan.Buildings.Where(o => o.Plot == plot.Id))
            {
                var otherDoor = other with { ApproachLength = 1.8f };
                if (other.Footprint.Grow(other.Plan.Clearance + plan.Clearance + 1.2f).Overlaps(building.Footprint)
                    || door.ApproachArea.Grow(0.6f).Overlaps(other.Footprint) || otherDoor.ApproachArea.Grow(0.8f).Overlaps(building.Footprint)) return null;
            }
            _plan.Buildings.Add(building);
            return building;
        }
    }

    private Vector2 Half(int model) => _catalog.Models[model].Plan!.Half;
    private void Add(Plot plot, int model, float x, float z, float turn) => _plan.Buildings.Add(Locate(plot, model, x, z, turn));

    private PlacedBuilding Locate(Plot plot, int model, float x, float z, float turn)
    {
        var plan = _catalog.Models[model].Plan!;
        return new PlacedBuilding(plot.Id, model, plan, new Obb(plot.Area.ToWorld(x, z), plan.Half, plot.Area.Yaw + turn));
    }

    // ---------------------------------------------------------------- ground

    /// <summary>
    /// Eases the slope under each building until the foundation can take up the rest. The hill stays a hill:
    /// ground that is already gentle enough is not touched.
    /// </summary>
    private void LevelGround()
    {
        float edge = _recipe.StreetWidth / 2 + 0.6f;
        foreach (var building in _plan.Buildings)
        {
            // Mills need a level yard for the ladder and the sails as well.
            bool mill = building.Plan.OnMillHill;
            var pad = building.Footprint.Grow(mill ? 2.5f : 0.5f);
            var (min, max) = _terrain.RangeIn(pad);
            float range = max - min, middle = (min + max) / 2, keep = MathF.Min(1, (mill ? 0.4f : MaxDropUnderBuilding) / MathF.Max(range, 0.01f));
            if (keep >= 1) continue;
            float fade = MathF.Max(4, range * 2.6f);
            _terrain.Edit((p, h) =>
            {
                float distance = pad.Distance(p);
                if (distance >= fade) return h;
                float weight = Curve.Smooth(fade, 0, distance) * Curve.Smooth(edge, edge + 2.5f, ToStreet(p)) * Curve.Smooth(0.5f, 3, _plan.ToWater(p));
                return h + ((h - middle) * keep + middle - h) * weight;
            });
        }
    }

    /// <summary>An even slope from the street into the yard, so no gate ends up on a bank.</summary>
    private void EaseEntrance(Plot plot)
    {
        if (_plan.Buildings.FirstOrDefault(b => b.Plot == plot.Id) is not { } house) return;
        float x = GateFor(plot, house), inside = MathF.Max(1.5f, MathF.Min(5, plot.Area.Half.Y - plot.Area.ToLocal(house.Door).Y));
        Vector2 gate = plot.Area.ToWorld(x, plot.Area.Half.Y), end = plot.Area.ToWorld(x, plot.Area.Half.Y - inside);
        if (IsPlaced(plot) && ToStreet(gate) > 14) return;
        var road = _plan.Nearest(gate);
        var middle = road.Street.At(road.Along).Position;
        var start = middle + Vector2.Normalize(gate - middle) * (_recipe.StreetWidth / 2 + 0.2f);
        var line = new Polyline([start, end]);
        float from = _terrain.HeightAt(start), to = _terrain.HeightAt(end), edge = _recipe.StreetWidth / 2;
        _terrain.Edit((p, h) =>
        {
            var (distance, along) = line.Closest(p);
            if (distance > 5) return h;
            float weight = Curve.Smooth(5, 1.1f, distance) * Curve.Smooth(edge, edge + 0.8f, _plan.Nearest(p).Distance) * Curve.Smooth(0.5f, 3, _plan.ToWater(p));
            return h + (from + (to - from) * along / line.Length - h) * weight;
        });
    }

    /// <summary>Gates are opposite the main door, as far as the plot allows.</summary>
    private static float GateFor(Plot plot, PlacedBuilding house)
    {
        float limit = plot.Area.Half.X - (plot.Kind is PlotKind.Townhouse or PlotKind.Rowhouse or PlotKind.Warehouse ? 0.6f : 2);
        return Math.Clamp(plot.Area.ToLocal((house with { ApproachLength = 1 }).Foot).X, -limit, limit);
    }

    /// <summary>Puts floors just above the highest ground around the foundation and picks steps or a ramp for the way down.</summary>
    private void SetFloors()
    {
        for (int i = _plan.Buildings.Count - 1; i >= 0; i--)
        {
            var building = _plan.Buildings[i];
            // The ground right outside the door counts too, or a door facing uphill would open into the slope.
            float min = _terrain.RangeIn(building.Footprint).Min;
            float max = MathF.Max(_terrain.RangeIn(building.Footprint.Grow(0.3f)).Max, _terrain.RangeIn((building with { ApproachLength = 2 }).ApproachArea).Max);
            var placed = building with { Floor = max + FloorAboveGround };
            var ready = placed.Floor - min > BuildingPlan.FoundationDepth - 0.3f ? null : WithApproach(placed);
            if (ready is null && _placed.ContainsKey(building.Plot)) ready = placed with { ApproachLength = building.Plan.Hall.Porch ? PorchReach : 0.3f };
            if (ready is not null) _plan.Buildings[i] = ready;
            else Drop(building);
        }
    }

    /// <summary>The last word on doors: in rare cases yard clutter closes a gap the paths had counted on.</summary>
    private void RemoveUnreachable()
    {
        var walk = new Walkability(_plan);
        foreach (var building in _plan.Buildings.Where(b => !_placed.ContainsKey(b.Plot) && !walk.CanReach(b)).ToList())
        {
            var foot = building.Foot;
            _plan.Paths.RemoveAll(p => p.Points.Length > 0 && Vector2.Distance(p.Points[0], foot) < 0.1f);
            Drop(building);
        }
    }

    private void Drop(PlacedBuilding building)
    {
        _plan.Buildings.Remove(building);
        if (building.Plan.Kind is BuildingKind.Keep) _plan.Notes.Add("Nobody could have reached the door of the keep.");
        else if (building.Plan.Kind is BuildingKind.House or BuildingKind.FishingHut or BuildingKind.Warehouse or BuildingKind.Barracks or BuildingKind.Armoury)
        {
            // A plot without a home is not a plot.
            _plan.Buildings.RemoveAll(b => b.Plot == building.Plot);
            _plan.Plots.RemoveAll(p => p.Id == building.Plot);
        }
        else if (building.Plan.Kind != BuildingKind.Barn) _plan.Notes.Add($"The ground is too steep for the {building.Plan.Name.ToLowerInvariant()}.");
    }

    private PlacedBuilding? WithApproach(PlacedBuilding b)
    {
        float Drop(float reach) => b.Floor - _terrain.HeightAt(b.Footprint.ToWorld(b.Plan.DoorX, b.Plan.DoorZ + reach));
        if (b.Plan.Kind == BuildingKind.PostMill)
            return Drop(BuildingMesher.MillStairReach) < 0.7f ? b with { ApproachLength = BuildingMesher.MillStairReach } : null;
        float porch = b.Plan.Hall.Porch ? PorchReach : 0;
        if (b.Plan.HasRamp)
        {
            for (int n = 1; n <= Catalog.MaxRamps; n++)
            {
                float rise = n * Catalog.RampRise, length = rise / PropMesher.RampSlope;
                if (Drop(length) <= rise + 0.02f) return b with { Approach = _catalog["Ramp" + n], ApproachLength = length };
            }
            return null;
        }
        for (int n = 0; n <= Catalog.MaxSteps; n++)
        {
            float length = porch + n * PropMesher.StepRun;
            if (Drop(length + 0.1f) <= (n + 1) * PropMesher.StepRise + 0.05f) return b with { Approach = n == 0 ? null : _catalog["Steps" + n], ApproachLength = length };
        }
        return null;
    }

    public const float PorchReach = 1.25f - BuildingPlan.PlinthMargin;
}
