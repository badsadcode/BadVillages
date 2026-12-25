using System.Numerics;

namespace BadVillages.Core;

/// <summary>Where soldiers live: barracks with their backs to the walls, an armoury, a stable, and open ground to drill on.</summary>
public sealed partial class Planner
{
    private IReadOnlyList<Polygon> Garrisons => _plan.Garrisons;
    /// <summary>Models of which there is one in the village, and that one is the garrison's.</summary>
    private readonly HashSet<int> _inGarrison = [];

    private bool InGarrison(in Obb area)
    {
        foreach (var g in Garrisons) if (g.Touches(area, 1)) return true;
        return false;
    }

    /// <summary>Even ground for the garrison, for the wall around it, and for the water in front of that.</summary>
    private void LevelGarrisons()
    {
        foreach (var area in Garrisons)
        {
            Vector2 min = area.Points.Aggregate(Vector2.Min), max = area.Points.Aggregate(Vector2.Max);
            var spots = new List<Vector2>();
            for (float z = min.Y; z <= max.Y; z += 4)
                for (float x = min.X; x <= max.X; x += 4)
                    if (new Vector2(x, z) is var p && _terrain.Inside(p, 0) && area.Contains(p)) spots.Add(p);
            // The banks of a moat all have to be as high as each other.
            float outside = _plan.Sketch.Of(SketchKind.Stream).Any(s => s.IsLoop) ? 20 : 6;
            LevelArea(area, spots, outside > 6 ? 0 : 0.03f, outside);
        }
    }

    /// <summary>Barracks along the walls, as many as the recipe asks for, after the armoury and the stable have found their places.</summary>
    private void PlaceGarrisons()
    {
        if (Garrisons.Count == 0) return;
        var solids = _plan.Ramparts.SelectMany(w => w.Solids()).ToList();
        int wanted = (int)_recipe.Barracks, built = 0;
        foreach (var yard in Garrisons)
        {
            var castle = _plan.Castle;
            var way = _plan.Streets.Concat(_plan.Tracks).SelectMany(s => Enumerable.Range(0, (int)s.Length + 1).Select(i => s.At(i).Position)).Where(p => yard.Contains(p) && castle?.Area.Contains(p) != true).ToList();
            if (way.Count == 0) { _plan.Notes.Add("No road leads to the garrison. Draw one into it to have barracks there."); continue; }
            var gate = _plan.Ramparts.SelectMany(w => w.Gates).Where(g => g.Kind == GateKind.Street && MathF.Abs(yard.Distance(g.Area.Center)) < 12).Select(g => (Vector2?)g.Area.Center).FirstOrDefault() ?? way[0];
            var taken = new List<Obb>();
            var ways = new List<Polyline>();
            // Weapons close to the gate, horses not far from it.
            if (!Stand(_catalog.Armoury(), b => -0.4f * Vector2.Distance(b.Center, gate))) _plan.Notes.Add("The garrison has no room for its armoury.");
            if (!Stand(_catalog.Stable(), b => -0.25f * Vector2.Distance(b.Center, gate))) _plan.Notes.Add("The garrison has no room for its stable.");
            if (yard.Area > 7000 && !Stand(_catalog.Storehouse(), b => -0.05f * Vector2.Distance(b.Center, gate))) _plan.Notes.Add("The garrison has no room for its storehouse.");
            // The smith and the priest rather live inside. If there is no room, they find a place in the village.
            if (_catalog.Trades.TryGetValue(Trades.Smithy, out int forge) && !_inGarrison.Contains(forge) && Stand(forge, b => -0.35f * Vector2.Distance(b.Center, gate))) _inGarrison.Add(forge);
            if (yard.Area > 7000 && _recipe.Landmark is Landmark.Chapel or Landmark.Both && !_inGarrison.Contains(_catalog.Chapel) && Stand(_catalog.Chapel, b => 0.1f * Vector2.Distance(b.Center, gate))) _inGarrison.Add(_catalog.Chapel);
            for (; built < wanted; built++)
                // Next to each other, and rather far from the gate, so that whatever stays empty is a yard near the way in.
                if (!Stand(_catalog.Barracks(built % 2), b => 0.05f * Vector2.Distance(b.Center, gate) - 0.08f * taken.Min(t => Vector2.Distance(t.Center, b.Center)))) break;

            bool Stand(int model, Func<Obb, float> score) => StandAlong(yard, solids, way, taken, ways, model, PlotKind.Garrison, score, body =>
                castle?.Area.Touches(body, 4) == true || _plan.Commons.Any(c => c.Touches(body, 0.5f)) || _plan.Ponds.Any(w => w.Shore.Touches(body, 2)) || _plan.Watercourses.Any(w => w.Touches(body, 2)) || _plan.Plots.Any(p => p.Area.Overlaps(body.Grow(1))));
        }
        if (built < wanted) _plan.Notes.Add($"{built} of {wanted} barracks fit.");
    }

