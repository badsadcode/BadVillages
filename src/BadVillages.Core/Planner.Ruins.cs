using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// Lets a finished village fall into ruin. This is the last thing that happens, and it only swaps, adds and removes models: plots, ground and
/// roads are those of the sound village, so the same place can be seen before and after, and turning ruins off brings it back exactly.
/// </summary>
public sealed partial class Planner
{
    private const float GrownOver = 0.5f;

    /// <summary>What still stands where the castle's wall or the city's is ruined: 0 is whole, 2 hardly anything.</summary>
    private int Fallen(Vector2 p, int salt)
    {
        // Rounded, so that two panels that meet agree.
        float x = MathF.Round(p.X * 5) / 5, y = MathF.Round(p.Y * 5) / 5;
        float dice = Rank(Noise.Fbm(x / 9, y / 9, Rng.Key(_seed, 8200 + salt), 2));
        if (dice >= _recipe.Ruins) return 0;
        return Noise.Value(x / 5 + 40, y / 5, Rng.Key(_seed, 8210)) * 0.5f + 0.5f < 0.15f + 0.75f * _recipe.Decay ? 2 : 1;
    }

    /// <summary>Spreads noise, which likes the middle, more evenly from 0 to 1.</summary>
    private static float Rank(float noise) => Math.Clamp(0.5f + noise * 1.15f, 0, 0.999f);

    private Decay Stage(Vector2 p, int salt)
    {
        float far = _recipe.Decay + (Noise.Hash((int)MathF.Round(p.X * 3), (int)MathF.Round(p.Y * 3), Rng.Key(_seed, 8220 + salt)) - 0.5f) * 0.5f;
        return far < 0.34f ? Decay.Worn : far < 0.68f ? Decay.Broken : Decay.Ruined;
    }

    private bool InRuins(bool castle) => _recipe.RuinsIn switch { RuinPlace.Castle => castle, RuinPlace.Village => !castle, _ => true };

    private void FallIntoRuin()
    {
        if (_recipe.Ruins <= 0) return;
        var swapped = new Dictionary<int, int>();
        var old = new List<(PlacedBuilding Building, Obb Yard)>();
        for (int n = 0; n < _plan.Buildings.Count; n++)
        {
            var b = _plan.Buildings[n];
            var plot = _plan.Plots.FirstOrDefault(p => p.Id == b.Plot);
            var at = b.Footprint.Center;
            if (!InRuins(plot?.Kind is PlotKind.Castle or PlotKind.Garrison) || !RuinMesher.Fits(b.Plan)) continue;
            if (Noise.Hash((int)MathF.Round(at.X * 7), (int)MathF.Round(at.Y * 7), Rng.Key(_seed, 8201)) >= _recipe.Ruins) continue;
            int model = _catalog.Ruin(b.Model, Stage(at, 1));
            int i = _plan.Instances.FindIndex(x => x.Model == b.Model && Vector2.DistanceSquared(new(x.Position.X, x.Position.Z), at) < 0.01f);
            if (i < 0) continue;
            _plan.Instances[i] = _plan.Instances[i] with { Model = model };
            _plan.Buildings[n] = b = b with { Model = model, Plan = _catalog.Models[model].Plan! };
            // Sails and wheels go with the machinery, except on a mill that is only worn.
            if (b.Plan.Decay > Decay.Worn)
            {
                if (b.Plan.OnMillHill) _plan.Instances.RemoveAll(x => _catalog.Models[x.Model].Name == "WindmillSails");
                if (b.Plan.Kind == BuildingKind.WaterMill) _plan.Instances.RemoveAll(x => _catalog.Models[x.Model].Name == "WaterWheel");
                old.Add((b, plot is { } own && own.Kind is not (PlotKind.Castle or PlotKind.Garrison) ? own.Area : b.Footprint.Grow(1.5f)));
            }
        }
        if (_plan.Rampart is not null && InRuins(false)) FallWall(_plan.Rampart, false);
        if (_plan.Castle?.Wall is { } wall && InRuins(true)) FallWall(wall, true);
        Abandon(old);
        Overgrow(old);
    }

