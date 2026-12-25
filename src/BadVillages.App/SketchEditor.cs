using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BadVillages.Core;

namespace BadVillages.App;

public enum SketchTool { Move, Road, Track, Green, Pond, Stream, Square, Wall, Coast, Rows, Quay, Castle, Garrison }

/// <summary>
/// Draws the village's sketch over the 3D view and lets people change it. It never takes the mouse itself: the
/// viewport offers every event here first and keeps what this turns down, so the camera works while drawing.
/// </summary>
public sealed class SketchEditor : Control
{
    private const double GrabPoint = 11, GrabLine = 8;
    private static readonly IBrush Dark = new SolidColorBrush(Color.FromArgb(150, 12, 15, 18));
    private static readonly Dictionary<SketchKind, Color> Colors = new()
    {
        [SketchKind.Road] = Color.Parse("#F0C15A"), [SketchKind.Track] = Color.Parse("#E39A5B"), [SketchKind.Green] = Color.Parse("#9BE05C"), [SketchKind.Pond] = Color.Parse("#62BDF2"), [SketchKind.Stream] = Color.Parse("#62BDF2"), [SketchKind.Square] = Color.Parse("#D9D2C4"), [SketchKind.Wall] = Color.Parse("#E5806F"), [SketchKind.Coast] = Color.Parse("#3FD0C9"), [SketchKind.Rows] = Color.Parse("#C79BE8"), [SketchKind.Quay] = Color.Parse("#F4EBDD"), [SketchKind.Castle] = Color.Parse("#F08FB0"), [SketchKind.Garrison] = Color.Parse("#B9C46A"),
    };

    private readonly Dictionary<SketchShape, Vector2[]> _curves = [];
    private Sketch _sketch = Sketch.Empty;
    private SketchTool _tool;
    private int _shape = -1, _point = -1;
    /// <summary>The line being drawn, click by click or in one stroke.</summary>
    private readonly List<Vector2> _draft = [];
    private Vector2? _cursor;
    private bool _snapped, _stroke;
    private Point _pressed;
    /// <summary>What a drag in progress started from. The recipe only changes when the button is let go.</summary>
    private (Sketch Before, Vector2 From, Vector2 At, bool Whole)? _drag;

    public SketchEditor() => (IsHitTestVisible, ClipToBounds, IsVisible) = (false, true, false);

    /// <summary>Turns screen positions into places on the land and back.</summary>
    public VillageViewport? Viewport { get; set; }
    /// <summary>False while the village under the sketch is out of date.</summary>
    public Func<bool> Ready { get; set; } = () => true;

    /// <summary>Somebody changed the sketch.</summary>
    public event Action<Sketch>? Changed;
    public event Action<string>? Refused;
    /// <summary>Another line, point or tool is active.</summary>
    public event Action? StateChanged;

    public bool Drafting => _draft.Count > 0;
    public bool HasSelection => _shape >= 0;
    private bool Areas => _tool is SketchTool.Green or SketchTool.Pond or SketchTool.Square or SketchTool.Wall or SketchTool.Rows or SketchTool.Castle or SketchTool.Garrison;

    public SketchTool Tool
    {
        get => _tool;
        set { _tool = value; Reset(); }
    }

    /// <summary>Shows a sketch. Keeps the selection if it is the one this editor just made.</summary>
    public void Show(Sketch sketch)
    {
        if (sketch.Equals(_sketch)) return;
        _sketch = sketch;
        _drag = null;
        (_shape, _point) = (-1, -1);
        Refresh();
    }

    public void Reset()
    {
        _draft.Clear();
        _stroke = false;
        if (_drag is { } drag) _sketch = drag.Before;
        _drag = null;
        (_shape, _point) = (-1, -1);
        Refresh();
    }

    public void DeleteSelected()
    {
        if (_shape < 0 || _drag is not null) return;
        var shape = _sketch.Shapes[_shape];
        Sketch next;
        // One point, unless too few would be left to make a line.
        if (_point >= 0 && shape.Points.Count > (shape.IsArea ? 3 : shape.IsLoop ? 5 : 2))
        {
            var points = shape.Points.ToList();
            points.RemoveAt(_point);
            if (shape.IsLoop && _point == 0) points[^1] = points[0];
            next = _sketch.With(_shape, new SketchShape(shape.Kind, points));
        }
        else next = _sketch.Without(_shape);
        (_shape, _point) = (-1, -1);
        Commit(next);
    }

    // ---------------------------------------------------------------- mouse and keys, offered by the viewport

