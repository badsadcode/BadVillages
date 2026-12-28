using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BadVillages.Core;

namespace BadVillages.App;

/// <summary>
/// Lets people pick up buildings in the 3D view: click to select, drag to move, pull the handle to turn. Like the
/// <see cref="SketchEditor"/> it is a drawing on top of the view and gets the mouse from there.
/// </summary>
public sealed class BuildingEditor : Control
{
    private const double Grab = 12;
    private static readonly Color Good = Color.Parse("#9BE05C"), Bad = Color.Parse("#F0705A"), Chosen = Color.FromRgb(255, 250, 235), Idle = Color.Parse("#D9A441");
    private static readonly IBrush Dark = new SolidColorBrush(Color.FromArgb(150, 12, 15, 18));

    private readonly Dictionary<string, (BuildingPlan Plan, float Height)> _known = [];
    /// <summary>Hangs on the mouse for a house whose rooms somebody is going to draw.</summary>
    private const string NewOwn = "Own";
    private OwnHouses _own;
    private Placements _yards = Placements.Empty;
    private VillagePlan? _plan;
    private (int Yard, int Building) _chosen = (-1, 0), _over = (-1, 0);

    /// <summary>A yard that hangs on the mouse until it is put down.</summary>
    private Placement? _ghost;
    /// <summary>Whether somebody has turned the ghost. Until then it looks at the nearest road.</summary>
    private bool _turned, _ghostSeen;

    /// <summary>What a drag started from: all other yards, and the one that moves.</summary>
    private (Placements Others, Placement Yard, Vector2 Grip, Point Pressed, bool Turning)? _drag;
    private Placement? _moving;

    public BuildingEditor() => (IsHitTestVisible, ClipToBounds, IsVisible) = (false, true, false);

    public VillageViewport? Viewport { get; set; }

    public event Action<Placements>? Changed;
    public event Action<string>? Refused;
    /// <summary>Somebody put down a house of their own. Its building stands for a house that has no plan yet.</summary>
    public event Action<Placement>? OwnPlaced;
    /// <summary>A house of somebody's own should get other walls and colours.</summary>
    public event Action? OwnLookWanted;
    /// <summary>A home was double-clicked.</summary>
    public event Action? Opened;
    /// <summary>Something else is selected, or something else hangs on the mouse.</summary>
    public event Action? StateChanged;

    public bool Placing => _ghost is not null;
    public bool Dragging => _drag is not null;
    public Placement? Selected => _yards.Of(_chosen.Yard);
    /// <summary>Which of the buildings of the selected yard.</summary>
    public int SelectedBuilding => _chosen.Building;
    /// <summary>The model of the selected building, or null.</summary>
    public string? SelectedModel => Selected is { Buildings.Count: > 0 } yard ? yard.Buildings[Math.Min(_chosen.Building, yard.Buildings.Count - 1)].Model : null;
    public string SelectedName => Selected is not { } yard ? "" : yard.Buildings.Count == 0 ? "village green" : Planner.NameOf(yard.Buildings[Math.Min(_chosen.Building, yard.Buildings.Count - 1)].Model);
    /// <summary>Whether there are other buildings of the same kind to swap it for.</summary>
    public bool HasLooks => SelectedModel is { } model && Looks(model) > 1;

    /// <param name="plan">The village on the screen. It may be a moment behind the yards.</param>
    /// <param name="own">The plans of houses that somebody designed. They may be newer than the village too.</param>
    public void Show(Placements yards, VillagePlan plan, OwnHouses own)
    {
        if (plan != _plan || !own.Equals(_own)) _known.Clear();
        (_yards, _plan, _own) = (yards, plan, own);
        if (yards.Of(_chosen.Yard) is not { } yard || _chosen.Building >= Math.Max(1, yard.Buildings.Count)) _chosen = (-1, 0);
        InvalidateVisual();
        StateChanged?.Invoke();
    }

    /// <summary>Selects a building by itself.</summary>
    public void Select(int yard, int building)
    {
        (_ghost, _drag, _moving) = (null, null, null);
        _chosen = (yard, building);
        InvalidateVisual();
        StateChanged?.Invoke();
    }

    public void Reset()
    {
        (_ghost, _drag, _moving) = (null, null, null);
        _chosen = _over = (-1, 0);
        InvalidateVisual();
        StateChanged?.Invoke();
    }