    private void FallWall(Rampart wall, bool castle)
    {
        string first = castle ? "Castle" : "";
        int salt = castle ? 1 : 0;
        var gone = new HashSet<int>();
        for (int i = 0; i < _plan.Instances.Count; i++)
        {
            var x = _plan.Instances[i];
            string name = _catalog.Models[x.Model].Name;
            if (_catalog.Models[x.Model].Kind != ModelKind.Wall || name.StartsWith("Castle") != castle && name != "WallStep") continue;
            name = name[(name.StartsWith("Castle") ? 6 : 0)..];
            var at = new Vector2(x.Position.X, x.Position.Z);
            // Steps of a palisade's walk have the same model on both walls.
            if (name == "WallStep" && !wall.Runs.Any(r => Rampart.Box(r.From, r.To, 1.6f).Contains(at))) continue;
            var along = Vector3.Transform(Vector3.UnitX, x.Rotation) is var d ? new Vector2(d.X, d.Z) : default;
            int step = Fallen(at, salt);
            if (name.StartsWith("WallPanel"))
            {
                var reach = along * Rampart.PanelLength / 2 * x.Scale.X;
                int left = Fallen(at - reach, salt), right = Fallen(at + reach, salt);
                if (left + right > 0) _plan.Instances[i] = x with { Model = _catalog.RuinedPanel(left, right, castle) };
            }
            else if (name == "WallJoint") { if (step > 0) _plan.Instances[i] = x with { Model = _catalog.RuinedJoint(step, castle) }; }
            else if (name == "WallTower") { if (step > 0) _plan.Instances[i] = x with { Model = _catalog.RuinedTower(step == 1 ? Decay.Broken : Decay.Ruined, castle) }; }
            else if (name is "WallGate" or "WallPostern")
            {
                var kind = name == "WallGate" ? GateKind.Street : GateKind.Track;
                var gate = wall.Gates.Where(g => g.Kind == kind).MinBy(g => Vector2.DistanceSquared(g.Area.Center, at));
                if (step > 0 && gate is not null) _plan.Instances[i] = x with { Model = _catalog.RuinedGate(kind, gate.Passage, step == 1 ? Decay.Broken : Decay.Ruined, castle) };
            }
            // Whatever leans on the wall, hangs from it or runs along it needs all of it.
            else if (name is "Buttress" or "Bartizan" or "WallLanding" or "WallStep" && (step > 0 || Fallen(at + along * 1.6f, salt) > 0 || Fallen(at - along * 1.6f, salt) > 0)) gone.Add(i);
        }
        if (gone.Count > 0) { var kept = _plan.Instances.Where((_, i) => !gone.Contains(i)).ToList(); _plan.Instances.Clear(); _plan.Instances.AddRange(kept); }
    }

    /// <summary>Takes away what people would have taken with them, and most of the fences. Fields go back to grass.</summary>
    private void Abandon(List<(PlacedBuilding Building, Obb Yard)> old)
    {
        float Dice(Vector2 at) => Noise.Hash((int)MathF.Round(at.X * 5), (int)MathF.Round(at.Y * 5), Rng.Key(_seed, 8230));
        for (int i = 0; i < _plan.Fields.Count; i++)
            if (old.Any(o => o.Yard.Grow(3).Overlaps(_plan.Fields[i].Area))) _plan.Fields[i] = _plan.Fields[i] with { Fallow = true };
        _plan.Instances.RemoveAll(x =>
        {
            var model = _catalog.Models[x.Model];
            var at = new Vector2(x.Position.X, x.Position.Z);
            if (model.Kind == ModelKind.Prop) 
                return model.Name is not ("Well" or "Grave" or "Shrine")
                    && (old.Any(o => o.Yard.Grow(1).Contains(at)) || _plan.Fields.Any(f => f.Fallow && f.Area.Contains(at)) || InRuins(_plan.Castle?.Area.Contains(at) == true) && Dice(at) < _recipe.Ruins);
            return model.Kind == ModelKind.Fence && Dice(at) < 0.25f + 0.6f * _recipe.Decay && old.Any(o => o.Yard.Grow(0.6f).Contains(at));
        });
    }