    /// <summary>True if the press was for the sketch and not for the camera.</summary>
    public bool Press(Point at, int clicks)
    {
        if (!IsVisible || Viewport is null) return false;
        if (!Ready()) return true;
        _pressed = at;
        if (_tool != SketchTool.Move)
        {
            if (clicks >= 2 && _draft.Count > 1) { Finish(); return true; }
            var (place, _) = Snap(at);
            // Clicking the first point again closes the line.
            if (_draft.Count > 2 && Near(_draft[0], at, GrabPoint)) { _draft.Add(_draft[0]); Finish(); return true; }
            _draft.Add(place);
            Refresh();
            return true;
        }

        var hit = Find(at);
        (_shape, _point) = (hit.Shape, hit.Point);
        if (_shape >= 0)
        {
            var from = Viewport.Pick(at);
            _drag = (_sketch, hit.Point >= 0 ? _sketch.Shapes[_shape].Points[hit.Point] : from, from, hit.Inside);
        }
        Refresh();
        return _shape >= 0;
    }

    /// <summary>True if the movement was used. <paramref name="held"/> says whether the left button is down.</summary>
    public bool Move(Point at, bool held)
    {
        if (!IsVisible || Viewport is null) return false;
        if (_tool != SketchTool.Move)
        {
            if (held && _draft.Count > 0 && (_stroke || Distance(at, _pressed) > 7))
            {
                if (!_stroke && _draft.Count > 1) return true; // clicking point by point: a shaky hand is no stroke
                _stroke = true;
                _draft.Add(Viewport.Pick(at));
            }
            (_cursor, _snapped) = Snap(at);
            Refresh(false);
            return held;
        }
        if (_drag is not { } drag || !held)
        {
            _cursor = null;
            return false;
        }
        if (drag.At == drag.From && Distance(at, _pressed) < 4) return true;
        try { Drag(drag, at); }
        catch (FormatException) { } // two points on top of each other: wait until they part again
        Refresh(false);
        return true;
    }

    public bool Release(Point at)
    {
        if (!IsVisible || Viewport is null) return false;
        if (_stroke)
        {
            _stroke = false;
            _draft[^1] = Snap(at).Place;
            var kind = Kind;
            var stroke = _draft.ToList();
            _draft.Clear();
            Add(() => SketchShape.Freehand(kind, stroke));
            return true;
        }
        if (_drag is not { } drag) return _tool != SketchTool.Move;
        _drag = null;
        // A bend's new point is what Del should take back.
        if (_point < 0 && !drag.Whole && _sketch.Shapes[_shape].Points.Count > drag.Before.Shapes[_shape].Points.Count) _point = Segment(drag.Before.Shapes[_shape], drag.From) + 1;
        if (!_sketch.Equals(drag.Before)) Commit(_sketch);
        return true;
    }

    /// <summary>True if the key was meant for the sketch.</summary>
    public bool Press(Key key, KeyModifiers modifiers)
    {
        if (!IsVisible) return false;
        bool undo = key == Key.Z && modifiers == KeyModifiers.Control;
        if (modifiers != KeyModifiers.None && !undo) return false;
        if (Drafting)
        {
            if (key == Key.Enter) Finish();
            else if (key == Key.Escape) Reset();
            else if (undo || key is Key.Back or Key.Delete) { _draft.RemoveAt(_draft.Count - 1); Refresh(); }
            else return false;
            return true;
        }
        if (key is Key.Delete or Key.Back && HasSelection) { DeleteSelected(); return true; }
        if (key == Key.Escape && (HasSelection || _drag is not null)) { Reset(); return true; }
        return false;
    }

    // ---------------------------------------------------------------- editing

    private SketchKind Kind => Enum.Parse<SketchKind>(_tool.ToString());

    public void Finish()
    {
        if (!Drafting) return;
        var kind = Kind;
        var points = _draft.ToList();
        _draft.Clear();
        Add(() => new SketchShape(kind, points));
    }

    private void Add(Func<SketchShape> make)
    {
        try
        {
            var next = _sketch.With(make());
            Commit(next);
        }
        catch (FormatException e) { Refused?.Invoke(e.Message); }
        Refresh();
    }

    private void Commit(Sketch next)
    {
        _sketch = next;
        Refresh();
        Changed?.Invoke(next);
    }

