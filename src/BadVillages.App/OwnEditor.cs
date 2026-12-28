using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BadVillages.Core;
using Rect = Avalonia.Rect;

namespace BadVillages.App;

public enum OwnPart { None, Room, Doorway, Door }

/// <summary>
/// The rooms of one house from above, to draw with the mouse: drag on empty paper for a new room, on a room to move it, on a
/// wall to move that wall. The street the house was built for is at the bottom.
/// </summary>
public sealed class OwnEditor : Control
{
    private const double Grab = 8;
    private static readonly Color Good = Color.Parse("#9BE05C"), Bad = Color.Parse("#F0705A"), Straw = Color.Parse("#F0C15A");
    private static readonly IBrush Paper = Brush("#191D21"), Label = Brush("#F2F0E8"), Faint = Brush("#9AA3AB"), Outer = Brush("#D8D2C2"), Inner = Brush("#B9B2A0"), Way = Brush("#5A4A33"), DoorInk = Brush("#F0C15A"), Fire = Brush("#E8803A"), Step = Brush("#9C7F58");
    private static readonly Pen Fine = new(Brush("#0EFFFFFF")), Metre = new(Brush("#22FFFFFF")), Metre5 = new(Brush("#40FFFFFF"));

    /// <summary>A wall that follows the mouse, with the sides of all rooms that touch it there.</summary>
    /// <param name="Low">Whether it is the left or upper side of the room.</param>
    private sealed record Line(bool AlongZ, float At, IReadOnlyList<(int Room, bool Low)> Sides, float From, float To);
    private sealed record DragState(OwnHouse Before, Vector2 From, OwnPart Part, int Index, Line? Across, Line? Down, bool New);

    private OwnHouse? _house, _shown;
    private OwnLayout? _layout;
    private BuildingPlan? _built;
    private (OwnPart Part, int Index) _pick;
    private DragState? _drag;
    private Vector2 _mouse;
    private bool _over, _adding;
    /// <summary>What the paper shows. It stays put while something is dragged.</summary>
    private Vector2 _middle;
    private float _reach = 8;

    public OwnEditor() => (Focusable, ClipToBounds) = (true, true);

    /// <summary>Somebody changed the drawing. Raised when the button is let go, and also if it cannot be built.</summary>
    public event Action<OwnHouse>? Changed;
    public event Action? StateChanged;

    public OwnHouse? House => _house;
    public OwnLayout? Layout => _layout;
    public (OwnPart Part, int Index) Picked => _pick;
    public OwnRoom? Room => _pick.Part == OwnPart.Room ? _house!.Rooms[_pick.Index] : null;
    /// <summary>Whether the next click on a wall between two rooms makes a doorway.</summary>
    public bool AddingDoorway { get => _adding; set { _adding = value; Refresh(); } }

    /// <param name="built">The house as it stands, for its hearth and stair. Null if this drawing has not been built.</param>
    public void Show(OwnHouse? house, BuildingPlan? built)
    {
        if (_drag is not null) return;
        bool other = _shown?.Name != house?.Name || _house is null;
        (_shown, _house, _built) = (house, house, built);
        if (other) (_pick, _adding) = (default, false);
        if (house is null || _pick.Part == OwnPart.Room && _pick.Index >= house.Rooms.Count) _pick = default;
        Refresh();
        if (_pick.Part == OwnPart.Doorway && _pick.Index >= (_layout?.Doorways.Count ?? 0)) { _pick = default; StateChanged?.Invoke(); }
        Fit(other);
    }

    // ---------------------------------------------------------------- what the buttons do

    public void SetUse(RoomUse use)
    {
        if (_drag is null && Room is { } room && room.Use != use) Put(WithRoom(_house!, _pick.Index, room with { Use = use }));
    }

    public void SetUpper(bool upper) { if (_drag is null && _house is { } h && h.Upper != upper) Put(h with { Upper = upper }); }

    /// <summary>Cuts the picked room in two across its longer side.</summary>
    public void Divide()
    {
        if (_drag is not null || Room is not { } room) return;
        var a = room.Area;
        bool across = a.Width >= a.Depth;
        float at = OwnHouse.Snap(across ? a.Center.X : a.Center.Y);
        var (one, two) = across ? (a with { MaxX = at }, a with { MinX = at }) : (a with { MaxZ = at }, a with { MinZ = at });
        // The larger half keeps its name.
        var rooms = _house!.Rooms.ToList();
        rooms[_pick.Index] = OwnRoom.Of(one, room.Use);
        rooms.Add(OwnRoom.Of(two, RoomUse.Chamber));
        Put(_house with { Rooms = rooms });
    }