    /// <summary>Hangs a new building on the mouse.</summary>
    /// <param name="model">Null for a green with a well. Without a letter at the end the next look is chosen, so that not all houses are the same.</param>
    public void StartPlacing(PlotKind kind, string? model)
    {
        Reset();
        if (_plan is null) return;
        if (model is not null && model != NewOwn && !Catalog.CanBuild(model))
        {
            int count = _yards.All.Sum(y => y.Buildings.Count(b => b.Model[..^1] == model));
            model += (char)('A' + count % Looks(model + "A"));
        }
        _ghost = Placement.New(_yards.NextId, kind, model, model is null ? null : Info(model).Plan);
        (_turned, _ghostSeen) = (false, false);
        StateChanged?.Invoke();
    }

    // ---------------------------------------------------------------- what the buttons do

    public void Turn(float degrees)
    {
        if (_ghost is { } ghost) { _ghost = ghost.At(ghost.Anchor, ghost.Turn + degrees); _turned = true; InvalidateVisual(); }
        else if (Selected is { } yard && _drag is null)
        {
            var (others, own) = Own(yard);
            Put(others, own.At(own.Anchor, own.Turn + degrees));
        }
    }

    public void Copy()
    {
        if (Selected is not { } yard) return;
        Reset();
        _ghost = yard with { Id = _yards.NextId };
        (_turned, _ghostSeen) = (true, false);
        StateChanged?.Invoke();
    }

    public void Delete()
    {
        if (Selected is not { } yard || _drag is not null) return;
        int building = _chosen.Building;
        _chosen = _over = (-1, 0);
        Changed?.Invoke(building > 0 ? _yards.With(Placements.WithoutBuilding(yard, building)) : _yards.Without(yard.Id));
    }

    /// <summary>The next house of the same kind in the same place.</summary>
    public void NextLook()
    {
        if (!HasLooks || Selected is not { } yard || _drag is not null) return;
        if (OwnHouses.IsName(SelectedModel)) { OwnLookWanted?.Invoke(); return; }
        var old = yard.Buildings[_chosen.Building];
        string next = old.Model[..^1] + (char)('A' + (old.Model[^1] - 'A' + 1) % Looks(old.Model));
        Put(_yards, yard with { Buildings = [.. yard.Buildings.Select((b, i) => i == _chosen.Building ? b with { Model = next } : b)] });
    }

    /// <summary>How many different buildings of one kind there are.</summary>
    private int Looks(string model) => model == NewOwn ? 1 : OwnHouses.IsName(model) ? 8 : model[..^1] switch
    {
        "House" => _plan is { Recipe: { HomeShape: HomeShape.Drawn, Designs.All.Count: > 0 and var drawn } } ? drawn : 8,
        "Townhouse" => 8, "Warehouse" => 3, "Barn" or "FishingHut" => 2, _ => 1,
    };

    /// <summary>A barn that is moved on its own leaves the farm; the main building takes its whole yard along.</summary>
    private (Placements Others, Placement Yard) Own(Placement yard)
    {
        if (_chosen.Building == 0) return (_yards, yard);
        var (others, own) = _yards.Detach(yard, _chosen.Building, Info(yard.Buildings[_chosen.Building].Model).Plan);
        return (others, own);
    }

    /// <summary>Puts a yard down, unless something is in the way there.</summary>
    private bool Put(Placements others, Placement yard)
    {
        if (Trouble(yard) is { } problem) { Refused?.Invoke(problem); InvalidateVisual(); return false; }
        _yards = others.With(yard);
        _chosen = (yard.Id, yard.Id == _chosen.Yard ? _chosen.Building : 0);
        Changed?.Invoke(_yards);
        return true;
    }

    // ---------------------------------------------------------------- mouse and keys, offered by the viewport

    public bool Press(Point at)
    {
        if (Viewport is null || _plan is null) return false;
        if (_ghost is not null)
        {
            Follow(at);
            var put = _ghost;
            if (put.Buildings.Count > 0 && put.Buildings[0].Model == NewOwn)
            {
                if (Trouble(put) is { } problem) { Refused?.Invoke(problem); return true; }
                Reset();
                OwnPlaced?.Invoke(put);
                return true;
            }
            if (!Put(_yards, put)) return true;
            // Another one of the same kind hangs on the mouse straight away.
            var (kind, model, turned, turn) = (put.Kind, put.Buildings.Count == 0 ? null : put.Buildings[0].Model, _turned, put.Turn);
            if (put.Buildings.Count > 1) { _ghost = put with { Id = _yards.NextId }; return true; }
            StartPlacing(kind, model is null || Looks(model) == 1 || turned ? model : model[..^1]);
            if (turned) { _ghost = _ghost!.At(put.Anchor, turn); _turned = true; }
            return true;
        }
        if (Selected is { } chosen && Handle(chosen) is { } handle && Distance(handle, at) < Grab)
        {
            var (others, own) = Own(chosen);
            (_drag, _moving) = ((others, own, own.Anchor, at, true), own);
            return true;
        }
        _chosen = Find(at);
        if (Selected is { } yard)
        {
            var (others, own) = Own(yard);
            (_drag, _moving) = ((others, own, Viewport.Pick(at), at, false), null);
        }
        InvalidateVisual();
        StateChanged?.Invoke();
        return _chosen.Yard >= 0;
    }