    private void Drag((Sketch Before, Vector2 From, Vector2 At, bool Whole) drag, Point at)
    {
        var shape = drag.Before.Shapes[_shape];
        var to = drag.Whole ? Viewport!.Pick(at) : Snap(at, _shape).Place;
        if (drag.Whole)
        {
            // By its middle an area moves as a whole.
            _sketch = drag.Before.With(_shape, new SketchShape(shape.Kind, shape.Points.Select(p => p + to - drag.From)));
        }
        else if (_point >= 0)
        {
            // Lines that share this point stay joined.
            _sketch = new Sketch(drag.Before.Shapes.Select((s, i) => i == _shape || Joins(s, shape.Kind) ? new SketchShape(s.Kind, s.Points.Select(p => p == drag.From ? to : p)) : s));
        }
        else
        {
            // Anywhere else on the line, pulling bends it: a new point appears under the mouse.
            var points = shape.Points.ToList();
            points.Insert(Segment(shape, drag.From) + 1, to);
            _sketch = drag.Before.With(_shape, new SketchShape(shape.Kind, points));
        }
        _drag = drag with { At = to + new Vector2(1e-3f) };
    }

    /// <summary>Between which two of its points a place on a curve lies.</summary>
    private static int Segment(SketchShape shape, Vector2 at)
    {
        var line = shape.ToLine();
        float along = line.Closest(at).Along;
        for (int i = shape.Points.Count - 1; i > 0; i--)
            if (line.Closest(shape.Points[i]).Along <= along) return i;
        return 0;
    }

    /// <summary>Roads and tracks meet at shared points, and so do streams, but a road crosses a stream anywhere. A coast and a quay meet nothing.</summary>
    private static bool Joins(SketchShape line, SketchKind kind) => !line.IsArea && line.Kind is not (SketchKind.Coast or SketchKind.Quay) && kind is not (SketchKind.Coast or SketchKind.Quay) && (line.Kind == SketchKind.Stream) == (kind == SketchKind.Stream);

    /// <summary>Lines hook onto others near the mouse, so that junctions really meet.</summary>
    private (Vector2 Place, bool Snapped) Snap(Point at, int except = -1)
    {
        var place = Viewport!.Pick(at);
        if (_tool == SketchTool.Move ? except < 0 || _sketch.Shapes[except].IsArea : Areas) return (place, false);
        var kind = except < 0 ? Kind : _sketch.Shapes[except].Kind;
        Vector2? best = null;
        double nearest = GrabPoint;
        for (int i = 0; i < _sketch.Shapes.Count; i++)
        {
            var shape = _sketch.Shapes[i];
            if (i == except || !Joins(shape, kind)) continue;
            // A shared point beats any place along the line.
            foreach (var p in shape.Points) if (Screen(p) is { } s && Distance(s, at) is var d && d < nearest) (best, nearest) = (p, d);
        }
        if (best is null)
            for (int i = 0; i < _sketch.Shapes.Count; i++)
            {
                var shape = _sketch.Shapes[i];
                if (i == except || !Joins(shape, kind)) continue;
                foreach (var p in Curve(shape)) if (Screen(p) is { } s && Distance(s, at) is var d && d < nearest) (best, nearest) = (p, d);
            }
        return (best ?? place, best is not null);
    }

    private (int Shape, int Point, bool Inside) Find(Point at)
    {
        (int, int) best = (-1, -1);
        double nearest = GrabPoint;
        // A quay lies on the coast and takes its place there. Otherwise the selected line wins where several share a point.
        int quay = _sketch.Shapes.ToList().FindIndex(s => s.Kind == SketchKind.Quay);
        foreach (int i in Enumerable.Range(0, _sketch.Shapes.Count).OrderBy(i => i != quay).ThenBy(i => i != _shape))
            for (int k = 0; k < _sketch.Shapes[i].Points.Count; k++)
                if (Screen(_sketch.Shapes[i].Points[k]) is { } s && Distance(s, at) < nearest) (best, nearest) = ((i, k), Distance(s, at));
        if (best.Item1 >= 0) return (best.Item1, best.Item2, false);
        nearest = GrabLine;
        for (int i = 0; i < _sketch.Shapes.Count; i++)
        {
            var curve = Curve(_sketch.Shapes[i]);
            for (int k = 1; k < curve.Length; k++)
                if (Screen(curve[k - 1]) is { } a && Screen(curve[k]) is { } b && ToSegment(at, a, b) is var d && d < nearest) (best, nearest) = ((i, -1), d);
        }
        if (best.Item1 >= 0 && quay >= 0 && _sketch.Shapes[best.Item1].Kind == SketchKind.Coast && Curve(_sketch.Shapes[quay]) is var edge && Enumerable.Range(1, edge.Length - 1).Any(k => Screen(edge[k - 1]) is { } a && Screen(edge[k]) is { } b && ToSegment(at, a, b) < GrabLine)) best = (quay, -1);
        if (best.Item1 >= 0) return (best.Item1, -1, false);
        var place = Viewport!.Pick(at);
        // Ponds lie on greens, so the smallest area is the one on top. A wall is only its line, or everything would be on it.
        var inside = Enumerable.Range(0, _sketch.Shapes.Count).Where(i => _sketch.Shapes[i].Kind != SketchKind.Wall && _sketch.Shapes[i].IsArea && _sketch.Shapes[i].ToArea().Contains(place)).ToList();
        return inside.Count == 0 ? (-1, -1, false) : (inside.MinBy(i => _sketch.Shapes[i].ToArea().Area), -1, true);
    }

