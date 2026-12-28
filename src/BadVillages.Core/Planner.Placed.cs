using System.Numerics;

namespace BadVillages.Core;

/// <summary>
/// Buildings that somebody put in their place. The planner never moves or drops them, whatever it thinks of the spot. It
/// only levels the ground, and adds steps, paths and fences where there is room for them.
/// </summary>
public sealed partial class Planner
{
    /// <summary>How far somebody trudges to the next road before it is not worth a path.</summary>
    private const float LongestPath = 40;

    private readonly Dictionary<int, Placement> _placed = [];

    private bool IsPlaced(Plot plot) => _placed.ContainsKey(plot.Id);

    /// <summary>A number for the next plot. Without placed ones that is simply how many there are.</summary>
    private int FreeId
    {
        get
        {
            if (!_recipe.ByHand) return _plan.Plots.Count;
            int id = 0;
            while (_plan.Plots.Any(p => p.Id == id) || _recipe.Placed!.Of(id) is not null) id++;
            return id;
        }
    }

    private void PlacePlaced()
    {
        if (!_recipe.ByHand) return;
        foreach (var yard in _recipe.Placed!.All)
        {
            var spots = yard.Buildings.Count == 0 ? [yard.Area] : yard.Buildings.Select((b, i) => yard.Footprint(i, _catalog.Blueprint(b.Model).Half)).ToList();
            string name = yard.Buildings.Count == 0 ? "village green" : NameOf(yard.Buildings[0].Model);
            if (spots.Any(s => s.Corners().Any(c => !_terrain.Inside(c, 0.5f)))) { _plan.Notes.Add($"A {name} stands past the end of the land, so it is left out. Move it back, or make the land larger."); continue; }
            if (spots.Any(s => s.Samples(2).Any(p => _plan.ToWater(p) < 0))) { _plan.Notes.Add($"A {name} stands in the water, so it is left out. Move it, or the water."); continue; }
            _placed[yard.Id] = yard;
            _plan.Plots.Add(new Plot(yard.Id, yard.Kind, yard.Area));
        }
    }

    /// <summary>What people call a building: "fishing hut" for FishingHutA.</summary>
    public static string NameOf(string model)
    {
        if (OwnHouses.IsName(model)) return "house of your own";
        string name = model.Length > 1 && char.IsUpper(model[^1]) ? model[..^1] : model;
        return string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
    }

    /// <summary>Metres to the middle of the nearest street, or very far where there is none.</summary>
    private float ToStreet(Vector2 p) => _plan.Streets.Count == 0 ? 1000 : _plan.Nearest(p).Distance;

    /// <summary>
    /// A path from a door or a gate straight to the road. Where people build, that road may also be a track, and there is no
    /// path if it is far away or if water or another house lies in between.
    /// </summary>
    private Polyline? ToRoadFrom(Vector2 from)
    {
        if (!_recipe.ByHand && _plan.Streets.Count > 0)
        {
            var (street, _, along) = _plan.Nearest(from);
            return new Polyline([from, street.At(along).Position]);
        }
        var roads = _plan.Streets.Concat(_plan.Tracks).ToList();
        if (roads.Count == 0) return null;
        var end = roads.Select(r => r.At(r.Closest(from).Along).Position).MinBy(p => Vector2.Distance(p, from));
        float length = Vector2.Distance(from, end);
        if (length is < 0.1f or > LongestPath) return null;
        for (float s = 0.5f; s < length; s += 0.5f)
        {
            var p = Vector2.Lerp(from, end, s / length);
            if (_plan.ToWater(p) < 0.3f || _plan.Buildings.Any(b => b.Distance(p) < 0.4f)) return null;
        }
        return new Polyline([from, end]);
    }

    /// <summary>Yards that people place may lie on top of each other or across a road. Those stay open.</summary>
    private bool RoomForFence(Plot plot)
    {
        if (!IsPlaced(plot)) return true;
        var a = plot.Area;
        return a.Corners().All(c => _terrain.Inside(c, 0.5f)) && !_plan.Plots.Any(p => p.Id != plot.Id && p.Area.Grow(-0.2f).Overlaps(a.Grow(-0.2f)))
            && !_plan.Streets.Any(s => s.Points.Any(p => a.Distance(p) < _recipe.StreetWidth / 2)) && !_plan.Tracks.Any(t => t.Points.Any(p => a.Distance(p) < _plan.LaneWidth / 2))
            && !a.Samples(2).Any(p => _plan.ToWater(p) < 0.5f) && !_plan.Ramparts.SelectMany(w => w.Solids()).Any(s => s.Overlaps(a));
    }
}
