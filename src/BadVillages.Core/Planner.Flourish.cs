using System.Numerics;

namespace BadVillages.Core;

/// <summary>What belongs to a single style: the gate over the street and the things in its yards.</summary>
public sealed partial class Planner
{
    /// <summary>After everything every style has, and with dice of their own, so a style without them stays as it is.</summary>
    private void Flourish()
    {
        if (_style.Clutter.Length == 0) return;
        foreach (var plot in _plan.Plots.ToList())
        {
            if (_plan.Buildings.FirstOrDefault(b => b.Plot == plot.Id) is not { } building) continue;
            var rng = Stream(90000 + plot.Id);
            foreach (string name in _style.Clutter)
            {
                var spot = Clutter.All[name];
                bool wanted = rng.Chance(MathF.Min(0.95f, spot.Chance * _recipe.Props));
                if (!wanted || !spot.Plots.Contains(plot.Kind)) continue;
                _catalog.Extra(name);
                Near(plot, building.Foot, spot.Reach, name, spot.Half, rng);
            }
        }
    }

    private void PlaceStreetGate()
    {
        float side = _recipe.StreetWidth / 2 + Clutter.Beside;
        foreach (var street in _plan.Streets.Where(s => !s.IsLoop))
            foreach (bool start in (bool[])[true, false])
            {
                if (_terrain.Inside(start ? street.Points[0] : street.Points[^1], _recipe.Size * 0.1f)) continue;
                for (float at = 9; at < MathF.Min(46, street.Length / 2); at += 2.5f)
                {
                    var (p, t) = street.At(start ? at : street.Length - at);
                    var across = new Vector2(t.Y, -t.X);
                    float yaw = MathF.Atan2(t.X, t.Y), y = _terrain.HeightAt(p);
                    var feet = new[] { p + across * side, p - across * side }.Select(f => new Obb(f, new Vector2(Clutter.Foot), yaw)).ToList();
                    // On a slope one foot would hang in the air, and beside another road it would stand in it.
                    if (feet.Any(f => !_terrain.Inside(f.Center, 1) || !_occupied.Free(f) || MathF.Abs(_terrain.HeightAt(f.Center) - y) > 0.55f) || _plan.IsWet(p)) continue;
                    foreach (var foot in feet) { _occupied.Take(foot); _plan.Obstacles.Add(foot); }
                    _plan.Instances.Add(new Instance(_catalog.StreetGate(_recipe.StreetWidth), new Vector3(p.X, y, p.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), Vector3.One));
                    return;
                }
            }
    }
}
