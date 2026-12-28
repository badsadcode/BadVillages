using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// The sea and everything that lives from it. The water and its beach come first, because roads and plots have to lie
/// above them; piers and huts are placed before the plots; boats, nets and barrels come last.
/// </summary>
public sealed partial class Planner
{
    private const float DeckHeight = 0.75f, PierWidth = 2.2f;

    private Sea? _sea;
    private string? _noSea, _noQuay;
    /// <summary>What lies on the water already.</summary>
    private readonly List<Obb> _afloat = [];

    private void FindSea(Sketch sketch)
    {
        if (sketch.Coast is not { } coast)
        {
            if (sketch.Quay is not null) _noQuay = "A quay needs a coast to stand on.";
            return;
        }
        if (_terrain.LandStep > 0) _noSea = "Land from a file keeps the water it has, so there is no sea.";
        else if (sketch.Quay is { } drawn && new Polyline(drawn.Points).Length >= 14 && Sea.From(coast, _recipe.Size, out _, drawn.Points) is { } harbour) _quay = new Quay(drawn.Points, _sea = harbour);
        else
        {
            _sea = Sea.From(coast, _recipe.Size, out _noSea);
            if (_sea is not null && sketch.Quay is not null) _noQuay = "The quay is too short, or it crosses itself or the coast. Pull its corners apart.";
        }
    }

    /// <summary>Roads end on the beach.</summary>
    private IEnumerable<Polyline> OnLand(Polyline road) => _sea is null ? [road] : _sea.OnLand(road, MathF.Max(3.5f, _recipe.Beach * 0.6f), _quarters.Count > 0 ? 5 : 14); // from a gate of a stronghold it is not far to the water
    private bool Dry(SketchShape area) => _sea is null || area.ToArea().Points.All(p => _sea.Distance(p) > 2);
    /// <summary>Ponds that the sea has not swallowed.</summary>
    private IEnumerable<SketchShape> Pools() => _plan.Sketch.Of(SketchKind.Pond).Where(Dry);

    /// <summary>Whatever roads, bridges and streams did to the ground, the water still ends at the coast.</summary>
    private void KeepCoast()
    {
        if (_sea is not { } sea) return;
        _terrain.Edit((p, h) =>
        {
            float d = sea.Distance(p);
            if (d < -1.5f) return MathF.Min(h, sea.Level - 0.12f * MathF.Min(-d - 1.5f, 6));
            if (d < 0 || h > sea.Level + 0.2f || _plan.Watercourses.Any(w => w.Distance(p) < 0.5f) || _plan.Ponds.Any(w => w.Shore.Distance(p, 3) < 0.5f)) return h;
            return sea.Level + 0.2f;
        });
    }

    /// <summary>Finds the height of the water, lowers the hills towards it and digs out the ground below.</summary>
    private void ShapeSea()
    {
        if (_noSea is not null) _plan.Notes.Add(_noSea);
        if (_noQuay is not null) _plan.Notes.Add(_noQuay);
        if (_sea is not { } sea) return;
        var coast = sea.Coast.Points.Where(p => _terrain.Inside(p, 1)).Select(_terrain.HeightAt).Order().ToList();
        if (coast.Count == 0) coast = [0];
        sea.Level = coast[(int)(coast.Count * 0.3f)] - 0.5f;
        float beach = _recipe.Beach, fade = Math.Clamp((coast[(int)(coast.Count * 0.9f)] - sea.Level) * 9, 45, 130);
        _terrain.Edit((p, h) =>
        {
            float d = sea.Distance(p);
            if (d < 0)
            {
                // Gently at first, then down to where boats float.
                float drop = -d * 0.13f + d * d * 0.003f;
                return sea.Level + Sea.Lip - 3.6f * (1 - MathF.Exp(-drop / 3.6f)) + Noise.Fbm(p.X / 9, p.Y / 9, _seed + 700, 2) * 0.12f * Curve.Smooth(0, -8, d);
            }
            float sand = sea.Level + Sea.Lip + Sea.BeachSlope * MathF.Min(d, beach) + 0.02f * MathF.Max(0, d - beach);
            return MathF.Max(sand, sand + (h - sand) * Curve.Smooth(beach, beach + fade, d));
        });
    }

