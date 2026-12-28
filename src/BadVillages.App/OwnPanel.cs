using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BadVillages.Core;

namespace BadVillages.App;

/// <summary>The drawing of one house with its buttons right above it, and a line that says what to do or what is wrong.</summary>
public sealed class OwnPanel : DockPanel
{
    private static readonly RoomUse[] Uses = [RoomUse.Living, RoomUse.Chamber, RoomUse.Kitchen, RoomUse.Pantry, RoomUse.Store, RoomUse.Entrance, RoomUse.Hall, RoomUse.Taproom, RoomUse.Barn, RoomUse.Forge];

    private readonly OwnEditor _editor = new();
    private readonly ComboBox _use = new() { ItemsSource = Uses.Select(u => InteriorReading.Name(u) is var n ? char.ToUpperInvariant(n[0]) + n[1..] : "").ToList(), MinWidth = 130 };
    private readonly Button _divide = new() { Content = "Divide room" }, _delete = new() { Content = "Delete" }, _look = new() { Content = "Next look" }, _furniture = new() { Content = "Furniture" }, _done = new() { Content = "House done", Classes = { "primary" } };
    private readonly Avalonia.Controls.Primitives.ToggleButton _doorway = new() { Content = "Add doorway" };
    private readonly CheckBox _upper = new() { Content = "Upper floor" };
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 18 };
    private string? _refused;
    private bool _updating;

    public event Action<OwnHouse>? Changed;
    public event Action? Done;
    /// <summary>Somebody wants to move the furniture of this house.</summary>
    public event Action? FurnitureWanted;

    public OwnPanel()
    {
        AutomationProperties.SetName(_editor, "House plan");
        AutomationProperties.SetName(_use, "What the room is for");
        ToolTip.SetTip(_use, "What the picked room is for. It gets the furniture for that");
        ToolTip.SetTip(_divide, "Cuts the picked room in two. Drag the new wall to where you want it");
        ToolTip.SetTip(_doorway, "Then click the wall between two rooms");
        ToolTip.SetTip(_delete, "Del. The picked room or doorway");
        ToolTip.SetTip(_upper, "Over the largest part of the house. It needs a free piece of wall for the stair");
        ToolTip.SetTip(_look, "Other walls and colours, the same rooms");
        ToolTip.SetTip(_furniture, "Opens the Rooms page, where you can move furniture and divide the upper floor");
        foreach (var c in new Control[] { _use, _divide, _delete, _doorway, _furniture }) ToolTip.SetShowOnDisabled(c, true);
        var bar = new StackPanel
        {
            Margin = new Thickness(10, 6), Spacing = 6,
            Children =
            {
                new WrapPanel
                {
                    ItemSpacing = 6, LineSpacing = 6,
                    Children = { new TextBlock { Text = "Your house", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, _use, _divide, _doorway, _delete, _upper, _look, _furniture, _done },
                },
                _hint,
            },
        };
        SetDock(bar, Dock.Top);
        Children.Add(bar);
        Children.Add(_editor);

        _editor.Changed += house => { _refused = null; Changed?.Invoke(house); };
        _editor.StateChanged += Update;
        _use.SelectionChanged += (_, _) => { if (!_updating && _use.SelectedIndex >= 0) { _editor.SetUse(Uses[_use.SelectedIndex]); _editor.Focus(); } };
        _divide.Click += (_, _) => { _editor.Divide(); _editor.Focus(); };
        _doorway.Click += (_, _) => { _editor.AddingDoorway = _doorway.IsChecked == true; _editor.Focus(); };
        _delete.Click += (_, _) => { _editor.Delete(); _editor.Focus(); };
        _upper.IsCheckedChanged += (_, _) => { if (!_updating) _editor.SetUpper(_upper.IsChecked == true); };
        _look.Click += (_, _) => { if (_editor.House is { } h) Changed?.Invoke(OwnEditing.NextLook(h)); };
        _furniture.Click += (_, _) => FurnitureWanted?.Invoke();
        _done.Click += (_, _) => Done?.Invoke();
        Update();
    }

    public OwnHouse? House => _editor.House;

    /// <param name="built">What stands in the village for this drawing.</param>
    public void Show(OwnHouse? house, BuildingPlan? built)
    {
        (_refused, Built) = (null, built);
        _editor.Show(house, built);
        Update();
    }

    private BuildingPlan? Built { get; set; }

    /// <summary>The drawing is fine by itself, but not where the house stands.</summary>
    public void Refuse(string why) { _refused = why; Update(); }

    public void TakeKeys() => _editor.Focus();

    private void Update()
    {
        _updating = true;
        var room = _editor.Room;
        _use.IsEnabled = _divide.IsEnabled = room is not null;
        _use.SelectedIndex = room is { } r ? Array.IndexOf(Uses, r.Use) : -1;
        _doorway.IsChecked = _editor.AddingDoorway;
        _doorway.IsEnabled = _editor.Layout is { Problems.Count: 0, Walls.Count: > 0 };
        _delete.IsEnabled = _editor.Picked.Part is OwnPart.Room or OwnPart.Doorway;
        _upper.IsChecked = _editor.House?.Upper == true;
        _upper.IsEnabled = _editor.House is not null;
        _look.IsEnabled = _editor.Layout is { Problems.Count: 0 };
        _furniture.IsEnabled = Built?.Own is not null && _refused is null && _editor.Layout is { Problems.Count: 0 };
        string? wrong = _editor.Layout?.Problems.FirstOrDefault()?.Text is { } text ? char.ToUpperInvariant(text[0]) + text[1..] + ". The village keeps the last house that worked." : _refused is null ? null : _refused + " The village keeps the last house that worked.";
        bool flat = _editor.House?.Upper == true && Built is { Own: not null, Hall.Storeys: 1 };
        _hint.Foreground = new SolidColorBrush(Color.Parse(wrong is null ? "#F0C15A" : "#F0705A"));
        _hint.Text = wrong ?? (_editor.AddingDoorway ? "Click the wall between two rooms where the doorway should be. Esc if you do not want one"
            : flat ? Built!.Hall.Style.OpenFire ? "No upper floor here: this look has an open fire, and its smoke leaves through the roof. Try another look" : "No upper floor yet: the stair needs a long piece of wall in one room of the largest part, without doorways. Make a room longer or move a doorway"
            : _editor.Picked.Part switch
            {
                OwnPart.Room => "Drag the room to move it, or one of its walls to change its size. Del deletes it",
                OwnPart.Doorway => "Drag the doorway along the walls. Del deletes it, but a room that nobody could get into gets a new one",
                OwnPart.Door => "Drag the front door to any outer wall",
                _ => "Drag on empty paper to draw a room. Drag a room, a wall or a door to move it. Rooms that make a rectangle together share one roof",
            });
        _updating = false;
    }
}
