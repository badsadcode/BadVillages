using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using BadVillages.Core;

namespace BadVillages.App;

/// <summary>The drawn houses of a village, one at a time.</summary>
public sealed class HousePanel : StackPanel
{
    private static readonly HouseDesign Start = new([new(0, 0, 9, 5)]);

    private readonly HouseEditor _editor = new();
    private readonly WrapPanel _tabs = new() { ItemSpacing = 4, LineSpacing = 4 };
    private readonly Button _add = new() { Content = "Add" }, _copy = new() { Content = "Copy" }, _part = new() { Content = "Delete part" }, _house = new() { Content = "Delete house" };
    private readonly TextBlock _verdict = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 34 };
    private IReadOnlyList<HouseDesign> _all = [];
    private int _shown;
    private bool _used;

    /// <summary>Somebody changed the houses.</summary>
    public event Action<HouseDesigns>? Changed;

    public HousePanel()
    {
        Spacing = 8;
        ToolTip.SetTip(_add, "Another house. Homes take turns between all of them");
        ToolTip.SetTip(_part, "Del. The selected rectangle");
        AutomationProperties.SetName(_editor, "House seen from above");
        var buttons = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, Children = { _add, _copy, _part, _house } };
        Children.Add(new TextBlock { Classes = { "group" }, Text = "Drawn houses", Margin = new Thickness(0, 14, 0, 0) });
        Children.Add(_tabs);
        Children.Add(new Border { Child = _editor, CornerRadius = new CornerRadius(5), ClipToBounds = true });
        Children.Add(_verdict);
        Children.Add(buttons);
        Children.Add(new TextBlock { Classes = { "muted" }, TextWrapping = TextWrapping.Wrap, Text = "Drag on empty paper for a new rectangle, on a rectangle to move it, or on its edge to change its size. Green is what gets built: the largest part becomes the hall, and the others lean against it as wings with lower roofs. White is the door." });
        _editor.Changed += house => Put([.. _all.Select((h, i) => i == _shown ? house : h), .. _all.Count == 0 ? [house] : Array.Empty<HouseDesign>()], _shown);
        _editor.SelectionChanged += () => _part.IsEnabled = _editor.HasSelection;
        _add.Click += (_, _) => Put([.. _all, Start], _all.Count);
        _copy.Click += (_, _) => Put([.. _all, _all[_shown]], _all.Count);
        _part.Click += (_, _) => _editor.DeleteSelected();
        _house.Click += (_, _) => Put([.. _all.Where((_, i) => i != _shown)], Math.Max(0, _shown - 1));
        Show(default, false);
    }

    /// <param name="used">Whether the village is built with them.</param>
    public void Show(HouseDesigns houses, bool used)
    {
        (_all, _used) = (houses.All, used);
        _shown = Math.Clamp(_shown, 0, Math.Max(0, _all.Count - 1));
        _tabs.Children.Clear();
        for (int i = 0; i < _all.Count; i++)
        {
            int index = i;
            var tab = new RadioButton { Content = $"House {i + 1}", IsChecked = i == _shown, GroupName = "House", Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            tab.Click += (_, _) => { _shown = index; Show(new(_all), _used); };
            _tabs.Children.Add(tab);
        }
        _editor.Show(_all.Count == 0 ? null : _all[_shown]);
        _add.IsEnabled = _all.Count < HouseDesigns.Most;
        _copy.IsEnabled = _all.Count is > 0 and < HouseDesigns.Most;
        _house.IsEnabled = _all.Count > 0;
        _part.IsEnabled = _editor.HasSelection;
        var design = _all.Count == 0 ? null : HouseShapes.Read(_all[_shown].Blocks);
        _verdict.Text = design is null ? "Nothing is drawn yet." : design.Problem is { } why ? $"This cannot be built: {why}."
            : design.Lost ? $"The part without a green line is left out. Every part has to lean against the hall, be at least {HouseShapes.LeastWing:0.0} m wide and 2 m long, and keep a metre from the others."
            : !_used ? "The village does not use these now. Set Homes to Drawn to build them." : design.Wings.Count switch { 0 => "A hall without wings.", 1 => "A hall with one wing.", var n => $"A hall with {n} wings." };
    }

    private void Put(IReadOnlyList<HouseDesign> all, int shown)
    {
        _shown = shown;
        Changed?.Invoke(new(all));
    }
}
