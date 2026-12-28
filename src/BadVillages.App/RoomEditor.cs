using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BadVillages.Core;
using Rect = Avalonia.Rect;
using Area = BadVillages.Core.Rect;

namespace BadVillages.App;

public enum RoomPart { None, Room, Piece, Wall, Doorway, Passage, Stair }

/// <param name="Index">Of the room in the plan, of a piece or wall in the design, or of a wing.</param>
/// <param name="Doorway">Which one of the wall.</param>
public readonly record struct RoomPick(RoomPart Part, int Index = 0, int Doorway = 0);

/// <summary>One storey of a building from above. Everything in it can be picked and dragged; the front of the house is at the bottom.</summary>
public sealed class RoomEditor : Control
{
    private const double Grab = 7;
    private static readonly Color Ink = Color.Parse("#F0C15A"), Trouble = Color.Parse("#F0705A");
    private static readonly IBrush Paper = Brush("#191D21"), Stone = Brush("#4C545B"), Inner = Brush("#E4DDCB"), Glass = Brush("#8FC3DD"), Way = Brush("#C2AE86"), Label = Brush("#C8CDD1"), Dark = Brush("#A0191D21"), Fire = Brush("#E8803A"), Hearth = Brush("#7C6E63"), Step = Brush("#9C7F58");
    private static readonly Pen Plank = new(Brush("#22000000")), Edge = new(Brush("#66000000"));

    private InteriorReading? _reading;
    private int _storey;
    private RoomPick _pick;
    private (InteriorReading Before, Vector2 From, Vector2 Start)? _drag;
    private Core.Image? _atlas;
    private readonly Dictionary<string, WriteableBitmap> _pictures = [];

    public RoomEditor()
    {
        (Focusable, ClipToBounds) = (true, true);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
    }

    /// <summary>Somebody changed the rooms. Only raised when the button is let go.</summary>
    public event Action<InteriorDesign>? Changed;
    /// <summary>Something else is picked, or the reading is another one.</summary>
    public event Action? Refreshed;

    public InteriorReading? Reading => _reading;
    public RoomPick Picked => _pick;
    public int Storey { get => _storey; set { if (_storey == value) return; Cancel(); (_storey, _pick) = (value, default); Refresh(); } }

    /// <summary>The room that is picked, or the one around what is picked.</summary>
    public Room? Room => _reading is not { } r ? null : _pick.Part switch
    {
        RoomPart.Room => r.Plan.Rooms[_pick.Index],
        RoomPart.Piece when r.Pieces[_pick.Index] is { } f => r.Plan.Rooms.FirstOrDefault(x => x.Storey == f.Storey && x.Area.Grow(0.01f).Contains(f.At)),
        _ => null,
    } ?? r.Plan.Rooms.Where(x => x.Storey == _storey).MaxBy(x => x.Area.Width * x.Area.Depth);

    public void Show(InteriorReading? reading, Core.Image? atlas)
    {
        if (atlas != _atlas) { _pictures.Clear(); _atlas = atlas; }
        if (_drag is not null && reading?.Plan.Building == _reading?.Plan.Building) return;
        _drag = null;
        if (reading?.Plan.Building.Name != _reading?.Plan.Building.Name) _pick = default;
        _reading = reading;
        if (reading is null || _storey >= reading.Plan.Hall.Storeys) _storey = 0;
        Refresh();
    }

    /// <summary>Applies a change made with a button or a key, and picks something in the result.</summary>
    public void Do(Func<InteriorReading, InteriorDesign?> change, Func<InteriorReading, RoomPick>? pick = null)
    {
        if (_reading is not { } r || _drag is not null || change(r) is not { } design || design == r.Design) return;
        _reading = r.With(design);
        if (pick is not null) _pick = pick(_reading);
        Refresh();
        Changed?.Invoke(design);
    }

    /// <summary>Whether the picked wall belongs to the plan of a house that somebody designed, where Edit village changes it.</summary>
    public bool Fixed => _reading is { Plan.Building.Own: not null } && _storey == 0 && _pick.Part is RoomPart.Wall or RoomPart.Doorway;

