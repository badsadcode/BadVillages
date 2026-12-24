using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using BadVillages.Core;

namespace BadVillages.App;

/// <summary>A row per entry in <see cref="VillageParameters"/>, so new settings show up without touching the UI.</summary>
public sealed class ParameterPanel : StackPanel
{
    private const string LockIcon = "M4 6V4a4 4 0 0 1 8 0v2h1v9H3V6h1zm2 0h4V4a2 2 0 0 0-4 0v2z";
    private readonly List<Action<VillageRecipe>> _refresh = [];
    private bool _updating;

    public void Bind(EditorSession session)
    {
        foreach (var group in VillageParameters.All.GroupBy(p => p.Group))
        {
            Children.Add(new TextBlock { Text = group.Key, Classes = { "group" } });
            foreach (var p in group) Children.Add(Row(session, p));
        }
        session.RecipeChanged += () =>
        {
            _updating = true;
            foreach (var refresh in _refresh) refresh(session.Recipe);
            _updating = false;
        };
    }

    private Grid Row(EditorSession session, VillageParameter p)
    {
        var (grid, show) = Slide(p.Label, $"{p.Group} {p.Label}", p.Help, p.Min, p.Max, p.Step, v => { if (!_updating) session.Edit(p.Key, r => p.With(r, v)); });
        _refresh.Add(r => show(p.Get(r)));
        var button = Lock(session, p.Key, p.Label);
        button.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(button, 3);
        grid.Children.Add(button);
        return grid;
    }

    /// <summary>A label, a slider and a box for the exact number, with room for a lock behind them.</summary>
    /// <returns>The row, and what shows a value in it.</returns>
    public static (Grid Row, Action<float> Show) Slide(string label, string name, string help, float min, float max, float step, Action<float> changed)
    {
        int decimals = step >= 1 ? 0 : step * 10 % 1 == 0 ? 1 : 2;
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 5 };
        AutomationProperties.SetName(slider, name);
        var box = new NumericUpDown
        {
            Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)step, FormatString = "F" + decimals, ShowButtonSpinner = false, NumberFormat = NumberFormatInfo.InvariantInfo,
            MinWidth = 0, MinHeight = 24, Height = 24, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 2), Margin = new Thickness(6, 0, 0, 0),
        };
        AutomationProperties.SetName(box, name + " value");
        slider.ValueChanged += (_, e) => changed((float)e.NewValue);
        box.ValueChanged += (_, e) => { if (e.NewValue is { } v) changed((float)v); };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("104,*,62,26"), Margin = new Thickness(0, 1), Background = Brushes.Transparent };
        ToolTip.SetTip(grid, help);
        Place(new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis }, 0);
        Place(slider, 1);
        Place(box, 2);
        return (grid, v =>
        {
            slider.Value = v;
            box.Value = Math.Clamp(Math.Round((decimal)v, decimals), (decimal)min, (decimal)max);
        });

        void Place(Control c, int column)
        {
            c.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(c, column);
            grid.Children.Add(c);
        }
    }

    public static ToggleButton Lock(EditorSession session, string key, string label)
    {
        var button = new ToggleButton { Classes = { "lock" }, Content = new PathIcon { Data = Geometry.Parse(LockIcon) }, HorizontalAlignment = HorizontalAlignment.Right };
        ToolTip.SetTip(button, $"Keep {label.ToLowerInvariant()} when shuffling");
        AutomationProperties.SetName(button, "Lock " + label);
        button.IsCheckedChanged += (_, _) => { if (button.IsChecked == true) session.Locked.Add(key); else session.Locked.Remove(key); };
        return button;
    }
}
