using System.Numerics;

namespace BadVillages.Core;

public sealed partial class Planner
{
    private Occupancy _occupied = null!;

    private void MarkRoads()
    {
        foreach (var street in _plan.Streets) _occupied.Take(street, _recipe.StreetWidth / 2 + 0.4f);
        foreach (var track in _plan.Tracks) _occupied.Take(track, _plan.LaneWidth / 2 + 0.3f);
        foreach (var pond in _plan.Ponds) _occupied.Take(pond.Shore, 0.5f);
        if (_sea is { } sea) _occupied.Take(p => sea.Distance(p) < 0.5f);
        foreach (var pier in _plan.Piers) _occupied.Take(new Obb(pier.Root, new Vector2(1.6f, 2.5f), pier.Area.Yaw));
        foreach (var stream in _plan.Watercourses) _occupied.Take(stream.Line, stream.Width / 2 + 0.6f);
        foreach (var bridge in _plan.Bridges) _occupied.Take(bridge.Area.Grow(0.4f));
        foreach (var b in _plan.Buildings)
        {
            _occupied.Take(b.Footprint.Grow(0.35f));
            _occupied.Take(b.ApproachArea.Grow(0.3f));
        }
        // Nobody leaves a tree where it helps an attacker, least of all in front of a gate.
        foreach (var solid in _plan.Ramparts.SelectMany(w => w.Solids())) _occupied.Take(solid.Grow(2));
        foreach (var gate in _plan.Ramparts.SelectMany(w => w.Gates)) _occupied.Take(new Obb(gate.Area.ToWorld(0, gate.Kind == GateKind.Street ? 9 : 1), gate.Area.Half + new Vector2(1, gate.Kind == GateKind.Street ? 9 : 2), gate.Area.Yaw));
    }

    // ---------------------------------------------------------------- one plot