    /// <summary>Straw men and targets on the open ground, a well, and whatever soldiers leave standing around.</summary>
    private void FurnishGarrisons()
    {
        var rng = Stream(730);
        foreach (var yard in Garrisons)
        {
            Vector2 min = yard.Points.Aggregate(Vector2.Min), max = yard.Points.Aggregate(Vector2.Max);
            bool Free(Vector2 p, float margin) => yard.Contains(p) && yard.Distance(p) < -margin && _plan.Castle?.Area.Touches(new Obb(p, new Vector2(1), 0), 3) != true;
            Vector2 Spot() => new(rng.Range(min.X, max.X), rng.Range(min.Y, max.Y));
            for (int attempt = 0; attempt < 80; attempt++) if (Spot() is var at && Free(at, 9) && Prop("Well", at, rng.Range(0, MathF.Tau), new Vector2(1.3f, 1.3f))) break;
            // Where most open ground is left, and in rows, as soldiers like things.
            (float Room, Vector2 At, float Yaw)? field = null;
            var gate = _plan.Ramparts.SelectMany(w => w.Gates).Where(g => MathF.Abs(yard.Distance(g.Area.Center)) < 12).Select(g => (Vector2?)g.Area.Center).FirstOrDefault() ?? yard.Centre;
            float best = 0;
            for (int attempt = 0; attempt < 500; attempt++)
            {
                var p = Spot();
                float yaw = rng.Index(8) * MathF.PI / 4, room = 0;
                foreach (float half in (float[])[4, 5, 6, 7.5f, 9]) { if (!Free(p, half) || !_occupied.Free(new Obb(p, new Vector2(half, half * 0.8f), yaw))) break; room = half; }
                // Where visitors see it as they come in.
                float worth = room * 2 - 0.09f * Vector2.Distance(p, gate) + 20;
                if (room > 0 && worth > best) (best, field) = (worth, (room, p, yaw));
            }
            if (field is var (size, middle, turn) && _recipe.Props > 0)
            {
                _catalog.NeedDrill();
                var ground = new Obb(middle, new Vector2(size), turn);
                int row = Math.Max(3, (int)(size / 1.35f));
                for (int i = 0; i < row; i++)
                {
                    float x = (i - (row - 1) / 2f) * 2.6f;
                    Prop("ArcheryTarget", ground.ToWorld(x, -size * 0.72f), turn, new Vector2(0.6f, 0.45f));
                    for (int line = 0; line < (size > 4 ? 2 : 1); line++)
                        if (rng.Chance(0.5f + _recipe.Props / 2)) Prop("TrainingDummy", ground.ToWorld(x + rng.Signed() * 0.15f, size * (0.2f + line * 0.35f)), turn + rng.Signed() * 0.2f, new Vector2(0.6f, 0.4f));
                }
                // Nobody parks a cart between an archer and the target.
                _occupied.Take(ground);
            }
            for (int left = (int)MathF.Round(_recipe.Props * MathF.Sqrt(yard.Area) * 0.3f), attempt = 0; left > 0 && attempt < 160; attempt++)
            {
                var (name, half) = rng.Index(5) switch { 0 => ("Cart", new Vector2(0.9f, 1.9f)), 1 => ("Haystack", new Vector2(1.6f)), 2 => ("Woodpile", new Vector2(1.1f, 0.45f)), _ => ("Barrel", new Vector2(0.38f)) };
                if (Spot() is var at && Free(at, 2.5f) && Prop(name, at, rng.Range(0, MathF.Tau), half)) left--;
            }
            // No fields and no trees, neither here nor between the wall and the water.
            _occupied.Take(yard, 9);
        }
    }
}
