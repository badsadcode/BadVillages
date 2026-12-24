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

    /// <param name="land">Existing ground to build on. Without it the recipe makes its own hills.</param>
    public static VillagePlan Plan(VillageRecipe recipe, Land? land = null) => new Planner(recipe.Checked(), land).Run();

    private Planner(VillageRecipe recipe, Land? land)
    {
        _recipe = recipe;
        _seed = recipe.Seed;
        _style = BuildingStyle.Find(recipe.Style);
        _catalog = new Catalog(recipe, _style);
        _terrain = Terrain.Create(recipe, land);
        _plan = new VillagePlan { Recipe = recipe, Style = _style, Catalog = _catalog, Terrain = _terrain, Street = LayStreet() };
    }

    private VillagePlan Run()
    {
        GradeRoad(_plan.Street, _recipe.StreetWidth);
        DividePlots();
        if (_recipe.Landmark is Landmark.Windmill or Landmark.Both) PlaceWindmill();
        foreach (var plot in _plan.Plots.ToList()) PlaceBuildings(plot);
        // Twice, because easing the slope under one building can tilt the ground of the next.
        LevelGround();
        LevelGround();
        foreach (var plot in _plan.Plots.Where(p => p.Kind is not (PlotKind.Green or PlotKind.Windmill))) EaseEntrance(plot);
        _terrain.SnapToLand();
        SetFloors();
        _occupied = new Occupancy(_terrain);
        MarkRoads();
        foreach (var plot in _plan.Plots.ToList()) FurnishPlot(plot);
        LayFields();
        Scatter();
        RemoveUnreachable();
        PlaceInstances();
        if (_plan.Homes < (int)_recipe.Homes) _plan.Notes.Add($"{_plan.Homes} of {(int)_recipe.Homes} homes fit. More land, narrower plots or gentler hills make room.");
        return _plan;
    }

    private Rng Stream(int salt) => new(Rng.Key(_seed, salt));

    // ---------------------------------------------------------------- street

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

    /// <summary>Flattens the ground across a road and evens it out along it.</summary>
    private void GradeRoad(Polyline road, float width)
    {
        const float step = 2;
        int n = (int)(road.Length / step) + 1;
        var raw = Enumerable.Range(0, n + 1).Select(i => _terrain.HeightAt(road.At(i * step).Position)).ToArray();
        var even = new float[raw.Length];
        for (int i = 0; i < raw.Length; i++)
        {
            float sum = 0, weights = 0;
            for (int k = -8; k <= 8; k++)
            {
                float w = MathF.Exp(-k * k / 24f);
                sum += w * raw[Math.Clamp(i + k, 0, raw.Length - 1)];
                weights += w;
            }
            even[i] = sum / weights;
        }
        float core = width / 2 + 0.6f, fade = 7;
        _terrain.Edit((p, h) =>
        {
            var (distance, along) = road.Closest(p);
            if (distance > core + fade) return h;
            float at = along / step; int i = Math.Min((int)at, even.Length - 2);
            float target = even[i] + (even[i + 1] - even[i]) * (at - i);
            return h + (target - h) * Curve.Smooth(core + fade, core, distance);
        });
    }

    // ---------------------------------------------------------------- plots

    private void DividePlots()
    {
        var rng = Stream(300);
        float middle = _plan.Street.Length / 2 + rng.Signed() * 8;
        float verge = _recipe.StreetWidth / 2 + 1.1f;
        int chapelSide = rng.Chance(0.5f) ? 1 : -1;
        // How far each side of the street is taken, towards its end [0] and its start [1].
        float[] left = [middle, middle], right = [middle, middle];
        if (_recipe.Landmark is Landmark.Chapel or Landmark.Both)
        {
            var plan = _catalog.Models[_catalog.Chapel].Plan!;
            if (!Centre(PlotKind.Chapel, chapelSide, plan.Half.X * 2 + 11, plan.Half.Y * 2 + 10)) _plan.Notes.Add("No level spot for the chapel beside the street.");
        }
        Centre(PlotKind.Green, -chapelSide, 15, 13);

        int homes = (int)_recipe.Homes, built = 0;
        bool[] full = new bool[4];
        for (int turn = 0; built < homes && !full.All(f => f); turn++)
        {
            int q = turn % 4, side = q < 2 ? 1 : -1, way = q % 2;
            if (full[q]) continue;
            var cursors = side > 0 ? left : right;
            float sign = way == 0 ? 1 : -1, width = _recipe.PlotWidth * rng.Range(0.88f, 1.15f), depth = _recipe.PlotDepth * rng.Range(0.88f, 1.1f);
            var kind = rng.Chance(_recipe.Farms) ? PlotKind.Farm : PlotKind.Home;
            if (kind == PlotKind.Home) depth *= 0.82f;
            float gap = _recipe.Spacing * rng.Range(0.6f, 1.4f);
            bool placed = false;
            while (!placed)
            {
                float at = cursors[way] + sign * (gap + width / 2);
                if (at < width / 2 + 5 || at > _plan.Street.Length - width / 2 - 5) break;
                foreach (float shrink in (float[])[1, 0.85f, 0.72f])
                    if (TryPlot(kind, side, at, width, depth * shrink)) { placed = true; break; }
                cursors[way] += sign * (placed ? gap + width : 3);
            }
            if (placed) built++; else full[q] = true;
        }

        bool Centre(PlotKind kind, int side, float width, float depth)
        {
            var cursors = side > 0 ? left : right;
            // The most level spot wins, with a small preference for the middle of the village.
            float? best = null;
            float lowest = float.MaxValue;
            for (float shift = -40; shift <= 40; shift += 5)
            {
                if (!TryPlot(kind, side, middle + shift, width, depth)) continue;
                var (min, max) = _terrain.RangeIn(_plan.Plots[^1].Area);
                _plan.Plots.RemoveAt(_plan.Plots.Count - 1);
                if (max - min + MathF.Abs(shift) * 0.03f < lowest) (best, lowest) = (shift, max - min + MathF.Abs(shift) * 0.03f);
            }
            if (best is not { } chosen || !TryPlot(kind, side, middle + chosen, width, depth)) return false;
            cursors[0] = middle + chosen + width / 2;
            cursors[1] = middle + chosen - width / 2;
            return true;
        }

        bool TryPlot(PlotKind kind, int side, float at, float width, float depth)
        {
            var (position, tangent) = _plan.Street.At(at);
            var away = new Vector2(-tangent.Y, tangent.X) * side;
            // Local +Z points back at the street.
            var area = new Obb(position + away * (verge + depth / 2), new Vector2(width, depth) / 2, MathF.Atan2(-away.X, -away.Y));
            if (area.Corners().Any(c => !_terrain.Inside(c, 3))) return false;
            if (_plan.Plots.Any(p => p.Area.Grow(0.25f).Overlaps(area))) return false;
            if (_plan.Street.Points.Any(p => area.Distance(p) < _recipe.StreetWidth / 2 + 0.4f)) return false;
            float front = _terrain.HeightAt(area.ToWorld(0, depth / 2)), back = _terrain.HeightAt(area.ToWorld(0, -depth / 2));
            float left_ = _terrain.HeightAt(area.ToWorld(-width / 2, 0)), right_ = _terrain.HeightAt(area.ToWorld(width / 2, 0));
            if (MathF.Abs(front - back) / depth > 0.42f || MathF.Abs(left_ - right_) / width > 0.36f) return false;
            _plan.Plots.Add(new Plot(_plan.Plots.Count, kind, area));
            return true;
        }
    }

    /// <summary>Mills want wind: the highest free spot not too far from the street, with a track leading up.</summary>
    private void PlaceWindmill()
    {
        float half = 7.5f;
        Vector2? best = null;
        float bestScore = float.MinValue;
        for (float z = -_recipe.Size / 2 + 20; z <= _recipe.Size / 2 - 20; z += 4)
            for (float x = -_recipe.Size / 2 + 20; x <= _recipe.Size / 2 - 20; x += 4)
            {
                var p = new Vector2(x, z);
                float street = _plan.Street.Closest(p).Distance;
                if (street < 20 || _plan.Plots.Any(q => q.Area.Distance(p) < half * 1.5f)) continue;
                float score = _terrain.HeightAt(p) - street * 0.035f - _terrain.SlopeAt(p) * 8;
                if (score > bestScore) (best, bestScore) = (p, score);
            }
        if (best is not { } spot) { _plan.Notes.Add("No free hill for the windmill."); return; }

        var (_, along) = _plan.Street.Closest(spot);
        List<Vector2>? route = null;
        foreach (float shift in (float[])[0, 15, -15, 30, -30, 50, -50, 75, -75, 100, -100])
        {
            var start = _plan.Street.At(along + shift).Position;
            var toMill = Vector2.Normalize(spot - start);
            route = PathFinder.Route(_terrain, start, spot - toMill * (half + 0.5f), 2, 60, p =>
                !_terrain.Inside(p, 3) || _plan.Plots.Any(q => q.Area.Distance(p) < 1.9f) || Vector2.Distance(p, spot) < half - 1 ? float.PositiveInfinity : 0);
            if (route is not null) break;
        }
        if (route is null) { _plan.Notes.Add("The windmill's hill cannot be reached from the street."); return; }
        var lane = PathFinder.Soften(route, 9, 1.5f);
        // Smoothing may cut a corner across a plot; then keep the exact route.
        if (lane.Points.Any(p => _plan.Plots.Any(q => q.Area.Distance(p) < 1.4f))) lane = new Polyline(route);
        _plan.Lane = lane;
        GradeRoad(lane, _plan.LaneWidth);
        var facing = Vector2.Normalize(lane.Points[^1] - spot);
        var plot = new Plot(_plan.Plots.Count, PlotKind.Windmill, new Obb(spot, new Vector2(half), MathF.Atan2(facing.X, facing.Y)));
        _plan.Plots.Add(plot);
    }

    // ---------------------------------------------------------------- buildings

    private void PlaceBuildings(Plot plot)
    {
        var rng = Stream(1000 + plot.Id);
        var a = plot.Area;
        switch (plot.Kind)
        {
            case PlotKind.Chapel: Add(plot, _catalog.Chapel, 0, a.Half.Y - 5.5f - Half(_catalog.Chapel).Y, 0); return;
            case PlotKind.Windmill: Add(plot, _catalog.Mill, 0, 0, 0); return;
            case PlotKind.Green: return;
        }

        // The house: long side or narrow side to the street, always with the door towards the street or the yard.
        PlacedBuilding? house = null;
        for (int attempt = 0; attempt < 12 && house is null; attempt++)
        {
            int model = _catalog.Houses[rng.Index(_catalog.Houses.Count)];
            var plan = _catalog.Models[model].Plan!;
            float keep = plan.Clearance + 0.7f, setback = rng.Range(1.6f, 3.2f), roomForDoor = (plan.Hall.Porch ? 1.3f : 0) + 3.3f;
            if (rng.Chance(_style.House.GableToStreet))
            {
                // Turned a quarter: its front looks along the plot, so it moves to the opposite edge to leave a yard.
                int turn = rng.Chance(0.5f) ? 1 : -1;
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
            bool mill = building.Plan.Kind is BuildingKind.PostMill or BuildingKind.TowerMill;
            var pad = building.Footprint.Grow(mill ? 2.5f : 0.5f);
            var (min, max) = _terrain.RangeIn(pad);
            float range = max - min, middle = (min + max) / 2, keep = MathF.Min(1, (mill ? 0.4f : MaxDropUnderBuilding) / MathF.Max(range, 0.01f));
            if (keep >= 1) continue;
            float fade = MathF.Max(4, range * 2.6f);
            _terrain.Edit((p, h) =>
            {
                float distance = pad.Distance(p);
                if (distance >= fade) return h;
                float weight = Curve.Smooth(fade, 0, distance) * Curve.Smooth(edge, edge + 2.5f, _plan.Street.Closest(p).Distance);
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
        var middle = _plan.Street.At(_plan.Street.Closest(gate).Along).Position;
        var start = middle + Vector2.Normalize(gate - middle) * (_recipe.StreetWidth / 2 + 0.2f);
        var line = new Polyline([start, end]);
        float from = _terrain.HeightAt(start), to = _terrain.HeightAt(end), edge = _recipe.StreetWidth / 2;
        _terrain.Edit((p, h) =>
        {
            var (distance, along) = line.Closest(p);
            if (distance > 5) return h;
            float weight = Curve.Smooth(5, 1.1f, distance) * Curve.Smooth(edge, edge + 0.8f, _plan.Street.Closest(p).Distance);
            return h + (from + (to - from) * along / line.Length - h) * weight;
        });
    }

    /// <summary>Gates are opposite the main door, as far as the plot allows.</summary>
    private static float GateFor(Plot plot, PlacedBuilding house)
    {
        float limit = plot.Area.Half.X - 2;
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
            if (ready is not null) _plan.Buildings[i] = ready;
            else Drop(building);
        }
    }

    /// <summary>The last word on doors: in rare cases yard clutter closes a gap the paths had counted on.</summary>
    private void RemoveUnreachable()
    {
        var walk = new Walkability(_plan);
        foreach (var building in _plan.Buildings.Where(b => !walk.CanReach(b)).ToList())
        {
            var foot = building.Foot;
            _plan.Paths.RemoveAll(p => p.Points.Length > 0 && Vector2.Distance(p.Points[0], foot) < 0.1f);
            Drop(building);
        }
    }

    private void Drop(PlacedBuilding building)
    {
        _plan.Buildings.Remove(building);
        if (building.Plan.Kind == BuildingKind.House)
        {
            // A plot without a home is not a plot.
            _plan.Buildings.RemoveAll(b => b.Plot == building.Plot);
            _plan.Plots.RemoveAll(p => p.Id == building.Plot);
        }
        else if (building.Plan.Kind != BuildingKind.Barn) _plan.Notes.Add($"The ground is too steep for the {building.Plan.Name.ToLowerInvariant()}.");
    }

    private PlacedBuilding? WithApproach(PlacedBuilding b)
    {
        float Drop(float reach) => b.Floor - _terrain.HeightAt(b.Footprint.ToWorld(b.Plan.DoorX, b.Footprint.Half.Y + reach));
        if (b.Plan.Kind == BuildingKind.PostMill)
            return Drop(BuildingMesher.MillStairReach) < 0.7f ? b with { ApproachLength = BuildingMesher.MillStairReach } : null;
        float porch = b.Plan.Hall.Porch ? PorchReach : 0;
        if (b.Plan.Kind == BuildingKind.Barn)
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