    public void Pick(RoomPick pick) { _pick = pick; Refresh(); }

    public void Delete() => Do(r => Fixed ? null : _pick.Part switch
    {
        RoomPart.Piece => r.DeletePiece(_pick.Index), RoomPart.Wall => r.DeleteWall(_pick.Index), RoomPart.Doorway => r.DeleteDoorway(_pick.Index, _pick.Doorway), _ => null,
    }, _ => _pick.Part == RoomPart.Doorway ? new(RoomPart.Wall, _pick.Index) : default);

    public void Turn() => Do(r => _pick.Part switch { RoomPart.Piece => r.TurnPiece(_pick.Index), RoomPart.Stair => r.TurnStair(), _ => null });

    public void Copy()
    {
        if (_pick.Part == RoomPart.Piece && _reading?.Pieces[_pick.Index] is { } f && Room is { } room) Do(r => r.AddPiece(room, f.Model), r => new(RoomPart.Piece, r.Pieces.Count - 1));
    }

    /// <summary>A piece seen from above in the colours of the village.</summary>
    public IImage? Picture(string furniture)
    {
        if (_atlas is null) return null;
        if (!_pictures.TryGetValue(furniture, out var picture)) _pictures[furniture] = picture = MainWindow.ToBitmap(TopView.Paint(furniture, _atlas), Avalonia.Platform.AlphaFormat.Unpremul);
        return picture;
    }