    // ---------------------------------------------------------------- before the plots

    private void PlaceHarbour()
    {
        if (_sea is not { } sea) return;
        _catalog.NeedShore();
        if (_plan.Streets.Count == 0) return;
        if (_quay is { } quay)
        {
            _catalog.NeedPort();
            PlaceJetties(quay, sea);
            PlaceMole(quay, sea);
        }
        PlacePiers(sea);
        if (!_recipe.ByHand) PlaceHuts(sea);
    }

    private void PlacePiers(Sea sea)
    {
        var rng = Stream(660);
        int wanted = (int)_recipe.Piers;
        if (wanted <= _plan.Piers.Count) return;
        var heart = Heart() ?? _plan.Streets[0].At(_plan.Streets[0].Length / 2).Position;
        var ends = _plan.Streets.Where(s => !s.IsLoop).SelectMany(s => new[] { s.Points[0], s.Points[^1] }).Where(p => sea.Distance(p) < _recipe.Beach + 2).ToList();
        // A stronghold has a small gate towards the water.
        var gates = _quarters.Count == 0 ? [] : _plan.Tracks.SelectMany(t => new[] { t.Points[0], t.Points[^1] }).Where(p => sea.Distance(p) < _recipe.Beach + 2).ToList();
        ends.AddRange(gates);
        var spots = new List<(float Cost, Vector2 At, Vector2 Out)>();
        for (float s = 2; s < sea.Coast.Length - 2; s += 3)
        {
            var at = sea.Coast.At(s).Position;
            var way = -Vector2.Normalize(sea.Inland(at) + sea.Inland(at + sea.Inland(at) * 5) + sea.Inland(at - sea.Inland(at) * 8));
            Vector2 root = at - way * 4, head = at + way * 22;
            if (!_terrain.Inside(root, 5) || !_terrain.Inside(head, 6) || sea.Distance(head) > -13 || sea.Distance(root) < 2) continue;
            if (_quay is { } quay && (quay.Distance(at) < 9 || quay.Mole is { } mole && mole.Area.Grow(9).Contains(head))) continue;
            if (_plan.Watercourses.Any(w => w.Distance(at) < 9 || w.Distance(head) < 9) || _plan.Ponds.Any(w => w.Shore.Distance(root, 20) < 4) || AtWall(root, 5) && !gates.Any(g => Vector2.Distance(g, root) < 5)) continue;
            var (nearest, street, _) = _plan.Nearest(root);
            // Nobody carries a pier's track through a rampart.
            if (street > 70 || _inner.Contains(nearest) && _plan.Rampart is not null && !gates.Any(g => Vector2.Distance(g, root) < 5)) continue;
            // Where a street runs down to the water, the pier goes on from there.
            float end = ends.Count == 0 ? 99 : ends.Min(e => Vector2.Distance(e, root));
            spots.Add((street * 0.5f + Vector2.Distance(at, heart) * 0.3f - (end < 7 ? 40 - end * 3 : 0) - (gates.Any(g => Vector2.Distance(g, root) < 5) ? 80 : 0) + rng.Value() * 6, at, way));
        }
        foreach (var (_, at, way) in spots.OrderBy(s => s.Cost))
        {
            if (_plan.Piers.Count >= wanted) break;
            bool main = _plan.Piers.Count == 0;
            float length = MathF.Round((main ? 24 : rng.Range(14, 20)) * 2) / 2, yaw = MathF.Atan2(way.X, way.Y);
            var root = at - way * 4;
            // A road that is cut off at the coast rarely meets it at a right angle, so only the pier itself has to.
            var area = new Obb(root + way * length / 2, new Vector2(PierWidth / 2 + (main ? 0.3f : 0), length / 2), yaw);
            Obb? head = main ? new Obb(area.ToWorld(0, length / 2 + 1.4f), new Vector2(4.2f, 1.4f), yaw) : null;
            if (_plan.Piers.Any(p => p.Area.Grow(8).Overlaps(area.Grow(3)))) continue;
            if (gates.Count > 0 && gates.MinBy(g => Vector2.Distance(g, root)) is var gate && Vector2.Distance(gate, root) < 7) { if (Vector2.Distance(gate, root) > 0.5f) _plan.Tracks.Add(new Polyline([gate, (gate + root) / 2, root])); }
            // Where somebody has written down the track of an earlier plan, it is there already.
            else if (_plan.Nearest(root).Distance > _recipe.StreetWidth / 2 + 1 && !(_recipe.ByHand && _plan.Tracks.Any(t => t.Closest(root).Distance < 1.5f)))
            {
                if (LayLane(root, _ => root, _ => false) is not { } lane) continue;
                GradeRoad(lane, _plan.LaneWidth, [.. _plan.Streets.Select(s => (s, _recipe.StreetWidth))]);
                _plan.Tracks.Add(lane);
                _plan.Lanes.Add(lane);
            }
            _plan.Piers.Add(new Pier(area, head, sea.Level + DeckHeight));
        }
        if (_plan.Piers.Count < wanted) _plan.Notes.Add($"{_plan.Piers.Count} of {wanted} piers fit along the coast.");
    }

