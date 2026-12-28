using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BadVillages.Core;

namespace BadVillages.App;

/// <summary>Everything beside the floor plan: which building, what is picked, furniture to add, and what is wrong.</summary>
public sealed class RoomPanel : StackPanel
{
    private static readonly RoomUse[] Uses = [RoomUse.Living, RoomUse.Chamber, RoomUse.Kitchen, RoomUse.Pantry, RoomUse.Store, RoomUse.Taproom, RoomUse.Hall, RoomUse.Landing, RoomUse.Barn, RoomUse.Forge, RoomUse.Mill, RoomUse.Nave, RoomUse.Barracks, RoomUse.Armoury];
    private static readonly (string Name, string[] Pieces)[] Shelves =
    [
        ("Home", ["Bed", "Cradle", "Table", "TableSet", "Bench", "Stool", "Chest", "Cupboard", "Shelf", "SpinningWheel"]),
        ("Home, in some styles", ["Futon", "PlankBed", "RopeBed", "FurBed", "QuiltBed", "BoxBed", "CanopyBed", "FloorTable", "TrayTable", "ChairTable", "FoodMat", "Cushion", "CarvedStool", "RockingChair", "Settle", "CushionBench", "DrawerChest", "PaintedCupboard", "PaintedChest", "Washstand", "Loom", "Quern", "FoldingScreen", "Piano"]),
        ("Stores", ["Barrel", "Sacks", "Crate", "Bucket", "GrainBin", "Nets", "Ladder", "Jars", "Baskets"]),
        ("Work", ["Workbench", "Anvil", "Bellows", "SmithRack", "Trough", "Grindstone", "Millworks", "ToolRack"]),
        ("Tavern, chapel and barn", ["Bar", "Altar", "Pew", "Font", "CandleStand", "Offerings", "Mat", "HayPile", "Manger"]),
        ("Castle", ["LongTable", "HighSeat", "WallFire", "WeaponRack"]),
    ];