    private bool Near(Vector2 p, Point at, double reach) => Screen(p) is { } s && Distance(s, at) < reach;
    private Point? Screen(Vector2 p) => Viewport!.Project(p);
    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static double ToSegment(Point p, Point a, Point b)
    {
        var ab = b - a;
        double t = Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / Math.Max(ab.X * ab.X + ab.Y * ab.Y, 1e-9), 0, 1);
        return Distance(p, a + ab * t);
    }

    private Vector2[] Curve(SketchShape shape)
    {
        if (_curves.TryGetValue(shape, out var points)) return points;
        if (_curves.Count > 200) _curves.Clear(); // every step of a drag leaves one behind
        return _curves[shape] = shape.ToLine().Points;
    }

    private void Refresh(bool state = true)
    {
        InvalidateVisual();
        if (state) StateChanged?.Invoke();
    }

    // ---------------------------------------------------------------- drawing

    public override void Render(DrawingContext context)
    {
        if (Viewport is null) return;
        foreach (int i in Enumerable.Range(0, _sketch.Shapes.Count).OrderBy(i => !_sketch.Shapes[i].IsArea))
        {
            var shape = _sketch.Shapes[i];
            Line(context, Curve(shape), shape.Kind, i == _shape);
        }
        if (_tool == SketchTool.Move)
            for (int i = 0; i < _sketch.Shapes.Count; i++)
                for (int k = 0; k < _sketch.Shapes[i].Points.Count; k++) Dot(context, _sketch.Shapes[i].Points[k], Colors[_sketch.Shapes[i].Kind], i == _shape ? k == _point ? 7 : 5.5 : 4, i == _shape && k == _point);
        else
        {
            if (_draft.Count > 0)
            {
                IEnumerable<Vector2> points = _stroke || _cursor is null ? _draft : _draft.Append(_cursor.Value);
                Vector2[] curve;
                try { curve = _stroke ? [.. points] : new SketchShape(Areas && points.Count() < 3 ? SketchKind.Road : Kind, points).ToLine().Points; }
                catch (FormatException) { curve = [.. points]; }
                Line(context, curve, Kind, true);
                if (!_stroke) foreach (var p in _draft) Dot(context, p, Colors[Kind], 4.5, false);
            }
            if (_cursor is { } c) Dot(context, c, Colors[Kind], _snapped ? 7 : 4.5, _snapped);
        }
    }

    private void Line(DrawingContext context, Vector2[] curve, SketchKind kind, bool strong)
    {
        bool area = kind is SketchKind.Green or SketchKind.Pond or SketchKind.Square or SketchKind.Rows or SketchKind.Garrison;
        var color = Colors[kind];
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            bool open = false;
            foreach (var p in curve)
            {
                // Parts behind the camera leave a gap.
                if (Screen(p) is not { } s) { if (open) g.EndFigure(false); open = false; continue; }
                if (open) g.LineTo(s); else g.BeginFigure(s, area);
                open = true;
            }
            if (open) g.EndFigure(false);
        }
        double width = kind is SketchKind.Road or SketchKind.Stream or SketchKind.Wall or SketchKind.Coast or SketchKind.Quay or SketchKind.Castle ? 3.5 : 2.2;
        context.DrawGeometry(area ? new SolidColorBrush(color, strong ? 0.28 : 0.14) : null, new Pen(Dark, width + 3, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geometry);
        context.DrawGeometry(null, new Pen(new SolidColorBrush(strong ? Color.FromRgb(255, 250, 235) : color), width, kind == SketchKind.Track ? new DashStyle([3, 2], 0) : null, PenLineCap.Round, PenLineJoin.Round), geometry);
    }

    private void Dot(DrawingContext context, Vector2 at, Color color, double radius, bool full)
    {
        if (Screen(at) is not { } s) return;
        context.DrawEllipse(new SolidColorBrush(full ? Avalonia.Media.Colors.White : color), new Pen(Dark, 2), s, radius, radius);
    }
}