    /// <summary>Doors to the water, close to the piers, where the sand ends.</summary>
    private void PlaceHuts(Sea sea)
    {
        int wanted = (int)_recipe.Huts, built = 0;
        if (wanted == 0) return;
        var rng = Stream(670);
        var heart = _plan.Piers.Count > 0 ? _plan.Piers[0].Root : Heart() ?? _plan.Streets[0].At(_plan.Streets[0].Length / 2).Position;
        var spots = new List<(float Cost, float Along)>();
        for (float s = 3; s < sea.Coast.Length - 3; s += 1.5f)
        {
            var p = sea.Coast.At(s).Position;
            spots.Add((_plan.Piers.Select(q => Vector2.Distance(q.Root, p)).Append(Vector2.Distance(heart, p)).Min() + rng.Value() * 8, s));
        }
        foreach (var (_, along) in spots.OrderBy(s => s.Cost))
        {
            if (built == wanted) break;
            int model = _catalog.Huts[built % _catalog.Huts.Count];
            var half = _catalog.Models[model].Plan!.Half;
            var at = sea.Coast.At(along).Position;
            var inland = sea.Inland(at);
            float back = MathF.Max(_recipe.Beach * 0.75f, 4.5f) + 2 + rng.Value() * 1.5f + half.Y, turn = rng.Signed() * 0.12f;
            var area = new Obb(at + inland * back, half + new Vector2(0.9f, 1.1f), MathF.Atan2(-inland.X, -inland.Y) + turn);
            if (_quay?.Near(at).Distance < 9 || OnApron(area)) continue;
            if (area.Corners().Any(c => !_terrain.Inside(c, 4)) || sea.Touches(area, 3) || _plan.Plots.Any(p => p.Area.Grow(0.8f).Overlaps(area)) || _plan.Commons.Any(g => g.Touches(area, 0.5f)) || WallTouches(area, 1.5f)) continue;
            if (_plan.Ponds.Any(w => w.Shore.Touches(area, 1.5f)) || _plan.Watercourses.Any(w => w.Touches(area, 2)) || _plan.Bridges.Any(b => b.Area.Grow(1).Overlaps(area))) continue;
            if (_plan.Streets.Any(r => r.Points.Any(q => area.Distance(q) < _recipe.StreetWidth / 2 + 0.6f)) || _plan.Tracks.Any(r => r.Points.Any(q => area.Distance(q) < _plan.LaneWidth / 2 + 0.6f)) || _plan.Piers.Any(p => p.Area.Grow(1.2f).Overlaps(area))) continue;
            if (_terrain.RangeIn(area) is var (low, high) && high - low > 1.8f) continue;
            _chosen[FreeId] = model;
            _plan.Plots.Add(new Plot(FreeId, PlotKind.Hut, area));
            built++;
        }
    }