    private readonly ComboBox _building = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ListBox _storeys = new() { Classes = { "segments" }, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _state = new() { Classes = { "muted" }, TextWrapping = TextWrapping.Wrap }, _picked = new() { FontWeight = FontWeight.SemiBold }, _problems = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _use = new() { ItemsSource = Uses.Select(u => Capital(InteriorReading.Name(u))).ToList(), MinWidth = 130 };
    private readonly Button _across = new() { Content = "Wall front to back" }, _along = new() { Content = "Wall side to side" }, _furnish = new() { Content = "Furnish" }, _empty = new() { Content = "Empty" },
        _doorway = new() { Content = "Add doorway" }, _turn = new() { Content = "Turn" }, _copy = new() { Content = "Copy" }, _delete = new() { Content = "Delete" }, _automatic = new() { Content = "Back to automatic" };
    private readonly TextBlock _planned = new() { Classes = { "muted" }, TextWrapping = TextWrapping.Wrap, Text = "You designed this house. To change its walls, doorways and what its rooms are for, press Edit village and double-click it." };
    private readonly StackPanel _room = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly List<(string Model, Avalonia.Controls.Image Picture)> _tiles = [];
    private readonly StackPanel _body = new() { Spacing = 8 };
    private RoomEditor? _editor;
    private object? _painted;
    private ulong _roll;
    private bool _updating;

    /// <summary>Somebody wants to see the rooms of another building.</summary>
    public event Action<string>? BuildingPicked;
    public event Action<int>? StoreyPicked;
    /// <summary>The rooms of this building should plan themselves again.</summary>
    public event Action? Dropped;

    public RoomPanel()
    {
        Spacing = 8;
        AutomationProperties.SetName(_building, "Building");
        AutomationProperties.SetName(_use, "What the room is for");
        ToolTip.SetTip(_across, "Cuts the room in two, with a doorway. Drag the wall to where you want it");
        ToolTip.SetTip(_along, "Cuts the room in two, with a doorway. Drag the wall to where you want it");
        ToolTip.SetTip(_furnish, "Fills the room with what it is for, in place of what stands there. Again for another try");
        ToolTip.SetTip(_empty, "Takes everything out of the room");
        ToolTip.SetTip(_turn, "R. A quarter turn");
        ToolTip.SetTip(_copy, "C");
        ToolTip.SetTip(_delete, "Del");
        ToolTip.SetTip(_automatic, "Forgets the rooms made by hand here, and lets the building change with the village again. Undo brings them back");
        Children.Add(new TextBlock { Classes = { "group" }, Text = "Rooms of", Margin = new Thickness(0, 14, 0, 0) });
        Children.Add(_building);
        Children.Add(_state);
        Children.Add(_body);
        _room.Children.Add(_use);
        _body.Children.Add(_storeys);
        _body.Children.Add(_automatic);
        _body.Children.Add(_problems);
        _body.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#303840")), Margin = new Thickness(0, 4) });
        _body.Children.Add(_picked);
        _body.Children.Add(_room);
        _body.Children.Add(_planned);
        _body.Children.Add(new WrapPanel { ItemSpacing = 6, LineSpacing = 6, Children = { _across, _along, _furnish, _empty, _doorway, _turn, _copy, _delete } });
        foreach (var (name, pieces) in Shelves)
        {
            _body.Children.Add(new TextBlock { Classes = { "group" }, Text = name, Margin = new Thickness(0, 8, 0, 0) });
            var shelf = new WrapPanel();
            foreach (var model in pieces)
            {
                var picture = new Avalonia.Controls.Image { Width = 52, Height = 40, Stretch = Stretch.Uniform };
                string label = Capital(Furniture.Label(model));
                var button = new Button
                {
                    Classes = { "tile" }, Width = 92, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(2, 5, 2, 3),
                    Content = new StackPanel { Spacing = 2, Children = { picture, new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = new TextBlock { Text = label.Replace(" and ", " & "), FontSize = 11.5 } } } },
                };
                AutomationProperties.SetName(button, "Add " + label);
                ToolTip.SetTip(button, $"Adds a {Furniture.Label(model)} to the picked room");
                button.Click += (_, _) => Then(e => e.Do(r => e.Room is { } room ? r.AddPiece(room, model) : null, r => new(RoomPart.Piece, r.Pieces.Count - 1)));
                shelf.Children.Add(button);
                _tiles.Add((model, picture));
            }
            _body.Children.Add(shelf);
        }

        _building.SelectionChanged += (_, _) => { if (!_updating && _building.SelectedItem is string name) BuildingPicked?.Invoke(name); };
        _storeys.SelectionChanged += (_, _) => { if (!_updating && _storeys.SelectedIndex >= 0) StoreyPicked?.Invoke(_storeys.SelectedIndex); };
        _use.SelectionChanged += (_, _) => { if (!_updating && _use.SelectedIndex >= 0) Then(e => e.Do(r => e.Picked.Part == RoomPart.Room ? r.SetUse(r.Plan.Rooms[e.Picked.Index], Uses[_use.SelectedIndex]) : null)); };
        _across.Click += (_, _) => Cut(true);
        _along.Click += (_, _) => Cut(false);
        _furnish.Click += (_, _) => Then(e => e.Do(r => e.Room is { } room ? r.Furnish(room, ++_roll) : null));
        _empty.Click += (_, _) => Then(e => e.Do(r => e.Room is { } room ? r.Empty(room) : null));
        _doorway.Click += (_, _) => Then(e => e.Do(r => e.Picked.Part == RoomPart.Wall ? r.AddDoorway(e.Picked.Index) : null, r => new(RoomPart.Doorway, e.Picked.Index, r.Walls[e.Picked.Index]!.Doorways.Count - 1)));
        _turn.Click += (_, _) => Then(e => e.Turn());
        _copy.Click += (_, _) => Then(e => e.Copy());
        _delete.Click += (_, _) => Then(e => e.Delete());
        _automatic.Click += (_, _) => Dropped?.Invoke();
    }

    public void Bind(RoomEditor editor)
    {
        _editor = editor;
        editor.Refreshed += ShowPicked;
        ShowPicked();
    }