    /// <summary>Stones around the walls, bushes on the floors, and here and there a tree in what was the best room.</summary>
    private void Overgrow(List<(PlacedBuilding Building, Obb Yard)> old)
    {
        foreach (var (b, yard) in old)
        {
            var rng = new Rng(Rng.Key(Rng.Key(_seed, 8240), b.Plot * 8 + _plan.Buildings.IndexOf(b)));
            var f = b.Footprint;
            void Put(int model, Vector3 at, float scale) => _plan.Instances.Add(new Instance(model, at, Quaternion.CreateFromAxisAngle(Vector3.UnitY, rng.Range(0, MathF.Tau)), new Vector3(scale)));
            int stones = 2 + (int)(f.Half.X * f.Half.Y / 7);
            for (int i = 0; i < stones; i++)
            {
                bool side = rng.Chance(f.Half.Y / (f.Half.X + f.Half.Y));
                float sign = rng.Chance(0.5f) ? 1 : -1, far = rng.Range(0.5f, 1.1f);
                var at = side ? f.ToWorld(sign * (f.Half.X + far), rng.Signed() * f.Half.Y) : f.ToWorld(rng.Signed() * f.Half.X, sign * (f.Half.Y + far));
                if (!_terrain.Inside(at, 1) || ToRoad(at) < 0.8f || _plan.IsWet(at) || Vector2.Distance(at, b.Foot) < 2 || b.ApproachArea.Distance(at) < 1 || _plan.Buildings.Any(o => o != b && o.Distance(at) < 1)) continue;
                Put(_catalog.Rubble(), _terrain.On(at) - Vector3.UnitY * 0.05f, rng.Range(0.6f, 1.05f));
            }
            if (b.Plan.Decay != Decay.Ruined || b.Plan.Kind is BuildingKind.PostMill or BuildingKind.TowerMill) continue;
            float x = b.Plan.Hall.Width / 2 - 1.3f, z = b.Plan.Hall.Depth / 2 - 1.3f;
            if (b.Plan.Kind == BuildingKind.Chapel) (x, z) = (z, x);
            var middle = b.Plan.Kind == BuildingKind.Chapel ? new Vector2(0, -b.Plan.TowerWidth / 2) : b.Plan.Shift;
            if (x < 0.4f || z < 0.4f) continue;
            // Not on the way in.
            Vector2 Spot() => middle + new Vector2(rng.Signed() * x, rng.Range(-1, 0.4f) * z);
            Vector3 On(Vector2 p) => f.ToWorld(p.X, p.Y) is var w ? new Vector3(w.X, b.Floor, w.Y) : default;
            int bushes = 1 + rng.Index(3);
            for (int i = 0; i < bushes; i++) Put(_catalog["Bush"], On(Spot()), rng.Range(0.6f, 0.95f));
            if (rng.Chance(GrownOver) && _catalog.Trees.Count > 0) Put(_catalog.Trees[rng.Index(_catalog.Trees.Count)], On(new(middle.X + rng.Signed() * x * 0.5f, middle.Y - z * 0.2f)), rng.Range(0.6f, 0.85f));
        }
    }

    // ---------------------------------------------------------------- much older things