    private void FurnishPlot(Plot plot)
    {
        var rng = Stream(2000 + plot.Id);
        var buildings = _plan.Buildings.Where(b => b.Plot == plot.Id).ToList();
        if (plot.Kind == PlotKind.Green) { FurnishGreen(plot, rng); return; }
        if (buildings.Count == 0) return; // its landmark did not fit
        if (plot.Kind is PlotKind.Castle or PlotKind.Garrison) { FurnishBailey(buildings[0], rng); return; }
        if (plot.Kind == PlotKind.Hut) { FurnishHut(plot, buildings[0], rng); return; }
        if (plot.Kind is PlotKind.Windmill or PlotKind.Watermill)
        {
            if ((_plan.Lane is { } lane && !IsPlaced(plot) ? new Polyline([lane.Points[^1], buildings[0].Foot]) : ToRoadFrom(buildings[0].Foot)) is { } path)
            {
                _plan.Paths.Add(path);
                if (plot.Kind == PlotKind.Watermill) _occupied.Take(path, 0.8f);
            }
            if (plot.Kind == PlotKind.Windmill) return;
            if (rng.Chance(_recipe.Props)) Against(buildings[0], "Barrel", new Vector2(0.38f, 0.38f), rng, true);
            if (rng.Chance(_recipe.Props)) Near(plot, buildings[0].Foot, 5, "Cart", new Vector2(0.9f, 1.9f), rng);
            return;
        }

        plot = plot with { GateX = GateFor(plot, buildings[0]) };
        _plan.Plots[_plan.Plots.FindIndex(p => p.Id == plot.Id)] = plot;
        if (plot.Kind == PlotKind.Warehouse) { FurnishWarehouse(buildings[0], rng); return; }
        if (plot.Kind == PlotKind.Rowhouse) { FurnishRowhouse(buildings[0], rng); return; }
        if (plot.Kind == PlotKind.Townhouse)
        {
            // Out of the door and into the street.
            if (ToRoadFrom(buildings[0].Foot) is { } step)
            {
                _plan.Paths.Add(step);
                _occupied.Take(step, 0.7f);
            }
            FurnishBackyard(plot, buildings[0], rng);
            return;
        }
        foreach (var building in buildings)
        {
            if (PathToGate(plot, building, buildings) is { } path)
            {
                _plan.Paths.Add(path);
                _occupied.Take(path, 0.7f);
            }
            else if (IsPlaced(plot)) { } // it stays where somebody wants it, path or not
            else if (building.Plan.Kind == BuildingKind.Barn) Drop(building);
            else { Drop(building); return; }
        }
        buildings = [.. _plan.Buildings.Where(b => b.Plot == plot.Id)];
        // The way from the gate to the road.
        if (ToRoadFrom(plot.Gate) is { } out_)
        {
            _plan.Paths.Add(out_);
            _occupied.Take(out_, 0.7f);
        }

        if (plot.Kind is PlotKind.Smithy or PlotKind.Tavern) { FurnishTrade(plot, buildings[0], rng); return; }
        bool fenced = plot.Kind == PlotKind.Chapel ? _recipe.Fences > 0 : rng.Chance(_recipe.Fences);
        if (fenced && RoomForFence(plot)) Fence(plot);

        if (plot.Kind == PlotKind.Chapel) { FurnishChurchyard(plot, buildings[0], rng); return; }
        var house = buildings[0];
        if (plot.Kind != PlotKind.Barn) PlantGarden(plot, rng);
        var barn = buildings.Skip(1).FirstOrDefault();
        float props = _recipe.Props;
        if (rng.Chance(props)) Against(house, "Woodpile", new Vector2(1.1f, 0.45f), rng, false);
        if (rng.Chance(props * 0.7f)) Against(house, "Barrel", new Vector2(0.38f, 0.38f), rng, true);
        if (rng.Chance(props * 0.5f)) Against(house, "Bench", new Vector2(0.85f, 0.25f), rng, true);
        if (barn is not null)
        {
            if (rng.Chance(props)) Near(plot, barn.Foot, 7, "Cart", new Vector2(0.9f, 1.9f), rng);
            if (rng.Chance(props * 0.6f)) Against(barn, "Barrel", new Vector2(0.38f, 0.38f), rng, true);
            if (rng.Chance(props * 0.6f)) Near(plot, barn.Foot, 6, "Trough", new Vector2(1, 0.4f), rng);
            if (rng.Chance(props)) Near(plot, barn.Footprint.Center, 11, "Haystack", new Vector2(1.6f, 1.6f), rng);
        }
        for (int i = 0; i < 5; i++)
        {
            if (!rng.Chance(_recipe.Trees)) continue;
            var spot = plot.Area.ToWorld(rng.Signed() * (plot.Area.Half.X - 1.8f), -plot.Area.Half.Y + 1.8f + rng.Value() * (plot.Area.Half.Y * 1.3f - 2));
            Prop("TreeFruit", spot, rng.Range(0, MathF.Tau), new Vector2(1.1f), rng.Range(0.85f, 1.15f), new Vector2(0.25f));
        }
    }

    /// <summary>A yard behind a house in a row, with a gate at its far end if there is a fence.</summary>
    private void FurnishBackyard(Plot plot, PlacedBuilding house, Rng rng)
    {
        float wall = plot.Area.ToLocal(house.Footprint.ToWorld(0, -house.Footprint.Half.Y)).Y, x = plot.Area.Half.X - 0.1f, z = -plot.Area.Half.Y + 0.3f;
        bool yard = wall - z > 4, fenced = rng.Chance(_recipe.Fences) && RoomForFence(plot);
        if (rng.Chance(_recipe.Props * 0.35f)) Against(house, "Barrel", new Vector2(0.38f, 0.38f), rng, true);
        if (rng.Chance(_recipe.Props * 0.35f)) Against(house, "Bench", new Vector2(0.85f, 0.25f), rng, true);
        if (!yard) return;
        if (fenced)
        {
            float gate = PropMesher.GateWidth / 2, at = rng.Signed() * (x - gate - 0.6f);
            var kind = PickFence(plot, _recipe.YardFence, _style.YardFence, _style.OtherFences.Yard, 2, 0);
            Fence(plot.Area, new(x, wall), new(x, z), kind);
            Fence(plot.Area, new(x, z), new(at + gate, z), kind);
            _plan.Fences.Add(new FenceRun(plot.Area.ToWorld(at + gate, z), plot.Area.ToWorld(at - gate, z), kind, true));
            Fence(plot.Area, new(at - gate, z), new(-x, z), kind);
            Fence(plot.Area, new(-x, z), new(-x, wall), kind);
        }
        var behind = plot with { Area = new Obb(plot.Area.ToWorld(0, (wall + z) / 2), new Vector2(plot.Area.Half.X, (wall - z) / 2), plot.Area.Yaw) };
        if (rng.Chance(0.7f)) PlantGarden(behind, rng);
        if (rng.Chance(_recipe.Props)) Near(behind, behind.Area.Center, 5, "Woodpile", new Vector2(1.1f, 0.45f), rng);
        if (rng.Chance(_recipe.Props * 0.6f)) Near(behind, behind.Area.Center, 5, "Barrel", new Vector2(0.38f), rng);
        if (rng.Chance(_recipe.Trees)) Near(behind, behind.Area.Center, 5, "TreeFruit", new Vector2(1.1f), rng, 1, new Vector2(0.25f));
    }