    public void Delete()
    {
        if (_drag is not null || _house is not { } h) return;
        if (_pick.Part == OwnPart.Room)
        {
            int gone = _pick.Index;
            _pick = default;
            Put(h with { Rooms = [.. h.Rooms.Where((_, i) => i != gone)] });
        }
        else if (_pick.Part == OwnPart.Doorway)
        {
            int gone = _pick.Index;
            _pick = default;
            Put(h with { Doorways = [.. _layout!.Doorways.Where((_, i) => i != gone).Select(d => OwnSpot.Of(d.At))] });
        }
    }

    public void Cancel()
    {
        if (_drag is { } d) { (_house, _drag) = (d.Before, null); if (d.New) _pick = default; }
        else if (_adding) _adding = false;
        else _pick = default;
        Refresh();
    }

    private void Put(OwnHouse house)
    {
        _house = house;
        Refresh();
        Changed?.Invoke(house);
        Fit(false);
    }

    // ---------------------------------------------------------------- mouse and keys

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _house is not { } h) return;
        Focus();
        e.Handled = true;
        var at = e.GetPosition(this);
        var place = Place(at);
        if (_adding)
        {
            if (WallNear(place) is not { } wall) return;
            var spot = OwnSpot.Of(wall.Spot(wall.Closest(place)));
            _adding = false;
            Put(h with { Doorways = [.. _layout!.Doorways.Select(d => OwnSpot.Of(d.At)), spot] });
            int added = _layout!.Doorways.ToList().FindIndex(d => Vector2.Distance(d.At, spot.At) < 0.3f);
            if (added >= 0) _pick = (OwnPart.Doorway, added);
            Refresh();
            return;
        }
        _pick = Hit(at);
        var (across, down) = _pick.Part is OwnPart.Door or OwnPart.Doorway ? (null, null) : (LineNear(at, true), LineNear(at, false));
        bool fresh = _pick.Part == OwnPart.None && across is null && down is null;
        if (fresh && h.Rooms.Count >= OwnHouse.MostRooms) { Refresh(); return; }
        _drag = new DragState(h, Snap(place), _pick.Part, _pick.Index, across, down, fresh);
        e.Pointer.Capture(this);
        Refresh();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        (_mouse, _over) = (Place(at), true);
        if (_drag is not { } d)
        {
            var part = _house is null ? OwnPart.None : Hit(at).Part;
            bool door = part is OwnPart.Door or OwnPart.Doorway, x = !door && LineNear(at, true) is not null, z = !door && LineNear(at, false) is not null;
            Cursor = new Cursor(_adding ? StandardCursorType.Cross : door ? StandardCursorType.Hand : x && z ? StandardCursorType.SizeAll : x ? StandardCursorType.SizeWestEast : z ? StandardCursorType.SizeNorthSouth : part == OwnPart.Room ? StandardCursorType.SizeAll : StandardCursorType.Cross);
            if (_adding) InvalidateVisual();
            return;
        }
        var h = d.Before;
        var to = Snap(_mouse);
        var by = to - d.From;
        if (d.Part == OwnPart.Door) h = h with { Door = OwnSpot.Of(_mouse) };
        else if (d.Part == OwnPart.Doorway && d.Index < (OwnLayout.Read(h).Doorways.Count))
        {
            var ways = OwnLayout.Read(h).Doorways.Select(w => w.At).ToList();
            if (_layout is { Walls.Count: > 0 } layout && layout.Walls.MinBy(w => w.Distance(_mouse)) is var wall) ways[d.Index] = wall.Spot(wall.Closest(_mouse));
            h = h with { Doorways = [.. ways.Select(OwnSpot.Of)] };
        }
        else if (d.New)
        {
            var area = Free(h, Magnet(h, d.From, -1), Magnet(h, to, -1));
            if (area.Width < OwnHouse.Grid || area.Depth < OwnHouse.Grid) _pick = default;
            else { h = h with { Rooms = [.. h.Rooms, OwnRoom.Of(area, h.Rooms.Count == 0 ? RoomUse.Living : RoomUse.Chamber)] }; _pick = (OwnPart.Room, h.Rooms.Count - 1); }
        }
        else if (d.Across is not null || d.Down is not null)
        {
            if (d.Across is { } a) h = Moved(h, a, a.At + by.X);
            if (d.Down is { } b) h = Moved(h, b, b.At + by.Y);
        }
        else if (d.Part == OwnPart.Room && d.Index < h.Rooms.Count)
        {
            // Whichever of its corners is closer to the walls of others pulls the room there.
            var room = h.Rooms[d.Index];
            Vector2 low = new Vector2(room.Area.MinX, room.Area.MinZ) + by, high = new Vector2(room.Area.MaxX, room.Area.MaxZ) + by, a = Magnet(h, low, d.Index) - low, b = Magnet(h, high, d.Index) - high;
            by += new Vector2(Nearer(a.X, b.X), Nearer(a.Y, b.Y));
            h = WithRoom(h, d.Index, room with { X = room.X + by.X, Z = room.Z + by.Y });
            static float Nearer(float p, float q) => p == 0 ? q : q == 0 ? p : MathF.Abs(p) < MathF.Abs(q) ? p : q;
        }
        _house = h;
        Refresh();
        if (d.Part == OwnPart.Doorway && _layout is { } now) _pick = (OwnPart.Doorway, d.Index < now.Doorways.Count ? d.Index : 0);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag is not { } d) return;
        _drag = null;
        e.Pointer.Capture(null);
        if (_house != d.Before) Put(_house!);
        Refresh();
    }

    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _over = false; InvalidateVisual(); }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag is not null) Cancel();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Delete or Key.Back) { Delete(); e.Handled = true; }
        else if (e.Key == Key.Escape) { Cancel(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    /// <summary>The front door and the doorways are small and lie on walls, so they come first.</summary>
    private (OwnPart Part, int Index) Hit(Point at)
    {
        if (_layout is { Problems.Count: 0 } layout)
        {
            if (Distance(at, Screen(layout.Door)) < Math.Max(Grab + 2, 0.5 * Scale)) return (OwnPart.Door, 0);
            for (int i = 0; i < layout.Doorways.Count; i++) if (Distance(at, Screen(layout.Doorways[i].At)) < Math.Max(Grab, 0.45 * Scale)) return (OwnPart.Doorway, i);
        }
        var place = Place(at);
        for (int i = _house!.Rooms.Count - 1; i >= 0; i--) if (_house.Rooms[i].Area.Contains(place)) return (OwnPart.Room, i);
        return default;
    }

    private OwnLayout.Shared? WallNear(Vector2 place)
    {
        if (_layout is not { Walls.Count: > 0 } layout) return null;
        var wall = layout.Walls.MinBy(w => w.Distance(place));
        return wall.Distance(place) * Scale < 40 ? wall : null;
    }

    /// <summary>The wall under the mouse. A wall between rooms is one wall, so both sides of it move.</summary>
    private Line? LineNear(Point at, bool alongZ)
    {
        var sides = new List<(int Room, bool Low, float At, float From, float To, double Off)>();
        double along = alongZ ? at.Y : at.X, off = alongZ ? at.X : at.Y;
        for (int i = 0; i < _house!.Rooms.Count; i++)
        {
            var a = _house.Rooms[i].Area;
            var (p, q) = (Screen(new Vector2(a.MinX, a.MinZ)), Screen(new Vector2(a.MaxX, a.MaxZ)));
            sides.Add((i, true, alongZ ? a.MinX : a.MinZ, alongZ ? a.MinZ : a.MinX, alongZ ? a.MaxZ : a.MaxX, Off(alongZ ? p.X : p.Y)));
            sides.Add((i, false, alongZ ? a.MaxX : a.MaxZ, alongZ ? a.MinZ : a.MinX, alongZ ? a.MaxZ : a.MaxX, Off(alongZ ? q.X : q.Y)));
            double Off(double line) => along > (alongZ ? p.Y : p.X) - Grab && along < (alongZ ? q.Y : q.X) + Grab ? Math.Abs(off - line) : double.MaxValue;
        }
        var near = sides.Where(s => s.Off < Grab).OrderBy(s => s.Off).ToList();
        if (near.Count == 0) return null;
        // All rooms that share a piece of this wall, and those that share a piece with them.
        var chain = new List<(int Room, bool Low, float At, float From, float To, double Off)> { near[0] };
        for (int i = 0; i < chain.Count; i++)
            chain.AddRange(sides.Where(s => MathF.Abs(s.At - chain[i].At) < 0.01f && s.From < chain[i].To - 0.01f && s.To > chain[i].From + 0.01f && !chain.Contains(s)).ToList());
        return new Line(alongZ, chain[0].At, [.. chain.Select(c => (c.Room, c.Low))], chain.Min(c => c.From), chain.Max(c => c.To));
    }

    /// <summary>The house with one wall at another place, as far as its rooms allow. Doors in it come along.</summary>
    private static OwnHouse Moved(OwnHouse h, Line line, float to)
    {
        var rooms = h.Rooms.ToArray();
        foreach (var (room, low) in line.Sides)
        {
            var a = rooms[room].Area;
            to = low ? MathF.Min(to, (line.AlongZ ? a.MaxX : a.MaxZ) - OwnHouse.LeastSide) : MathF.Max(to, (line.AlongZ ? a.MinX : a.MinZ) + OwnHouse.LeastSide);
        }
        foreach (var (room, low) in line.Sides)
        {
            var a = rooms[room].Area;
            rooms[room] = OwnRoom.Of(line.AlongZ ? low ? a with { MinX = to } : a with { MaxX = to } : low ? a with { MinZ = to } : a with { MaxZ = to }, rooms[room].Use);
        }
        OwnSpot Along(OwnSpot s)
        {
            var (off, along) = line.AlongZ ? (s.X, s.Z) : (s.Z, s.X);
            return MathF.Abs(off - line.At) > 0.3f || along < line.From - 0.1f || along > line.To + 0.1f ? s : line.AlongZ ? s with { X = to } : s with { Z = to };
        }
        return h with { Rooms = rooms, Door = h.Door is { } door ? Along(door) : null, Doorways = [.. h.Doorways.Select(Along)] };
    }

    /// <summary>Pulls a corner onto the walls of other rooms close by, because nobody wants a gap as wide as a hand between two rooms.</summary>
    private static Vector2 Magnet(OwnHouse h, Vector2 p, int without)
    {
        const float reach = 0.8f;
        var others = h.Rooms.Where((_, i) => i != without).Select(r => r.Area).Where(a => a.Grow(reach).Contains(p)).ToList();
        float Pull(float v, IEnumerable<float> lines) => lines.Where(l => MathF.Abs(l - v) <= reach).OrderBy(l => MathF.Abs(l - v)).Append(v).First();
        return new(Pull(p.X, others.SelectMany(a => new[] { a.MinX, a.MaxX })), Pull(p.Y, others.SelectMany(a => new[] { a.MinZ, a.MaxZ })));
    }

    /// <summary>A new room from one corner towards another, ending where other rooms begin.</summary>
    private static Core.Rect Free(OwnHouse h, Vector2 from, Vector2 to)
    {
        for (int i = 0; i <= h.Rooms.Count; i++)
        {
            var area = new Core.Rect(MathF.Min(from.X, to.X), MathF.Min(from.Y, to.Y), MathF.Max(from.X, to.X), MathF.Max(from.Y, to.Y));
            if (h.Rooms.Select(r => r.Area).Where(a => a.Overlaps(area)).Cast<Core.Rect?>().FirstOrDefault() is not { } other) return area;
            // Give up whichever side loses less.
            float x = to.X > from.X ? other.MinX : other.MaxX, z = to.Y > from.Y ? other.MinZ : other.MaxZ;
            bool canX = (to.X - from.X) * (x - from.X) >= 0, canZ = (to.Y - from.Y) * (z - from.Y) >= 0;
            if (canX && (!canZ || MathF.Abs(to.X - x) * area.Depth <= MathF.Abs(to.Y - z) * area.Width)) to.X = x; else if (canZ) to.Y = z; else break;
        }
        return default;
    }

    private static OwnHouse WithRoom(OwnHouse h, int index, OwnRoom room) => h with { Rooms = [.. h.Rooms.Select((r, i) => i == index ? room : r)] };
    private static Vector2 Snap(Vector2 p) => new(OwnHouse.Snap(p.X), OwnHouse.Snap(p.Y));
    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private void Refresh()
    {
        _layout = _house is null ? null : OwnLayout.Read(_house);
        InvalidateVisual();
        StateChanged?.Invoke();
    }

    /// <summary>Makes the paper large enough for the house and some room around it.</summary>
    private void Fit(bool always)
    {
        if (_house is not { Rooms.Count: > 0 } h) { (_middle, _reach) = (Vector2.Zero, 8); InvalidateVisual(); return; }
        Vector2 low = h.Rooms.Select(r => new Vector2(r.Area.MinX, r.Area.MinZ)).Aggregate(Vector2.Min), high = h.Rooms.Select(r => new Vector2(r.Area.MaxX, r.Area.MaxZ)).Aggregate(Vector2.Max);
        var half = (high - low) / 2 + new Vector2(3);
        float wide = Bounds.Height > 1 ? (float)(Bounds.Width / Bounds.Height) : 2, reach = MathF.Max(6, MathF.Max(half.Y, half.X / MathF.Max(1, wide)));
        // It only moves when it has to, so that nothing jumps under the mouse.
        if (always || reach > _reach + 0.01f || MathF.Abs((low + high).X / 2 - _middle.X) + half.X > _reach * wide + 1.5f || MathF.Abs((low + high).Y / 2 - _middle.Y) + half.Y > _reach + 1.5f) (_middle, _reach) = ((low + high) / 2, reach);
        InvalidateVisual();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); if (_drag is null) Fit(true); }

    // ---------------------------------------------------------------- drawing

    private double Scale => Math.Max(1, Bounds.Height / (2 * _reach));
    private Point Screen(Vector2 p) => new(Bounds.Width / 2 + (p.X - _middle.X) * Scale, Bounds.Height / 2 + (p.Y - _middle.Y) * Scale);
    private Vector2 Place(Point p) => new((float)((p.X - Bounds.Width / 2) / Scale) + _middle.X, (float)((p.Y - Bounds.Height / 2) / Scale) + _middle.Y);
    private Rect Screen(Core.Rect r) => new(Screen(new Vector2(r.MinX, r.MinZ)), Screen(new Vector2(r.MaxX, r.MaxZ)));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Paper, new Rect(Bounds.Size));
        Vector2 from = Place(default), to = Place(new(Bounds.Width, Bounds.Height));
        for (int i = (int)MathF.Floor(from.X * 2); i <= to.X * 2; i++) { double x = Screen(new Vector2(i / 2f, 0)).X; context.DrawLine(i % 10 == 0 ? Metre5 : i % 2 == 0 ? Metre : Fine, new(x, 0), new(x, Bounds.Height)); }
        for (int i = (int)MathF.Floor(from.Y * 2); i <= to.Y * 2; i++) { double y = Screen(new Vector2(0, i / 2f)).Y; context.DrawLine(i % 10 == 0 ? Metre5 : i % 2 == 0 ? Metre : Fine, new(0, y), new(Bounds.Width, y)); }
        if (_house is not { } h || _layout is not { } layout) return;

        var wrong = layout.Problems.Select(p => p.Room).ToHashSet();
        bool good = layout.Problems.Count == 0;
        for (int i = 0; i < h.Rooms.Count; i++)
        {
            bool picked = _pick == (OwnPart.Room, i), bad = wrong.Contains(i);
            context.DrawRectangle(new SolidColorBrush(bad ? Bad : FloorOf(h.Rooms[i].Use), picked ? 0.75 : 0.5), null, Screen(h.Rooms[i].Area));
        }
        // Inner walls thin, outer walls thick, as they get built.
        double thick = Math.Max(3, InteriorPlan.WallThickness * Scale), thin = Math.Max(2, InteriorPlan.PartitionThickness * Scale);
        foreach (var r in h.Rooms) context.DrawRectangle(null, new Pen(good ? Inner : new SolidColorBrush(Straw), thin), Screen(r.Area));
        foreach (var block in layout.Blocks) context.DrawRectangle(null, new Pen(Outer, thick), Screen(block.Area).Deflate(thick / 2));
        if (good)
        {
            if (_drag is null) DrawInside(context);
            for (int i = 0; i < layout.Doorways.Count; i++)
            {
                var d = layout.Doorways[i];
                DrawGap(context, d.At, d.Wall.AlongZ, InteriorPlan.DoorwayWidth, thick * 2 + 2, _pick == (OwnPart.Doorway, i) ? DoorInk : Way);
            }
            DrawGap(context, layout.Door - layout.DoorOut * 0.1f, layout.DoorOut.X != 0, 1, thick + 4, DoorInk);
            var tip = Screen(layout.Door - layout.DoorOut * 0.3f);
            var tail = Screen(layout.Door + layout.DoorOut * 0.9f);
            var pen = new Pen(DoorInk, _pick.Part == OwnPart.Door ? 3.5 : 2, lineCap: PenLineCap.Round);
            context.DrawLine(pen, tail, tip);
            foreach (int side in (int[])[1, -1]) context.DrawLine(pen, tip, Screen(layout.Door + layout.DoorOut * 0.05f + new Vector2(layout.DoorOut.Y, layout.DoorOut.X) * 0.25f * side));
        }
        for (int i = 0; i < h.Rooms.Count; i++)
        {
            var r = h.Rooms[i];
            var area = Screen(r.Area);
            if (_pick == (OwnPart.Room, i)) context.DrawRectangle(null, new Pen(new SolidColorBrush(good ? Good : Straw), 2.5), area);
            var name = Text(char.ToUpperInvariant(InteriorReading.Name(r.Use)[0]) + InteriorReading.Name(r.Use)[1..], 13, Label, area.Width - 8);
            var size = Text(string.Create(CultureInfo.CurrentCulture, $"{r.Width:0.##} × {r.Depth:0.##} m"), 11, Faint, area.Width - 8);
            // Above the middle, where the hearth goes.
            double top = area.Y + Math.Min(area.Height * 0.12 + 4, 26);
            context.DrawText(name, new(area.Center.X - name.Width / 2, top));
            if (area.Height > 46) context.DrawText(size, new(area.Center.X - size.Width / 2, top + name.Height));
        }
        if (_adding && _over && WallNear(_mouse) is { } wall) DrawGap(context, wall.Spot(wall.Closest(_mouse)), wall.AlongZ, InteriorPlan.DoorwayWidth, thick * 2 + 2, new SolidColorBrush(Good));
        if (h.Rooms.Count == 0) { var hint = Text("Drag here to draw a room", 15, Label, Bounds.Width); context.DrawText(hint, new((Bounds.Width - hint.Width) / 2, Bounds.Height / 2 - 10)); }
    }

    /// <summary>Hearth and stair, where the builder found a place for them.</summary>
    private void DrawInside(DrawingContext context)
    {
        if (_built is not { Own: { } own, Hall: var hall } plan || own.Layout.House.Rooms.Count != _house!.Rooms.Count || !own.Layout.House.Rooms.SequenceEqual(_house.Rooms)) return;
        var toHall = new Pose(plan.HallTurn, plan.Shift);
        Core.Rect Drawn(Core.Rect r)
        {
            Vector2 p = own.Layout.ToBuilding.Back(toHall.At(new Vector2(r.MinX, r.MinZ))), q = own.Layout.ToBuilding.Back(toHall.At(new Vector2(r.MaxX, r.MaxZ)));
            return Pose.Around(p, q);
        }
        if (hall.Style.OpenFire || hall.ChimneyX is not null) context.DrawEllipse(Fire, new Pen(Way, 2), Screen(Drawn(Core.Rect.Around(new(hall.ChimneyX ?? 0, 0), new(0.35f)))));
        if (own.Stair is not { } stair || hall.Storeys < 2) return;
        const int steps = 9;
        for (int i = 0; i < steps; i++)
        {
            float x = stair.X + stair.Run * i / steps, back = -hall.Depth / 2 + InteriorPlan.WallThickness;
            context.DrawRectangle(Step, new Pen(Way, 1), Screen(Drawn(new(x, back, x + stair.Run / steps, back + 0.85f))));
        }
    }

    private void DrawGap(DrawingContext context, Vector2 at, bool alongZ, float wide, double thick, IBrush brush)
    {
        var middle = Screen(at);
        double w = wide * Scale;
        var size = alongZ ? new Size(thick, w) : new Size(w, thick);
        context.DrawRectangle(brush, null, new Rect(new Point(middle.X - size.Width / 2, middle.Y - size.Height / 2), size), 2, 2);
    }

    private static Color FloorOf(RoomUse use) => use switch
    {
        RoomUse.Living or RoomUse.Hall or RoomUse.Taproom => Color.Parse("#8A6A3E"), RoomUse.Kitchen => Color.Parse("#94543C"), RoomUse.Chamber => Color.Parse("#4B6488"),
        RoomUse.Entrance or RoomUse.Landing => Color.Parse("#6C7378"), _ => Color.Parse("#5B7048"),
    };

    private static SolidColorBrush Brush(string color) => new(Color.Parse(color));
    private static FormattedText Text(string text, double size, IBrush brush, double most) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush) { MaxTextWidth = Math.Max(20, most), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
}