    // ---------------------------------------------------------------- mouse and keys

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _reading is not { } r) return;
        Focus();
        e.Handled = true;
        var at = Place(e.GetPosition(this));
        _pick = Hit(at);
        Vector2? start = _pick.Part switch
        {
            RoomPart.Piece => r.Pieces[_pick.Index]!.At,
            RoomPart.Wall => new(r.Walls[_pick.Index]!.At),
            RoomPart.Doorway => new(r.Walls[_pick.Index]!.Doorways[_pick.Doorway]),
            RoomPart.Passage => new(r.Plan.Passages.First(p => p.Wing == _pick.Index).At),
            RoomPart.Stair => new(r.Plan.Stair!.Area.MinX),
            _ => null,
        };
        if (Fixed) start = null;
        if (start is { } s) { _drag = (r, at, s); e.Pointer.Capture(this); }
        Refresh();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = Place(e.GetPosition(this));
        if (_drag is not { } d)
        {
            var under = _reading is null ? default : Hit(at);
            Cursor = new Cursor(under.Part switch
            {
                RoomPart.Piece => StandardCursorType.SizeAll,
                RoomPart.Wall => Upright(under.Index) ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth,
                RoomPart.Doorway => Upright(under.Index) ? StandardCursorType.SizeNorthSouth : StandardCursorType.SizeWestEast,
                RoomPart.Passage => _reading!.Plan.Hall.Wings[under.Index].AtEnd ? StandardCursorType.SizeNorthSouth : StandardCursorType.SizeWestEast,
                RoomPart.Stair => StandardCursorType.SizeWestEast,
                _ => StandardCursorType.Arrow,
            });
            return;
        }
        // A click that shakes a little is no move.
        if (ReferenceEquals(_reading, d.Before) && Vector2.Distance(at, d.From) * Scale < 4) return;
        var to = d.Start + at - d.From;
        var next = _pick.Part switch
        {
            RoomPart.Piece => d.Before.MovePiece(_pick.Index, to),
            RoomPart.Wall => d.Before.MoveWall(_pick.Index, Upright(_pick.Index) ? to.X : to.Y),
            RoomPart.Doorway => d.Before.MoveDoorway(_pick.Index, _pick.Doorway, Upright(_pick.Index) ? to.Y : to.X),
            RoomPart.Passage => d.Before.MovePassage(_pick.Index, d.Before.Plan.Hall.Wings[_pick.Index].AtEnd ? to.Y : to.X),
            _ => d.Before.MoveStair(to.X),
        };
        if (next == _reading!.Design) return;
        _reading = d.Before.With(next);
        Refresh();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag is not { } d) return;
        _drag = null;
        e.Pointer.Capture(null);
        if (_reading!.Design != d.Before.Design) Changed?.Invoke(_reading.Design);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Cancel();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_reading is null || e.KeyModifiers != KeyModifiers.None) return;
        e.Handled = true;
        var by = e.Key switch { Key.Left => new Vector2(-1, 0), Key.Right => new(1, 0), Key.Up => new(0, -1), Key.Down => new(0, 1), _ => Vector2.Zero } * 0.05f;
        if (by != Vector2.Zero && _pick.Part == RoomPart.Piece) Do(r => r.MovePiece(_pick.Index, r.Pieces[_pick.Index]!.At + by, false));
        else if (e.Key == Key.Escape && _drag is not null) Cancel();
        else if (e.Key == Key.Escape) Pick(default);
        else if (e.Key is Key.Delete or Key.Back) Delete();
        else if (e.Key == Key.R) Turn();
        else if (e.Key == Key.C) Copy();
        else e.Handled = false;
    }

    private void Cancel()
    {
        if (_drag is not { } d) return;
        (_reading, _drag) = (d.Before, null);
        Refresh();
    }

    private bool Upright(int wall) => _reading!.Walls[wall]!.AlongZ;

    /// <summary>What is under the mouse. Furniture lies on top, then come openings, walls and the floor.</summary>
    private RoomPick Hit(Vector2 at)
    {
        var r = _reading!;
        float near = (float)(Grab / Scale);
        var pieces = Enumerable.Range(0, r.Pieces.Count).Where(i => r.Pieces[i] is { } f && f.Storey == _storey && f.Area.Contains(at)).ToList();
        // Of things that overlap, the picked one stays picked, and else the smaller one can be reached.
        if (pieces.Count > 0) return new(RoomPart.Piece, _pick.Part == RoomPart.Piece && pieces.Contains(_pick.Index) ? _pick.Index : pieces.MinBy(i => r.Pieces[i]!.Area.Width * r.Pieces[i]!.Area.Depth));
        const float half = InteriorPlan.DoorwayWidth / 2;
        var walls = Enumerable.Range(0, r.Walls.Count).Where(i => r.Walls[i] is { } w && w.Storey == _storey && InteriorReading.Body(w).Grow(MathF.Max(0, near - 0.06f)).Contains(at)).ToList();
        foreach (int i in walls)
            for (int k = 0; k < r.Walls[i]!.Doorways.Count; k++)
                if (MathF.Abs((r.Walls[i]!.AlongZ ? at.Y : at.X) - r.Walls[i]!.Doorways[k]) < half) return new(RoomPart.Doorway, i, k);
        if (_storey == 0)
            foreach (var (wing, way) in Passages(r)) if (way.Grow(MathF.Max(0, near - 0.1f)).Contains(at)) return new(RoomPart.Passage, wing);
        if (walls.Count > 0) return new(RoomPart.Wall, walls[0]);
        if (_storey == 0 && r.Plan.Stair?.Area.Contains(at) == true) return new(RoomPart.Stair);
        int room = r.Plan.Rooms.FindIndex(x => x.Storey == _storey && x.Area.Contains(at));
        return room < 0 ? default : new(RoomPart.Room, room);
    }

    private static IEnumerable<(int Wing, Area Way)> Passages(InteriorReading r)
    {
        // Doorways lists them after those in the inner walls, in the same order.
        var ways = r.Plan.Doorways().Skip(r.Plan.Partitions.Sum(p => p.Doorways.Count)).ToList();
        return r.Plan.Passages.Select((p, i) => (p.Wing, ways[i].Area));
    }

    private void Refresh()
    {
        // Undo can take away what was picked.
        if (_reading is not { } r || _pick.Part switch
        {
            RoomPart.Room => _pick.Index >= r.Plan.Rooms.Count || r.Plan.Rooms[_pick.Index].Storey != _storey,
            RoomPart.Piece => _pick.Index >= r.Pieces.Count || r.Pieces[_pick.Index]?.Storey != _storey,
            RoomPart.Wall => _pick.Index >= r.Walls.Count || r.Walls[_pick.Index]?.Storey != _storey,
            RoomPart.Doorway => _pick.Index >= r.Walls.Count || r.Walls[_pick.Index] is not { } w || w.Storey != _storey || _pick.Doorway >= w.Doorways.Count,
            RoomPart.Passage => _pick.Index >= r.Plan.Passages.Count,
            RoomPart.Stair => r.Plan.Stair is null,
            _ => false,
        }) _pick = default;
        InvalidateVisual();
        Refreshed?.Invoke();
    }

    // ---------------------------------------------------------------- drawing

    private static SolidColorBrush Brush(string color) => new(Color.Parse(color));

    /// <summary>The outer walls of a storey, wings and tower included.</summary>
    private IEnumerable<Area> Outer()
    {
        var plan = _reading!.Plan;
        var h = plan.Hall;
        yield return Area.Around(Vector2.Zero, new Vector2(h.Width, h.Depth) / 2 + new Vector2(h.Jetty * _storey));
        if (_storey > 0) yield break;
        foreach (var wing in h.Wings) yield return wing.Area(h);
        if (plan.Building.Kind == BuildingKind.Chapel) yield return new Area(h.Width / 2, -plan.Building.TowerWidth / 2, h.Width / 2 + plan.Building.TowerWidth, plan.Building.TowerWidth / 2);
    }

    private Area Paged
    {
        get
        {
            var all = Outer().ToList();
            return new Area(all.Min(a => a.MinX), all.Min(a => a.MinZ), all.Max(a => a.MaxX), all.Max(a => a.MaxZ));
        }
    }

    private double Scale => _reading is null ? 1 : Paged is var p ? Math.Clamp(Math.Min((Bounds.Width - 32) / p.Width, (Bounds.Height - 56) / p.Depth), 5, 110) : 1;
    private Point Screen(float x, float z) => Paged.Center is var c ? new(Bounds.Width / 2 + (x - c.X) * Scale, Bounds.Height / 2 + (z - c.Y) * Scale) : default;
    private Vector2 Place(Point p) => _reading is null ? default : Paged.Center + new Vector2((float)((p.X - Bounds.Width / 2) / Scale), (float)((p.Y - Bounds.Height / 2) / Scale));
    private Rect Screen(Area a) => new(Screen(a.MinX, a.MinZ), Screen(a.MaxX, a.MaxZ));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Paper, new Rect(Bounds.Size));
        if (_reading is not { } r || Bounds.Width < 40 || Bounds.Height < 60) return;
        var plan = r.Plan;
        var hall = plan.Hall;
        double scale = Scale;
        var troubled = r.Problems.Where(p => p.Piece >= 0).Select(p => p.Piece).ToHashSet();
        var badWalls = r.Problems.Where(p => p.Wall >= 0).Select(p => p.Wall).ToHashSet();

        if (hall.Round)
        {
            context.DrawEllipse(Stone, null, Screen(0, 0), hall.Width / 2 * scale, hall.Width / 2 * scale);
            double inner = (hall.Width / 2 - InteriorPlan.WallThickness) * scale;
            context.DrawEllipse(FloorOf(RoomUse.Living), null, Screen(0, 0), inner, inner);
        }
        else foreach (var a in Outer()) context.FillRectangle(Stone, Screen(a));
        for (int i = 0; i < plan.Rooms.Count; i++)
        {
            var room = plan.Rooms[i];
            if (room.Storey != _storey) continue;
            var area = Screen(room.Area);
            context.FillRectangle(FloorOf(room.Use), area);
            if (!plan.Hall.Round && room.Use is not (RoomUse.Barn or RoomUse.Forge)) for (double y = area.Top + 0.25 * scale; y < area.Bottom; y += 0.25 * scale) context.DrawLine(Plank, new(area.Left, y), new(area.Right, y));
        }
        foreach (var (storey, way) in plan.Doorways()) if (storey == _storey) context.FillRectangle(Way, Screen(way));
        foreach (var (storey, area, door) in InteriorReading.Openings(plan.Building))
            if (storey == _storey) context.FillRectangle(door ? Way : Glass, Screen(area).Deflate(area.Width > area.Depth ? new Thickness(0, door ? 0 : 0.06 * scale) : new Thickness(door ? 0 : 0.06 * scale, 0)));
        if (plan.Building.Kind == BuildingKind.Chapel) context.FillRectangle(Way, Screen(new Area(plan.Door.X + 0.38f, -0.65f, plan.Door.X + 0.61f, 0.65f)));
        for (int i = 0; i < r.Walls.Count; i++)
        {
            if (r.Walls[i] is not { } w || w.Storey != _storey) continue;
            float from = w.From;
            var brush = badWalls.Contains(i) ? new SolidColorBrush(Trouble) : Inner;
            foreach (float d in w.Doorways.Order().Append(w.To + InteriorPlan.DoorwayWidth / 2))
            {
                float to = d - InteriorPlan.DoorwayWidth / 2;
                if (to > from) context.FillRectangle(brush, Screen(InteriorReading.Body(w with { From = from, To = to })));
                from = MathF.Max(from, d + InteriorPlan.DoorwayWidth / 2);
            }
        }
        if (plan.Hearth is { } hearth)
        {
            var area = _storey == 0 ? hearth.Area : Area.Around(new Vector2(hearth.ChimneyX, 0), new Vector2(0.36f));
            if (_storey == 0 || hall.ChimneyX is not null) context.DrawRectangle(Hearth, Edge, Screen(area), 2, 2);
            if (_storey == 0)
            {
                bool open = hall.ChimneyX is null;
                var fire = Screen(open ? area.Center.X : hearth.Mouth > 0 ? area.MaxX - 0.25f : area.MinX + 0.25f, 0);
                context.DrawEllipse(Fire, null, fire, (open ? area.Width * 0.36 : 0.15) * scale, 0.22 * scale);
            }
        }
        foreach (var stair in plan.Flights.Where(s => s.From == _storey || s.From == _storey - 1)) Stairs(stair);
        for (int i = 0; i < r.Pieces.Count; i++) if (r.Pieces[i] is { } f && f.Storey == _storey && !(_pick.Part == RoomPart.Piece && _pick.Index == i)) Piece(i, f);
        if (_pick.Part == RoomPart.Piece && r.Pieces[_pick.Index] is { } picked) Piece(_pick.Index, picked);

        // Names last, and only where there is floor for them.
        foreach (var room in plan.Rooms.Where(x => x.Storey == _storey))
        {
            var name = Text(InteriorReading.Name(room.Use));
            var area = Screen(room.Area);
            if (name.Width + 8 > area.Width) continue;
            var at = new Point(area.Center.X - name.Width / 2, area.Center.Y - name.Height / 2);
            context.DrawRectangle(Dark, null, new Rect(at.X - 4, at.Y - 1, name.Width + 8, name.Height + 2), 4, 4);
            context.DrawText(name, at);
        }
        Selected();
        var front = Text(plan.Building.Kind == BuildingKind.Chapel ? "Door this way →" : plan.Building.Own is not null ? "" : "Front of the building ↓");
        context.DrawText(front, new(Bounds.Width - front.Width - 8, Bounds.Height - front.Height - 5));
        var size = Text(Describe());
        context.DrawText(size, new(8, 5));

        void Piece(int i, Furnishing f)
        {
            var half = Furniture.Get(f.Model).Half;
            using (context.PushTransform(Matrix.CreateRotation(-f.Yaw) * Matrix.CreateTranslation(Screen(f.At.X, f.At.Y))))
            {
                var area = new Rect(-half.X * scale, -half.Y * scale, half.X * 2 * scale, half.Y * 2 * scale);
                if (Picture(f.Model) is { } picture) context.DrawImage(picture, area); else context.FillRectangle(Step, area);
                context.DrawRectangle(null, Edge, area, 1, 1);
            }
            if (troubled.Contains(i)) context.DrawRectangle(new SolidColorBrush(Trouble, 0.3), new Pen(new SolidColorBrush(Trouble), 1.5), Screen(f.Area));
        }

        void Stairs(Stair s)
        {
            var area = Screen(_storey == s.From ? s.Area : s.Hole);
            context.DrawRectangle(_storey == s.From ? Step : Dark, Edge, area);
            for (int i = 1; i < 11; i++) context.DrawLine(Edge, new(area.Left + area.Width * i / 11, area.Top), new(area.Left + area.Width * i / 11, area.Bottom));
            // An arrow towards the top.
            var pen = new Pen(Brushes.White, 1.5);
            double y = area.Center.Y, tip = s.Up > 0 ? area.Right - 6 : area.Left + 6, tail = s.Up > 0 ? area.Left + 6 : area.Right - 6, back = tip - s.Up * 6;
            context.DrawLine(pen, new(tail, y), new(tip, y)); context.DrawLine(pen, new(back, y - 5), new(tip, y)); context.DrawLine(pen, new(back, y + 5), new(tip, y));
        }

        void Selected()
        {
            Area? area = _pick.Part switch
            {
                RoomPart.Room => plan.Rooms[_pick.Index].Area,
                RoomPart.Piece => r.Pieces[_pick.Index]!.Area,
                RoomPart.Wall => InteriorReading.Body(r.Walls[_pick.Index]!),
                RoomPart.Doorway => r.Walls[_pick.Index] is var w && w!.Doorways[_pick.Doorway] is var d ? InteriorReading.Body(w with { From = d - InteriorPlan.DoorwayWidth / 2, To = d + InteriorPlan.DoorwayWidth / 2 }) : null,
                RoomPart.Passage => Passages(r).First(p => p.Wing == _pick.Index).Way,
                RoomPart.Stair => _storey == 0 ? plan.Stair!.Area : null,
                _ => null,
            };
            if (area is { } a) context.DrawRectangle(null, new Pen(new SolidColorBrush(Ink), 2), Screen(a).Inflate(_pick.Part == RoomPart.Room ? -1 : 2), 2, 2);
        }

        string Describe()
        {
            if (_pick.Part == RoomPart.Room) return Metres($"{plan.Rooms[_pick.Index].Area.Width:0.0} × {plan.Rooms[_pick.Index].Area.Depth:0.0} m");
            if (_pick.Part != RoomPart.Wall) return "";
            var wall = r.Walls[_pick.Index]!;
            var body = InteriorReading.Body(wall);
            var rooms = plan.Rooms.Where(x => x.Storey == wall.Storey).Select(x => x.Area).ToList();
            if (wall.AlongZ) return Metres($"{rooms.FirstOrDefault(x => Same(x.MaxX, body.MinX)).Width:0.0} m to its left, {rooms.FirstOrDefault(x => Same(x.MinX, body.MaxX)).Width:0.0} m to its right");
            return Metres($"{rooms.FirstOrDefault(x => Same(x.MaxZ, body.MinZ)).Depth:0.0} m behind it, {rooms.FirstOrDefault(x => Same(x.MinZ, body.MaxZ)).Depth:0.0} m in front");
        }
        static bool Same(float a, float b) => MathF.Abs(a - b) < 0.01f;
        static string Metres(FormattableString text) => text.ToString(CultureInfo.CurrentCulture);
        static FormattedText Text(string text) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 12, Label);
    }

    private static readonly IBrush Boards = Brush("#A58F6C"), Soil = Brush("#8C7A5C"), Flags = Brush("#858B8C");
    private static IBrush FloorOf(RoomUse use) => use switch { RoomUse.Barn or RoomUse.Forge => Soil, RoomUse.Nave or RoomUse.Entrance => Flags, _ => Boards };
}