    private Polyline? PathToGate(Plot plot, PlacedBuilding building, List<PlacedBuilding> all)
    {
        var inner = plot.Area.Grow(-1f);
        float Penalty(Vector2 p)
        {
            var l = plot.Area.ToLocal(p);
            bool atGate = MathF.Abs(l.X - plot.GateX) < 0.5f && l.Y > 0;
            if (!inner.Contains(p) && !atGate) return float.PositiveInfinity;
            foreach (var b in all)
                if (b.Distance(p) < 0.5f || b.ApproachArea.Distance(p) < 0.25f) return float.PositiveInfinity;
            return _terrain.SlopeAt(p) > MaxWalkSlope ? float.PositiveInfinity : 0;
        }
        var route = PathFinder.Route(_terrain, building.Foot, plot.Gate, 0.5f, 6, Penalty);
        return route is null || route.Count < 2 ? null : PathFinder.Soften(route, 2.2f, 0.6f);
    }

    /// <summary>Steepest ground a villager will walk on, rise over run.</summary>
    public const float MaxWalkSlope = 0.75f;

    /// <summary>What a plot is fenced with: what the recipe says, or the style's usual kind, or sometimes another that suits it.</summary>
    /// <param name="most">Other kinds in one village. Each costs up to three draw calls.</param>
    /// <param name="use">Keeps the dice for yards, farms and chapels apart.</param>
    private FenceKind PickFence(Plot plot, FenceKind? wish, FenceKind usual, FenceKind[] others, int most, int use)
    {
        var kind = wish ?? usual;
        if (wish is null && others.Length > 0 && _recipe.FenceVariety > 0)
        {
            var here = others.OrderBy(k => Noise.Hash((int)k, 40 + use, _seed)).Take(most).ToArray();
            var rng = Stream(60000 + plot.Id * 4 + use);
            if (rng.Chance(_recipe.FenceVariety)) kind = here[(int)(rng.Value() * 0.999f * here.Length)];
        }
        if (wish is null && use < 2 && _recipe.DryStone && _style.DryStone.Contains(kind)) kind = FenceKind.DryStone;
        _catalog.NeedFence(kind);
        return kind;
    }

    private void Fence(Plot plot)
    {
        var a = plot.Area;
        float x = a.Half.X - 0.3f, z = a.Half.Y - 0.3f, gate = PropMesher.GateWidth / 2;
        var front = plot.Kind == PlotKind.Chapel ? PickFence(plot, _recipe.ChapelFence, _style.ChapelFence, _style.OtherFences.Chapel, 1, 2) : PickFence(plot, _recipe.YardFence, _style.YardFence, _style.OtherFences.Yard, 2, 0);
        var rest = plot.Kind == PlotKind.Farm ? PickFence(plot, _recipe.FarmFence, FenceKind.Rail, _style.OtherFences.Farm, 1, 1) : front;
        void Run(Vector2 from, Vector2 to, FenceKind kind) => Fence(a, from, to, kind);
        Run(new(-x, z), new(plot.GateX - gate, z), front);
        _plan.Fences.Add(new FenceRun(a.ToWorld(plot.GateX - gate, z), a.ToWorld(plot.GateX + gate, z), front, true));
        Run(new(plot.GateX + gate, z), new(x, z), front);
        Run(new(x, z), new(x, -z), rest);
        Run(new(x, -z), new(-x, -z), rest);
        Run(new(-x, -z), new(-x, z), rest);
    }