    /// <summary>Opens the plan of the home under the mouse. True if there is one.</summary>
    public bool Open(Point at)
    {
        if (_ghost is not null || Viewport is null || _plan is null || Find(at) is not { Yard: >= 0 } found) return false;
        Select(found.Yard, found.Building);
        if (SelectedModel is null) return false;
        Opened?.Invoke();
        return true;
    }

    /// <summary>True if the movement was used.</summary>
    public bool Move(Point at, bool held)
    {
        if (Viewport is null) return false;
        if (_ghost is not null) { Follow(at); return held; }
        if (_drag is { } drag && held)
        {
            if (_moving is null && Distance(at, drag.Pressed) < 4) return true;
            var place = Viewport.Pick(at);
            if (drag.Turning)
            {
                var way = place - drag.Yard.Anchor;
                if (way.Length() > 0.5f) _moving = drag.Yard.At(drag.Yard.Anchor, MathF.Round(MathF.Atan2(way.X, way.Y) * 180 / MathF.PI / 5) * 5 - (drag.Yard.Buildings.Count > 0 ? drag.Yard.Buildings[0].Turn : 0));
            }
            else _moving = drag.Yard.At(drag.Yard.Anchor + place - drag.Grip, drag.Yard.Turn);
            InvalidateVisual();
            return true;
        }
        var over = Find(at);
        if (over != _over) { _over = over; InvalidateVisual(); }
        return false;
    }

    public bool Release()
    {
        if (_drag is not { } drag) return _ghost is not null;
        var moved = _moving;
        (_drag, _moving) = (null, null);
        if (moved is not null && moved != drag.Yard) Put(drag.Others, moved);
        InvalidateVisual();
        return true;
    }

    public bool Press(Key key, KeyModifiers modifiers)
    {
        if (modifiers is not (KeyModifiers.None or KeyModifiers.Shift) || !Placing && Selected is null) return false;
        switch (key)
        {
            case Key.R: Turn(modifiers == KeyModifiers.Shift ? -15 : 15); return true;
            case Key.C when !Placing: Copy(); return true;
            case Key.N when !Placing: NextLook(); return true;
            case Key.Delete or Key.Back when !Placing: Delete(); return true;
            case Key.Escape: Reset(); return true;
            default: return false;
        }
    }

    private void Follow(Point at)
    {
        var place = Viewport!.Pick(at);
        _ghost = _ghost!.At(place, _turned || _plan!.TowardsRoad(place) is not { } yaw ? _ghost.Turn : yaw * 180 / MathF.PI);
        _ghostSeen = true;
        InvalidateVisual();
    }

    // ---------------------------------------------------------------- where things are

    private (BuildingPlan Plan, float Height) Info(string model)
    {
        if (_known.TryGetValue(model, out var known)) return known;
        var plan = model == NewOwn ? _plan!.Catalog.Own(OwnHouse.Start("Own1", "HouseA")) : _own.Of(model) is { } own ? _plan!.Catalog.Own(own) : _plan!.Catalog.Blueprint(model);
        float height = _plan.Catalog.Find(model) is { } i ? _plan.Catalog.Models[i].Lods[^1].Mesh.Bounds.Max.Y : 5;
        return _known[model] = (plan, height);
    }

    private IEnumerable<(Obb Area, float Height)> Parts(Placement yard) => yard.Buildings.Count == 0 ? [(yard.Area, 0.2f)] : yard.Buildings.Select((b, i) => Info(b.Model) is var (plan, height) ? (yard.Footprint(i, plan.Half), height) : default);

    private string? Trouble(Placement yard)
    {
        bool green = yard.Buildings.Count == 0;
        // A barn that has just left its farm must not run into the house there, so everything but itself counts.
        var others = (_drag?.Others ?? _yards).All.Where(y => y.Id != yard.Id && y.Buildings.Count > 0).SelectMany(Parts).Select(p => p.Area).ToList();
        foreach (var (area, _) in Parts(yard))
        {
            if (_plan!.Hindrance(area) is { } problem) return problem;
            var tight = area.Grow(green ? -2 : -0.2f);
            if (others.Any(o => o.Overlaps(tight))) return "Another building is in the way there.";
        }
        return null;
    }

