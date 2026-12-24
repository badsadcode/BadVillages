using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BadVillages.Core;
using Rect = Avalonia.Rect;

namespace BadVillages.App;

/// <summary>Draws one house from above as rectangles on a half-metre grid. The street is at the bottom.</summary>
public sealed class HouseEditor : Control
{
    /// <summary>Metres from the middle to each edge of the paper.</summary>
    private const float Reach = 10.5f;
    private const double Grab = 7;
    private static readonly Color Ink = Color.Parse("#F0C15A"), Good = Color.Parse("#9BE05C");
    private static readonly IBrush Paper = new SolidColorBrush(Color.Parse("#191D21")), Label = new SolidColorBrush(Color.Parse("#9AA3AB"));
    private static readonly Pen Fine = new(new SolidColorBrush(Color.FromArgb(18, 255, 255, 255))), Metre5 = new(new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)));

    private readonly record struct Span(float X0, float Z0, float X1, float Z1)
    {
        public static Span Of(Block b) => new(b.X - b.Width / 2, b.Z - b.Depth / 2, b.X + b.Width / 2, b.Z + b.Depth / 2);
        public Block ToBlock() => new((X0 + X1) / 2, (Z0 + Z1) / 2, MathF.Abs(X1 - X0), MathF.Abs(Z1 - Z0));
    }

    private List<Block> _blocks = [];
    private HouseShapes.Design? _design;
    private int _selected = -1;
    /// <summary>What a drag started from, and which sides follow the mouse. None is the whole rectangle, and a new one has no rectangle yet.</summary>
    private (List<Block> Before, Vector2 From, Span Start, int SideX, int SideZ, bool New)? _drag;

    public HouseEditor() => (Focusable, ClipToBounds, Height) = (true, true, 300);

    /// <summary>Somebody changed the house. Only raised when the button is let go.</summary>
    public event Action<HouseDesign>? Changed;
    public event Action? SelectionChanged;
    public bool HasSelection => _selected >= 0;

    public void Show(HouseDesign? house)
    {
        if (house is not null && house.Blocks.SequenceEqual(_blocks) || _drag is not null) return;
        _blocks = [.. house?.Blocks ?? []];
        if (_selected >= _blocks.Count) _selected = -1;
        Refresh();
    }

    public void DeleteSelected()
    {
        if (_selected < 0 || _drag is not null) return;
        _blocks.RemoveAt(_selected);
        _selected = -1;
        Refresh();
        Changed?.Invoke(new([.. _blocks]));
    }

    // ---------------------------------------------------------------- mouse and keys

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        e.Handled = true;
        var at = e.GetPosition(this);
        var place = Snap(Place(at));
        // The selected rectangle wins where several share an edge, then the one drawn last.
        foreach (int i in Enumerable.Range(0, _blocks.Count).OrderBy(i => i != _selected).ThenByDescending(i => i))
        {
            var s = Span.Of(_blocks[i]);
            var (a, b) = (Screen(s.X0, s.Z0), Screen(s.X1, s.Z1));
            if (at.X < a.X - Grab || at.X > b.X + Grab || at.Y < a.Y - Grab || at.Y > b.Y + Grab) continue;
            int x = Math.Abs(at.X - a.X) < Grab ? -1 : Math.Abs(at.X - b.X) < Grab ? 1 : 0, z = Math.Abs(at.Y - a.Y) < Grab ? -1 : Math.Abs(at.Y - b.Y) < Grab ? 1 : 0;
            _selected = i;
            _drag = ([.. _blocks], place, s, x, z, false);
            e.Pointer.Capture(this);
            Refresh();
            return;
        }
        _selected = -1;
        if (_blocks.Count < HouseDesign.MostBlocks) { _drag = ([.. _blocks], place, new(place.X, place.Y, place.X, place.Y), 1, 1, true); e.Pointer.Capture(this); }
        Refresh();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag is not { } d) return;
        var by = Snap(Place(e.GetPosition(this))) - d.From;
        var s = d.Start;
        if (d.SideX == 0 && d.SideZ == 0)
        {
            const float edge = 10;
            by = new(Math.Clamp(by.X, -edge - s.X0, edge - s.X1), Math.Clamp(by.Y, -edge - s.Z0, edge - s.Z1));
            s = new(s.X0 + by.X, s.Z0 + by.Y, s.X1 + by.X, s.Z1 + by.Y);
        }
        else
        {
            if (d.SideX < 0) s = s with { X0 = s.X0 + by.X }; else if (d.SideX > 0) s = s with { X1 = s.X1 + by.X };
            if (d.SideZ < 0) s = s with { Z0 = s.Z0 + by.Y }; else if (d.SideZ > 0) s = s with { Z1 = s.Z1 + by.Y };
        }
        _blocks = [.. d.Before];
        var block = s.ToBlock();
        // Pulled flat, it is gone until the mouse moves away again.
        if (block.Width < 0.5f || block.Depth < 0.5f) { if (!d.New) _blocks[_selected] = d.Before[_selected]; else _selected = -1; }
        else if (d.New) { _blocks.Add(block); _selected = _blocks.Count - 1; }
        else _blocks[_selected] = block;
        Refresh();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag is not { } d) return;
        _drag = null;
        e.Pointer.Capture(null);
        if (!_blocks.SequenceEqual(d.Before)) Changed?.Invoke(new([.. _blocks]));
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Cancel();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Delete or Key.Back && HasSelection) { DeleteSelected(); e.Handled = true; }
        else if (e.Key == Key.Escape && _drag is not null) { Cancel(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    private void Cancel()
    {
        if (_drag is not { } d) return;
        (_blocks, _drag) = (d.Before, null);
        if (d.New) _selected = -1;
        Refresh();
    }

    private void Refresh()
    {
        _design = _blocks.Count == 0 ? null : HouseShapes.Read(_blocks);
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    // ---------------------------------------------------------------- drawing

    private double Scale => Math.Min(Bounds.Width, Bounds.Height) / (2 * Reach);
    private Point Screen(float x, float z) => new(Bounds.Width / 2 + x * Scale, Bounds.Height / 2 + z * Scale);
    private Vector2 Place(Point p) => new((float)((p.X - Bounds.Width / 2) / Scale), (float)((p.Y - Bounds.Height / 2) / Scale));
    private static Vector2 Snap(Vector2 p) => new(Math.Clamp(MathF.Round(p.X * 2) / 2, -10, 10), Math.Clamp(MathF.Round(p.Y * 2) / 2, -10, 10));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Paper, new Rect(Bounds.Size));
        for (int i = -10; i <= 10; i++)
        {
            var pen = i % 5 == 0 ? Metre5 : Fine;
            context.DrawLine(pen, Screen(i, -10), Screen(i, 10));
            context.DrawLine(pen, Screen(-10, i), Screen(10, i));
        }
        for (int i = 0; i < _blocks.Count; i++)
        {
            var s = Span.Of(_blocks[i]);
            context.DrawRectangle(new SolidColorBrush(Ink, i == _selected ? 0.30 : 0.16), new Pen(new SolidColorBrush(Ink, i == _selected ? 1 : 0.55), i == _selected ? 2 : 1), new Rect(Screen(s.X0, s.Z0), Screen(s.X1, s.Z1)));
        }
        if (_design is { Problem: null } d)
        {
            // What will be built: the hall and its wings with their ridges, and the door.
            var pen = new Pen(new SolidColorBrush(Good), 2);
            var ridge = new Pen(new SolidColorBrush(Good, 0.6), 1.2, new DashStyle([4, 3], 0));
            Outline(new(-d.Width / 2, -d.Depth / 2, d.Width / 2, d.Depth / 2));
            context.DrawLine(ridge, At(-d.Width / 2, 0), At(d.Width / 2, 0));
            foreach (var w in d.Wings)
            {
                float half = w.Wide / 2, near = w.Side is Face.Front or Face.Back ? d.Depth / 2 : d.Width / 2, far = near + w.Length;
                (float X, float Z) Out(float along, float away) => w.Side switch { Face.Front => (along, away), Face.Back => (along, -away), Face.Right => (away, along), _ => (-away, along) };
                var (a, b) = (Out(w.Along - half, near), Out(w.Along + half, far));
                Outline(new(a.X, a.Z, b.X, b.Z));
                var (r0, r1) = (Out(w.Along, near), Out(w.Along, far));
                context.DrawLine(ridge, At(r0.X, r0.Z), At(r1.X, r1.Z));
            }
            float door = HouseShapes.DoorPlace(d).Along;
            context.DrawLine(new Pen(Brushes.White, 5), At(door - 0.5f, d.Depth / 2), At(door + 0.5f, d.Depth / 2));

            Point At(float x, float z) { var p = d.ToDrawing(new(x, z)); return Screen(p.X, p.Y); }
            void Outline(Span s) => context.DrawRectangle(null, pen, new Rect(At(s.X0, s.Z0), At(s.X1, s.Z1)).Normalize());
        }
        if (_selected >= 0) Write(string.Create(CultureInfo.CurrentCulture, $"{_blocks[_selected].Width:0.#} × {_blocks[_selected].Depth:0.#} m"), new(6, 4));
        else if (_blocks.Count == 0) Write("Drag here to draw a rectangle", new(6, 4));
        var street = Text("Street this way ↓");
        context.DrawText(street, new(Bounds.Width - street.Width - 6, Bounds.Height - street.Height - 4));

        void Write(string text, Point at) => context.DrawText(Text(text), at);
        static FormattedText Text(string text) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 12, Label);
    }
}