    // ---------------------------------------------------------------- after the ground is final

    /// <summary>The beach meets the planks, and the posts reach the seabed.</summary>
    private void BuildPiers()
    {
        foreach (var pier in _plan.Piers.Where(p => !p.Quay))
            _terrain.Edit((p, h) =>
            {
                // Whatever a track heaped up here must not bury the planks.
                if (pier.Area.Grow(1.3f).Contains(p)) h = MathF.Min(h, pier.Deck - 0.16f);
                float away = Vector2.Distance(p, pier.Root);
                return away > 4 || pier.Area.ToLocal(p).Y > -pier.Area.Half.Y + 1.5f ? h : h + (pier.Deck - 0.16f - h) * Curve.Smooth(4, 1.2f, away);
            });
        for (int i = 0; i < _plan.Piers.Count; i++)
        {
            var pier = _plan.Piers[i];
            float low = MathF.Min(_terrain.RangeIn(pier.Area).Min, pier.Head is { } head ? _terrain.RangeIn(head).Min : float.MaxValue);
            _plan.Piers[i] = pier with { Model = _catalog.Pier(pier.Area.Half.X * 2, pier.Area.Half.Y * 2, MathF.Ceiling((pier.Deck - low + 0.6f) * 2) / 2, pier.Head is not null) };
        }
    }

    /// <summary>What fishermen leave lying around their door.</summary>
    private void FurnishHut(Plot plot, PlacedBuilding hut, Rng rng)
    {
        // Somebody may have put one far from the water.
        if (_sea is null || _sea.Distance(hut.Foot) > 25)
        {
            if (ToRoadFrom(hut.Foot) is { } out_) { _plan.Paths.Add(out_); _occupied.Take(out_, 0.7f); }
            if (rng.Chance(_recipe.Props * 0.55f)) Against(hut, "Barrel", new Vector2(0.38f), rng, true);
            return;
        }
        var down = hut.Foot - _sea.Inland(hut.Foot) * MathF.Max(1, _sea.Distance(hut.Foot) - 1);
        var path = new Polyline([hut.Foot, down]);
        _plan.Paths.Add(path);
        _occupied.Take(path, 0.7f);
        foreach (var (name, half) in ((string, Vector2)[])[("LobsterPots", new(0.55f, 0.4f)), ("Barrel", new(0.38f, 0.38f)), ("FishCrates", new(0.6f, 0.4f)), ("NetPile", new(0.8f, 0.6f))])
            if (rng.Chance(_recipe.Props * 0.55f)) Against(hut, name, half, rng, true);
    }

    /// <summary>Puts a boat on the water, if there is room for it and enough water under its keel.</summary>
    private bool Float(Rng rng, int model, Vector2 at, float yaw, Vector2 half)
    {
        var area = new Obb(at, half, yaw);
        float water = float.MaxValue;
        var sea = _sea!;
        foreach (var p in area.Samples(1)) { if (!_terrain.Inside(p, 2)) return false; water = MathF.Min(water, sea.Level - _terrain.HeightAt(p)); }
        if (water < (half.Y > 5 ? 1.7f : half.Y > 3 ? 0.8f : 0.4f) || _afloat.Any(o => o.Grow(0.35f).Overlaps(area)) || _plan.Piers.Any(p => p.Area.Grow(0.15f).Overlaps(area) || p.Head is { } h && h.Grow(0.15f).Overlaps(area))) return false;
        _afloat.Add(area);
        // No two boats lie quite the same on the water.
        var turn = Quaternion.CreateFromYawPitchRoll(yaw, rng.Signed() * 0.015f, rng.Signed() * 0.04f);
        _plan.Instances.Add(new Instance(model, new Vector3(at.X, sea.Level, at.Y), turn, Vector3.One));
        return true;
    }