    /// <summary>Finds places for temples and stone circles where nobody lives, preferably high up and on even ground.</summary>
    private void PlaceAncients()
    {
        int wanted = (int)_recipe.Ancient;
        if (wanted == 0 || _recipe.AncientKinds == AncientKinds.None) return;
        var rng = Stream(8300);
        var kinds = Enum.GetValues<Ancient>().Where(k => ((int)_recipe.AncientKinds >> (int)k & 1) != 0).OrderBy(k => Noise.Hash((int)k, 1, Rng.Key(_seed, 8301))).ToArray();
        var solids = _plan.Ramparts.SelectMany(r => r.Solids()).ToList();
        for (int n = 0; n < wanted; n++)
        {
            // Where the largest does not fit, a smaller one may.
            for (int turn = 0; turn < kinds.Length; turn++)
            {
                var kind = kinds[(n + turn) % kinds.Length];
                var half = AncientMesher.Half(kind);
                Obb? best = null;
                // The abbey is large, but its foundation is deep.
                float steep = kind switch { Ancient.StoneCircle => 0.8f, Ancient.Abbey => 1.95f, _ => 1.6f }, least = MathF.Max(steep, 1.6f) + 0.1f;
                for (int attempt = 0; attempt < (kind == Ancient.Abbey ? 3000 : 400); attempt++)
                {
                    float room = _terrain.Size / 2 - 3;
                    var area = new Obb(new Vector2(rng.Signed(), rng.Signed()) * room, half, rng.Range(0, MathF.Tau));
                    var (low, high) = _terrain.RangeIn(area);
                    float score = high - low - 0.02f * high;
                    if (high - low > steep || score >= least || !Empty(area)) continue;
                    (best, least) = (area, score);
                }
                if (best is not { } place) continue;
                // There is one way up, so it is on the side where the ground is higher.
                if (kind == Ancient.Pyramid && Foot(place) < Foot(place with { Yaw = place.Yaw + MathF.PI })) place = place with { Yaw = place.Yaw + MathF.PI };
                _plan.Ancients.Add((kind, place));
                _plan.Obstacles.Add(place);
                break;
            }
        }
        if (_plan.Ancients.Count < wanted) _plan.Notes.Add($"{_plan.Ancients.Count} of {wanted} ancient ruins fit. More land, fewer homes or gentler hills make room.");
        _plan.Instances.RemoveAll(x => _catalog.Models[x.Model].Kind is ModelKind.Nature or ModelKind.Prop && _plan.Ancients.Any(a => a.Area.Grow(0.8f).Contains(new(x.Position.X, x.Position.Z))));
        foreach (var (kind, area) in _plan.Ancients)
            _plan.Instances.Add(new Instance(_catalog.Ancient(kind), new Vector3(area.Center.X, kind == Ancient.Pyramid ? Foot(area) : _terrain.RangeIn(area).Max, area.Center.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, area.Yaw), Vector3.One));

        // Where the stairs begin.
        float Foot(Obb area) => _terrain.HeightAt(area.ToWorld(0, area.Half.Y));

        bool Empty(Obb area)
        {
            var wide = area.Grow(2);
            return wide.Corners().All(p => _terrain.Inside(p, 1.5f)) && !_plan.Plots.Any(p => p.Area.Overlaps(wide)) && !_plan.Fields.Any(f => f.Area.Overlaps(area)) && !_plan.Buildings.Any(b => b.Footprint.Overlaps(wide)) && !solids.Any(s => s.Overlaps(wide))
                && !_plan.Ancients.Any(a => a.Area.Grow(6).Overlaps(area)) && !_plan.Obstacles.Any(o => o.Overlaps(area)) && !_plan.Fences.Any(f => Rampart.Box(f.From, f.To, 0.2f).Overlaps(area))
                && area.Samples(2).All(p => ToRoad(p) > 1.5f && _plan.ToWater(p) > 1.5f && _plan.DeckAt(p) is null && !_plan.Commons.Any(c => c.Contains(p)) && !_plan.Garrisons.Any(g => g.Contains(p)) && !_plan.Quarters.Any(q => q.Area.Contains(p)) && _plan.Castle?.Area.Contains(p) != true
                    && !_plan.Paths.Any(w => w.Closest(p).Distance < 1.2f));
        }
    }
}