    /// <summary>Panels from one spot to another, in the coordinates of a plot.</summary>
    private void Fence(Obb a, Vector2 from, Vector2 to, FenceKind kind)
    {
        float length = Vector2.Distance(from, to);
        int n = Math.Max(1, (int)MathF.Round(length / PropMesher.PanelLength));
        for (int i = 0; i < n; i++)
        {
            Vector2 p = Vector2.Lerp(from, to, i / (float)n), q = Vector2.Lerp(from, to, (i + 1f) / n);
            Vector2 wp = a.ToWorld(p.X, p.Y), wq = a.ToWorld(q.X, q.Y), middle = (wp + wq) / 2, d = Vector2.Normalize(wq - wp);
            // Neighbours share a fence instead of building two side by side.
            if (_plan.Fences.Any(f => Vector2.Distance((f.From + f.To) / 2, middle) < 1.9f && MathF.Abs(Vector2.Dot(Vector2.Normalize(f.To - f.From), d)) > 0.9f && !a.Contains((f.From + f.To) / 2))) continue;
            _plan.Fences.Add(new FenceRun(wp, wq, kind));
            _occupied.Take(new Obb(middle, new Vector2(Vector2.Distance(wp, wq) / 2, 0.15f), MathF.Atan2(-d.Y, d.X)));
        }
    }

    private void PlantGarden(Plot plot, Rng rng)
    {
        for (int attempt = 0; attempt < 24; attempt++)
        {
            int columns = 2 + rng.Index(2), rows = 3 + rng.Index(3);
            const float spacing = 0.95f;
            var half = new Vector2(columns, rows * spacing / 2);
            var inner = plot.Area.Half - half - new Vector2(1.1f);
            if (inner.X < 0 || inner.Y < 0) continue;
            var area = new Obb(plot.Area.ToWorld(rng.Signed() * inner.X, rng.Signed() * inner.Y), half, plot.Area.Yaw);
            var (min, max) = _terrain.RangeIn(area);
            if (!_occupied.Free(area) || max - min > 1.4f) continue;
            _occupied.Take(area.Grow(0.2f));
            _plan.Gardens.Add(area);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                    Slanted("Crops", area.ToWorld((c - (columns - 1) / 2f) * 2, (r - (rows - 1) / 2f) * spacing), area.Yaw);
            return;
        }
    }

    private void FurnishGreen(Plot plot, Rng rng)
    {
        var well = plot.Area.ToWorld(rng.Signed() * 2, 0.5f);
        var path = ToRoadFrom(well);
        if (path is not null) _plan.Paths.Add(new Polyline([path.Points[1], well]));
        Prop("Well", well, plot.Area.Yaw, new Vector2(1.3f, 1.2f), 1, new Vector2(1.1f, 0.95f));
        if (path is not null) _occupied.Take(path, 0.8f);
        Near(plot, well, 4.5f, "Trough", new Vector2(1, 0.45f), rng);
        Near(plot, well, 6, "Bench", new Vector2(0.9f, 0.4f), rng);
        if (_recipe.Trees > 0) Near(plot, well, 7, _catalog.Models[_catalog.Trees[0]].Name, new Vector2(1.6f), rng, 1.1f, new Vector2(0.35f));
    }