    private void FurnishShore()
    {
        if (_sea is not { } sea) return;
        var rng = Stream(680);
        float props = _recipe.Props, beach = _recipe.Beach;
        FurnishQuay();
        bool Float(string model, Vector2 at, float yaw, Vector2 half) => this.Float(rng, _catalog[model], at, yaw, half);

        Vector2 small = new(0.85f, 2.4f), large = new(1.35f, 4.2f);
        string Rowboat() => rng.Chance(0.5f) ? "RowboatA" : "RowboatB";
        string Ship() => rng.Chance(0.5f) ? "FishingBoatA" : "FishingBoatB";
        foreach (var pier in _plan.Piers)
        {
            float half = pier.Area.Half.Y;
            foreach (int side in (int[])[1, -1])
                for (float z = half - (pier.Head is null ? 0 : 0.6f); z > -half + 6;)
                {
                    bool ship = rng.Chance(pier.Head is null ? 0.25f : 0.6f), wanted = rng.Chance(_recipe.Boats * 1.2f), back = rng.Chance(0.4f);
                    var hull = ship ? large : small;
                    var at = pier.Area.ToWorld(side * (pier.Area.Half.X + hull.X + 0.3f), z - hull.Y);
                    float yaw = pier.Area.Yaw + (back ? MathF.PI : 0) + rng.Signed() * 0.05f;
                    if (wanted && !Float(ship ? Ship() : Rowboat(), at, yaw, hull) && ship) Float(Rowboat(), at, yaw, small);
                    z -= hull.Y * 2 + rng.Range(0.6f, 2);
                }
            // Things on the planks stand along one edge, so there is a way past them.
            int edge = rng.Chance(0.5f) ? 1 : -1;
            foreach (var (name, reach) in ((string, float)[])[("FishCrates", 0.6f), ("Barrel", 0.38f), ("LobsterPots", 0.5f), ("NetPile", 0.6f)])
            {
                float z = rng.Range(-half + 6, half - 1), turn = rng.Range(0, MathF.Tau);
                bool wanted = rng.Chance(props * 0.6f);
                if (!wanted) continue;
                var at = pier.Head is { } head ? head.ToWorld((rng.Chance(0.5f) ? 1 : -1) * (head.Half.X - 0.8f), rng.Signed() * 0.6f) : pier.Area.ToWorld(edge * (pier.Area.Half.X - 0.4f), z);
                var spot = new Obb(at, new Vector2(MathF.Min(reach, 0.45f), reach), pier.Area.Yaw);
                if (_afloat.Any(o => o.Overlaps(spot))) continue;
                _afloat.Add(spot);
                _plan.Obstacles.Add(spot);
                _plan.Instances.Add(new Instance(_catalog[name], new Vector3(at.X, pier.Deck, at.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, name == "NetPile" ? turn : pier.Area.Yaw + MathF.PI / 2), Vector3.One));
            }
        }

        // A few lie at anchor further out.
        int anchored = (int)MathF.Round(_recipe.Boats * sea.Coast.Length / 60);
        for (int attempt = 0; attempt < 60 && anchored > 0; attempt++)
        {
            var at = sea.Coast.At(rng.Value() * sea.Coast.Length).Position;
            at -= sea.Inland(at) * rng.Range(18, 42);
            if (Float(rng.Chance(0.5f) ? Ship() : Rowboat(), at, rng.Range(0, MathF.Tau), large)) anchored--;
        }

        if (sea.Coast.Length < 10) return;
        var places = _plan.Buildings.Where(b => b.Plan.Kind == BuildingKind.FishingHut).Select(b => b.Foot).Concat(_plan.Piers.Select(p => p.Root)).ToList();
        if (places.Count == 0) places = [sea.Coast.At(sea.Coast.Length / 2).Position];
        Vector2 Place(float from, float to)
        {
            var near = places[rng.Index(places.Count)];
            var p = sea.Coast.At(sea.Coast.Closest(near).Along + rng.Signed() * 16).Position;
            return p + sea.Inland(p) * rng.Range(from, to);
        }

        // Pulled up out of the reach of the waves, some of them upside down to be tarred.
        int beached = (int)MathF.Round(_recipe.Boats * (2 + _recipe.Huts * 0.6f));
        for (int attempt = 0; attempt < 90 && beached > 0; attempt++)
        {
            var at = Place(2.6f, MathF.Max(3.2f, beach * 0.7f));
            var inland = sea.Inland(at);
            float yaw = MathF.Atan2(inland.X, inland.Y) + rng.Signed() * 0.35f;
            bool over = rng.Chance(0.3f);
            if (Beach(Rowboat(), at, yaw, small, over)) beached--;
        }
        foreach (var (name, half, share, from, to) in ((string, Vector2, float, float, float)[])
            [("NetRack", new(2.2f, 0.5f), 0.7f, 3, beach + 5), ("FishRack", new(1.9f, 1.0f), 0.6f, 4, beach + 6), ("NetPile", new(0.8f, 0.6f), 0.5f, 2, beach + 2), ("LobsterPots", new(0.55f, 0.4f), 0.6f, 2, beach + 3), ("FishCrates", new(0.6f, 0.4f), 0.6f, 3, beach + 5), ("Barrel", new(0.38f, 0.38f), 0.7f, 4, beach + 5), ("Anchor", new(0.7f, 0.5f), 0.35f, 2, beach + 2)])
            for (int left = (int)MathF.Round(props * share * places.Count + rng.Value() * 0.8f), attempt = 0; left > 0 && attempt < 40; attempt++)
            {
                var at = Place(from, to);
                var inland = sea.Inland(at);
                // Racks stand along the shore, where the wind goes through them.
                float yaw = MathF.Atan2(inland.X, inland.Y) + (name is "NetRack" or "FishRack" ? rng.Signed() * 0.3f : rng.Range(0, MathF.Tau));
                if (_terrain.RangeIn(new Obb(at, half, yaw)) is var (low, high) && high - low < 0.6f && Prop(name, at, yaw, half)) left--;
            }
        // Somebody has to keep an eye on the catch.
        for (int attempt = 0; attempt < 30 && props > 0; attempt++)
        {
            var at = places[0] + new Vector2(rng.Signed(), rng.Signed()) * 7;
            if (sea.Distance(at) > 2.5f && Prop("PortDog", at, rng.Range(0, MathF.Tau), new Vector2(0.35f, 0.6f))) break;
        }
        // Nothing grows on the sand.
        _occupied.Take(p => sea.Distance(p) < beach + 0.5f);

        bool Beach(string model, Vector2 at, float yaw, Vector2 half, bool over)
        {
            var area = new Obb(at, half, yaw);
            if (!_terrain.Inside(at, 3) || !_occupied.Free(area)) return false;
            _occupied.Take(area);
            _plan.Obstacles.Add(area);
            Vector3 Dir(Vector2 axis) => Vector3.Normalize(_terrain.On(at + axis * 1.6f) - _terrain.On(at - axis * 1.6f));
            Vector3 z = Dir(area.AxisZ), up = Vector3.Normalize(Vector3.Cross(z, Dir(area.AxisX))), x = Vector3.Cross(up, z);
            var lie = Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, up.X, up.Y, up.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
            // On its keel a boat leans to one side and sinks into the sand a little.
            var roll = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, over ? MathF.PI : (rng.Chance(0.5f) ? 1 : -1) * 0.22f);
            _plan.Instances.Add(new Instance(_catalog[model], _terrain.On(at) + up * (over ? BoatMesher.RowboatSide - 0.04f : BoatMesher.RowboatKeel - 0.1f), Quaternion.Normalize(Quaternion.Concatenate(roll, lie)), Vector3.One));
            return true;
        }
    }
}
