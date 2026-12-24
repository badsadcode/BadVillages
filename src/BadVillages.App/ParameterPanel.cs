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
        int decimals = p.Step >= 1 ? 0 : p.Step * 10 % 1 == 0 ? 1 : 2;
        var slider = new Slider { Minimum = p.Min, Maximum = p.Max, SmallChange = p.Step, LargeChange = p.Step * 5 };
        AutomationProperties.SetName(slider, $"{p.Group} {p.Label}");
        var box = new NumericUpDown
        {
            Minimum = (decimal)p.Min, Maximum = (decimal)p.Max, Increment = (decimal)p.Step, FormatString = "F" + decimals, ShowButtonSpinner = false, NumberFormat = NumberFormatInfo.InvariantInfo,
            MinWidth = 0, MinHeight = 24, Height = 24, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 2), Margin = new Thickness(6, 0, 0, 0),
        };
        AutomationProperties.SetName(box, $"{p.Group} {p.Label} value");
        slider.ValueChanged += (_, e) => { if (!_updating) session.Edit(p.Key, r => p.With(r, (float)e.NewValue)); };
        box.ValueChanged += (_, e) => { if (!_updating && e.NewValue is { } v) session.Edit(p.Key, r => p.With(r, (float)v)); };
        _refresh.Add(r =>
        {
            slider.Value = p.Get(r);
            box.Value = Math.Clamp(Math.Round((decimal)p.Get(r), decimals), (decimal)p.Min, (decimal)p.Max);
        });
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("104,*,62,26"), Margin = new Thickness(0, 1), Background = Brushes.Transparent };
        ToolTip.SetTip(grid, p.Help);
        Place(new TextBlock { Text = p.Label, TextTrimming = TextTrimming.CharacterEllipsis }, 0);
        Place(slider, 1);
        Place(box, 2);
        Place(Lock(session, p.Key, p.Label), 3);
        return grid;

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