    /// <summary>Open to the street, with whatever customers need in front.</summary>
    private void FurnishTrade(Plot plot, PlacedBuilding building, Rng rng)
    {
        float props = _recipe.Props;
        var foot = building.Foot;
        if (plot.Kind == PlotKind.Smithy)
        {
            if (rng.Chance(props * 1.3f)) Near(plot, foot, 3.5f, "Anvil", new Vector2(0.45f, 0.35f), rng);
            if (rng.Chance(props * 1.3f)) Near(plot, foot, 5, "Trough", new Vector2(1, 0.4f), rng);
            if (rng.Chance(props)) Near(plot, foot, 7, "Cart", new Vector2(0.9f, 1.9f), rng);
            foreach (var (name, half) in ((string, Vector2)[])[("Woodpile", new(1.1f, 0.45f)), ("Barrel", new(0.38f, 0.38f)), ("Woodpile", new(1.1f, 0.45f))])
                if (rng.Chance(props * 1.2f)) Against(building, name, half, rng, name == "Barrel");
            return;
        }
        for (int i = 0; i < 3; i++) if (rng.Chance(props * 1.2f)) Near(plot, foot, 8, "TavernTable", new Vector2(0.85f, 0.9f), rng);
        foreach (var (name, half) in ((string, Vector2)[])[("Barrel", new(0.38f, 0.38f)), ("Bench", new(0.85f, 0.25f)), ("Barrel", new(0.38f, 0.38f))])
            if (rng.Chance(props * 1.2f)) Against(building, name, half, rng, true);
        if (rng.Chance(props)) Near(plot, foot, 9, "Cart", new Vector2(0.9f, 1.9f), rng);
        if (rng.Chance(props)) Near(plot, foot, 9, "Trough", new Vector2(1, 0.4f), rng);
        if (rng.Chance(props)) Against(building, "Woodpile", new Vector2(1.1f, 0.45f), rng, false);
    }