    /// <summary>The building under the mouse, walls and roof included. The nearest wins.</summary>
    private (int Yard, int Building) Find(Point at)
    {
        (int, int) best = (-1, 0);
        double lowest = double.MinValue;
        foreach (var yard in _yards.All)
            foreach (var ((area, height), i) in Parts(yard).Select((p, i) => (p, i)))
            {
                // Greens lie flat, below everything that stands on them.
                if (Corners(area, 0) is not { } floor || Corners(area, height) is not { } top) continue;
                bool hit = Inside(at, floor) || Inside(at, top) || Enumerable.Range(0, 4).Any(k => Inside(at, [floor[k], floor[(k + 1) % 4], top[(k + 1) % 4], top[k]]));
                double low = floor.Max(p => p.Y) - (yard.Buildings.Count == 0 ? 1e6 : 0);
                if (hit && low > lowest) (best, lowest) = ((yard.Id, i), low);
            }
        return best;
    }

    private Point[]? Corners(Obb area, float height)
    {
        var points = area.Corners().Select(c => Viewport!.Project(c, height)).ToList();
        return points.Any(p => p is null) ? null : [.. points.Select(p => p!.Value)];
    }

    private static bool Inside(Point p, Point[] shape)
    {
        bool inside = false;
        for (int i = 0, j = shape.Length - 1; i < shape.Length; j = i++)
            if (shape[i].Y > p.Y != shape[j].Y > p.Y && p.X < (shape[j].X - shape[i].X) * (p.Y - shape[i].Y) / (shape[j].Y - shape[i].Y) + shape[i].X) inside = !inside;
        return inside;
    }

    /// <summary>Where to pull to turn a yard: in front of its door.</summary>
    private Point? Handle(Placement yard)
    {
        int building = _drag is null ? Math.Min(_chosen.Building, Math.Max(0, yard.Buildings.Count - 1)) : 0;
        var area = Parts(yard).ElementAt(building).Area;
        return Viewport!.Project(area.ToWorld(0, area.Half.Y + 4));
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // ---------------------------------------------------------------- drawing

    public override void Render(DrawingContext context)
    {
        if (Viewport is null || _plan is null) return;
        var built = _plan.Buildings.Select(b => b.Plot).ToHashSet();
        foreach (var yard in _yards.All)
        {
            // What could not be built can still be taken hold of.
            bool missing = yard.Buildings.Count > 0 && !built.Contains(yard.Id) && _plan.Recipe.Placed?.Of(yard.Id) is not null;
            foreach (var ((area, _), i) in Parts(yard).Select((p, i) => (p, i)))
                if (yard.Id == _chosen.Yard && i == _chosen.Building) { if (_moving is null) Outline(context, area, Chosen, 3, true); }
                else if ((yard.Id, i) == _over && !Placing) Outline(context, area, Chosen, 2, false);
                else Outline(context, area, missing ? Bad : Idle, missing ? 3 : 1.2, false);
        }
        var loose = _ghost is not null && _ghostSeen ? _ghost : _moving;
        if (loose is not null)
        {
            var color = Trouble(loose) is null ? Good : Bad;
            Outline(context, loose.Area, color, 1, false);
            foreach (var (area, _) in Parts(loose)) Outline(context, area, color, 3, true);
        }
        if ((loose ?? Selected) is { } shown && Handle(shown) is { } handle && Viewport.Project(shown.Anchor) is { } middle)
        {
            context.DrawLine(new Pen(Dark, 4), middle, handle);
            context.DrawLine(new Pen(new SolidColorBrush(Chosen), 1.5), middle, handle);
            if (_ghost is null) context.DrawEllipse(new SolidColorBrush(Idle), new Pen(Dark, 2), handle, 8, 8);
        }
    }

    private void Outline(DrawingContext context, Obb area, Color color, double width, bool filled)
    {
        // Along each side in steps, so that it follows the ground.
        var corners = area.Corners();
        var points = new List<Point>();
        for (int side = 0; side < 4; side++)
            for (int k = 0; k < 6; k++)
            {
                if (Viewport!.Project(Vector2.Lerp(corners[side], corners[(side + 1) % 4], k / 6f)) is not { } p) return;
                points.Add(p);
            }
        var shape = new PolylineGeometry(points.Append(points[0]), true);
        if (width > 1.5) context.DrawGeometry(null, new Pen(Dark, width + 2, lineJoin: PenLineJoin.Round), shape);
        context.DrawGeometry(filled ? new SolidColorBrush(color, 0.22) : null, new Pen(new SolidColorBrush(color), width, lineJoin: PenLineJoin.Round), shape);
    }
}