    /// <param name="buildings">Those with rooms.</param>
    /// <param name="shown">The one in the floor plan, or null.</param>
    /// <param name="byHand">Whether the recipe has its rooms.</param>
    public void Show(IReadOnlyList<string> buildings, string? shown, bool byHand)
    {
        _updating = true;
        if (_building.ItemsSource is not List<string> old || !old.SequenceEqual(buildings)) _building.ItemsSource = buildings.ToList();
        _building.SelectedIndex = shown is null ? -1 : buildings.ToList().IndexOf(shown);
        _updating = false;
        _body.IsVisible = shown is not null;
        _automatic.IsVisible = byHand;
        _state.Text = shown is null ? "Pick a building. Windmills have no rooms." : byHand ? $"Made by hand. Every {shown} in the village has these rooms, and keeps its shape when you shuffle."
            : "Planned by itself. Change anything, and this building and its rooms are yours: they stay when you shuffle the village.";
        ShowPicked();
    }

    /// <summary>Runs something on the floor plan and gives it the keyboard, so keys work right after a click here.</summary>
    private void Then(Action<RoomEditor> action)
    {
        if (_editor is null) return;
        action(_editor);
        _editor.Focus();
    }

    private void Cut(bool alongZ) => Then(e => e.Do(r => e.Room is { } room ? r.AddWall(room, alongZ) : null, r => new(RoomPart.Wall, r.Walls.Count - 1)));

    private void ShowPicked()
    {
        if (_editor?.Reading is not { } r) return;
        _updating = true;
        if (_editor.Picture("Bed") is { } bed && bed != _painted)
        {
            _painted = bed;
            foreach (var (model, picture) in _tiles) picture.Source = _editor.Picture(model);
        }
        _storeys.IsVisible = r.Plan.Hall.Storeys > 1;
        if (r.Plan.Hall.Storeys > 1 && _storeys.ItemCount != r.Plan.Hall.Storeys) _storeys.ItemsSource = r.Plan.Hall.Storeys <= 2 ? StoreyNames : TowerStoreyNames[..r.Plan.Hall.Storeys];
        _storeys.SelectedIndex = _editor.Storey;
        var pick = _editor.Picked;
        var room = pick.Part is RoomPart.Room ? r.Plan.Rooms[pick.Index] : null;
        _picked.Text = pick.Part switch
        {
            RoomPart.Room => Capital(InteriorReading.Name(room!.Use)), RoomPart.Piece => Capital(Furniture.Label(r.Design.Furniture[pick.Index].Model)), RoomPart.Wall => "Inner wall", RoomPart.Doorway => "Doorway",
            RoomPart.Passage => "Doorway into the wing", RoomPart.Stair => "Stair", _ => "Nothing picked",
        };
        bool entrance = room?.Use == RoomUse.Entrance;
        _room.IsVisible = room is not null && !entrance;
        _use.SelectedIndex = room is null ? -1 : Array.IndexOf(Uses, room.Use);
        // A round hut is one room.
        _across.IsVisible = _along.IsVisible = room is not null && !entrance && !r.Plan.Hall.Round;
        // The ground floor of a designed house is changed in its own plan.
        bool planned = r.Plan.Building.Own is not null && _editor.Storey == 0;
        if (planned) _room.IsVisible = _across.IsVisible = _along.IsVisible = false;
        _planned.IsVisible = planned;
        _furnish.IsVisible = _empty.IsVisible = room is not null;
        _doorway.IsVisible = pick.Part == RoomPart.Wall && !planned;
        _turn.IsVisible = pick.Part is RoomPart.Piece or RoomPart.Stair;
        _copy.IsVisible = pick.Part == RoomPart.Piece;
        _delete.IsVisible = pick.Part is RoomPart.Piece or RoomPart.Wall or RoomPart.Doorway && !_editor.Fixed;
        const int most = 5;
        _problems.Text = r.Problems.Count == 0 ? "Everything can be reached on foot." : string.Join("\n", r.Problems.Take(most).Select(p => "• " + p.Text)) + (r.Problems.Count > most ? $"\n• and {r.Problems.Count - most} more" : "");
        _problems.Foreground = new SolidColorBrush(Color.Parse(r.Problems.Count == 0 ? "#9BE05C" : "#F0A05A"));
        _updating = false;
    }

    /// <summary>Houses have two storeys at most, a keep has up to four.</summary>
    private static readonly string[] StoreyNames = ["Ground floor", "Upper floor"], TowerStoreyNames = ["Ground", "Upper", "2nd", "3rd"];

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