    private void FurnishChurchyard(Plot plot, PlacedBuilding chapel, Rng rng)
    {
        int side = rng.Chance(0.5f) ? 1 : -1;
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < 5; i++)
                if (rng.Chance(0.75f))
                    Prop("Grave", plot.Area.ToWorld(side * (plot.Area.Half.X - 1.3f - row * 1.4f), plot.Area.Half.Y - 6 - i * 1.7f + rng.Signed() * 0.2f), plot.Area.Yaw + rng.Signed() * 0.12f, new Vector2(0.4f, 0.4f), rng.Range(0.85f, 1.1f));
        if (_recipe.Trees > 0)
            for (int i = 0; i < 2; i++) Near(plot, chapel.Footprint.ToWorld(0, -chapel.Footprint.Half.Y), 9, _catalog.Models[_catalog.Trees[^1]].Name == "TreeFruit" ? _catalog.Models[_catalog.Trees[0]].Name : _catalog.Models[_catalog.Trees[^1]].Name, new Vector2(1.5f), rng, 0.9f, new Vector2(0.35f));
    }

    // ---------------------------------------------------------------- land

    private void LayFields()
    {
        var rng = Stream(400);
        foreach (var plot in _plan.Plots.Where(p => p.Kind is PlotKind.Farm or PlotKind.Home).ToList())
        {
            bool wanted = rng.Chance(_recipe.Fields);
            ulong seed = rng.Next();
            if (!wanted) continue;
            foreach (float depth in (float[])[54, 42, 32, 22, 14])
            {
                var a = plot.Area;
                var area = new Obb(a.ToWorld(0, -a.Half.Y - 2.2f - depth / 2), new Vector2(a.Half.X - 0.4f, depth / 2), a.Yaw);
                if (area.Corners().Any(c => !_terrain.Inside(c, 2)) || !_occupied.Free(area) || _plan.Plots.Any(p => p.Area.Grow(1).Overlaps(area))) continue;
                _plan.Fields.Add(new Field(area, seed));
                if (_recipe.Props > 0 && (seed >> 3) % 3 == 0)
                    for (int i = 0; i < 3; i++) Prop("Haystack", area.ToWorld(-area.Half.X + 3.5f, area.Half.Y - 4 - i * 5.5f), i, new Vector2(1.6f), 0.95f);
                _occupied.Take(area);
                break;
            }
        }
    }

    private void Scatter()
    {
        var rng = Stream(500);
        foreach (var plot in _plan.Plots) _occupied.Take(plot.Area.Grow(1.5f));
        if (_style.StreetGate != StreetGateKind.None) PlaceStreetGate();
        // A shrine greets whoever comes in from outside.
        bool AtBorder(Vector2 p) => !_terrain.Inside(p, _recipe.Size * 0.1f);
        if (_style.Shrine && _plan.Streets.FirstOrDefault(s => !s.IsLoop && (AtBorder(s.Points[0]) || AtBorder(s.Points[^1]))) is { } street)
            foreach (float at in (float[])[14, -14, 20, -20, 26, -26, 34, -34])
            {
                if (!AtBorder(at < 0 ? street.Points[^1] : street.Points[0])) continue;
                var (p, t) = street.At(at < 0 ? street.Length + at : at);
                var away = new Vector2(-t.Y, t.X) * (at < 0 ? -1 : 1);
                if (Prop("Shrine", p + away * (_recipe.StreetWidth / 2 + 1.6f), MathF.Atan2(-away.X, -away.Y), new Vector2(0.6f), 1)) break;
            }
        ulong clumps = rng.Next();
        int attempts = (int)(_recipe.Trees * _recipe.Size * _recipe.Size / 26);
        for (int i = 0; i < attempts; i++)
        {
            var p = new Vector2(rng.Signed(), rng.Signed()) * (_recipe.Size / 2 - 2);
            float density = Noise.Fbm(p.X / 34, p.Y / 34, clumps, 2) + rng.Signed() * 0.35f, turn = rng.Range(0, MathF.Tau), size = rng.Range(0.8f, 1.3f), pick = rng.Value();
            if (density < 0.10f || _terrain.SlopeAt(p) > 0.8f) continue;
            if (pick < 0.2f) { Prop("Bush", p, turn, new Vector2(1), size); continue; }
            // Neighbouring trees tend to be the same kind.
            float kind = (Noise.Value(p.X / 45, p.Y / 45, clumps + 5) * 0.5f + 0.5f) * 0.75f + pick * 0.25f;
            int count = _catalog.Trees.Count(t => _catalog.Models[t].Name != "TreeFruit");
            var name = _catalog.Models[_catalog.Trees.Where(t => _catalog.Models[t].Name != "TreeFruit").ElementAt(Math.Min((int)(kind * count), count - 1))].Name;
            Prop(name, p, turn, new Vector2(name == "TreeBaobab" ? 2 : 1.3f), size, new Vector2(name == "TreeBaobab" ? 1.1f : 0.35f));
        }
    }

    // ---------------------------------------------------------------- props

    /// <param name="half">Free space it needs around it.</param>
    /// <param name="solid">The part nobody can walk through, if smaller.</param>
    private bool Prop(string model, Vector2 at, float yaw, Vector2 half, float scale = 1, Vector2? solid = null)
    {
        var area = new Obb(at, half * scale, yaw);
        if (!_terrain.Inside(at, 1) || !_occupied.Free(area)) return false;
        _occupied.Take(area);
        _plan.Obstacles.Add(new Obb(at, (solid ?? half) * scale, yaw));
        // Trees and tall things stay upright and sink a little; the rest sits on the lowest ground under it.
        float y = solid is null ? _terrain.RangeIn(area).Min + 0.02f : _terrain.HeightAt(at);
        _plan.Instances.Add(new Instance(_catalog[model], new Vector3(at.X, y, at.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), new Vector3(scale)));
        return true;
    }

    /// <summary>Lies on the slope instead of standing upright.</summary>
    private void Slanted(string model, Vector2 at, float yaw)
    {
        var a = new Obb(at, Vector2.One, yaw);
        Vector3 Dir(Vector2 axis) => Vector3.Normalize(_terrain.On(at + axis * 0.8f) - _terrain.On(at - axis * 0.8f));
        Vector3 x = Dir(a.AxisX), up = Vector3.Normalize(Vector3.Cross(Dir(a.AxisZ), x)), z = Vector3.Cross(x, up);
        var turn = Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, up.X, up.Y, up.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
        _plan.Instances.Add(new Instance(_catalog[model], _terrain.On(at), Quaternion.Normalize(turn), Vector3.One));
    }

    private void Against(PlacedBuilding building, string model, Vector2 half, Rng rng, bool front)
    {
        var f = building.Footprint;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            int side = front ? 0 : 1 + rng.Index(3);
            float t = rng.Signed() * 0.85f, gap = half.Y + 0.6f;
            var (at, yaw) = side switch
            {
                0 => (f.ToWorld(t * f.Half.X, f.Half.Y + gap), 0f),
                1 => (f.ToWorld(t * f.Half.X, -f.Half.Y - gap), MathF.PI),
                2 => (f.ToWorld(f.Half.X + gap, t * f.Half.Y), MathF.PI / 2),
                _ => (f.ToWorld(-f.Half.X - gap, t * f.Half.Y), -MathF.PI / 2),
            };
            if (Prop(model, at, f.Yaw + yaw, half)) return;
        }
    }

    private void Near(Plot plot, Vector2 point, float radius, string model, Vector2 half, Rng rng, float scale = 1, Vector2? solid = null)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            var at = point + new Vector2(rng.Signed(), rng.Signed()) * radius;
            if (plot.Area.Grow(-0.8f - half.X).Contains(at) && Prop(model, at, rng.Range(0, MathF.Tau), half, scale, solid)) return;
        }
    }

    // ---------------------------------------------------------------- instances

    private void PlaceInstances()
    {
        foreach (var b in _plan.Buildings)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, b.Footprint.Yaw);
            var at = new Vector3(b.Footprint.Center.X, b.Floor, b.Footprint.Center.Y);
            _plan.Instances.Add(new Instance(b.Model, at, turn, Vector3.One));
            if (b.Approach is { } approach)
            {
                var start = b.Footprint.ToWorld(b.Plan.DoorX, b.Plan.DoorZ + (b.Plan.Hall.Porch ? PorchReach : 0));
                _plan.Instances.Add(new Instance(approach, new Vector3(start.X, b.Floor, start.Y), turn, Vector3.One));
            }
            if (b.Plan.Kind == BuildingKind.WaterMill) HangWheel(b);
            if (b.Plan.HasSails)
            {
                var spin = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.35f);
                _plan.Instances.Add(new Instance(_catalog["WindmillSails"], at + Vector3.Transform(BuildingMesher.SailHub(b.Plan), turn), Quaternion.Concatenate(spin, turn), Vector3.One));
            }
        }

        PlaceWall();
        foreach (var p in _plan.Piers) _plan.Instances.Add(new Instance(p.Model, new Vector3(p.Area.Center.X, p.Deck, p.Area.Center.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Area.Yaw), Vector3.One));
        foreach (var b in _plan.Bridges) _plan.Instances.Add(new Instance(b.Model, new Vector3(b.Area.Center.X, b.Deck, b.Area.Center.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, b.Area.Yaw), Vector3.One));

        var posts = new HashSet<(int, int)>();
        foreach (var f in _plan.Fences)
        {
            Vector3 a = _terrain.On(f.From), b = _terrain.On(f.To), d = b - a;
            float flat = new Vector2(d.X, d.Z).Length(), yaw = MathF.Atan2(-d.Z, d.X);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
            if (f.Gap)
            {
                _plan.Instances.Add(new Instance(_catalog["Gate" + f.Kind], (a + b) / 2, turn, Vector3.One));
                posts.Add(Key(a)); posts.Add(Key(b));
            }
        }
        foreach (var f in _plan.Fences.Where(f => !f.Gap))
        {
            Vector3 a = _terrain.On(f.From), b = _terrain.On(f.To), d = b - a;
            float flat = new Vector2(d.X, d.Z).Length();
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-d.Z, d.X));
            // Panels lean along the slope, posts stay upright.
            var lean = Quaternion.Concatenate(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(d.Y, flat)), turn);
            _plan.Instances.Add(new Instance(_catalog["Fence" + f.Kind], (a + b) / 2, lean, new Vector3(d.Length() / PropMesher.PanelLength, 1, 1)));
            foreach (var end in (Vector3[])[a, b])
                if (posts.Add(Key(end))) _plan.Instances.Add(new Instance(_catalog["Post" + f.Kind], end, turn, Vector3.One));
        }

        static (int, int) Key(Vector3 p) => ((int)MathF.Round(p.X * 4), (int)MathF.Round(p.Z * 4));
    }
}
