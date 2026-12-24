using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BadVillages.Core;
using AvaloniaImage = Avalonia.Controls.Image;

namespace BadVillages.App;

/// <summary>What covers walls, roofs and the ground: the style's own look, a picture from the disk or a generated pattern.</summary>
public sealed class MaterialPanel : StackPanel
{
    private const int Thumb = 56, Preview = 288;
    private static readonly string[] Labels = ["Walls", "Boards", "Stone", "Roofs", "Second roofs", "Timber", "Grass", "Earth", "Paving", "City walls"];

    private readonly Dictionary<Surface, (Button Button, AvaloniaImage Picture)> _surfaces = [];
    private readonly Dictionary<Pattern, Button> _patterns = [];
    private readonly Dictionary<Material, Bitmap> _thumbs = [];
    private readonly TextBlock _title = new() { Classes = { "group" } }, _file = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly AvaloniaImage _preview = new() { Height = 170, Stretch = Stretch.UniformToFill };
    private readonly StackPanel _own = new() { Spacing = 2 };
    private readonly Grid _fileRow, _colorRow, _jointRow;
    private readonly ColorPicker _color, _joint;
    private readonly TextBlock _jointName;
    private readonly CheckBox _turned = new() { Content = "Turn by a quarter" };
    private readonly (Grid Row, Action<float> Show) _size, _metres, _relief, _wear;
    private readonly Button _styleButton, _shuffle, _allBack;
    private EditorSession _session = null!;
    private Surface _surface = Surface.Wall;
    private bool _updating;
    private int _run;

    /// <summary>Asks for a picture file. Null if nothing was picked.</summary>
    public Func<Task<string?>>? PickPicture { get; set; }
    public Func<Material, Task>? SaveTexture { get; set; }

    public MaterialPanel()
    {
        Children.Add(new TextBlock { Text = "Surface", Classes = { "group" } });
        var surfaces = new UniformGrid { Columns = 3, Margin = new Thickness(-3, 0) };
        foreach (var surface in Materials.Surfaces)
        {
            var picture = new AvaloniaImage { Height = Thumb, Stretch = Stretch.UniformToFill };
            var button = Tile(Labels[(int)surface], picture);
            button.Click += (_, _) => { _surface = surface; ShowRecipe(); };
            surfaces.Children.Add(button);
            _surfaces[surface] = (button, picture);
        }
        Children.Add(surfaces);
        Children.Add(_title);

        var choice = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*"), Margin = new Thickness(0, 0, 0, 4) };
        _styleButton = Wide("As in the style", "Whatever the style paints here");
        _styleButton.Click += (_, _) => Change("", _ => null);
        var pick = Wide("Picture from disk…", "PNG, JPG, BMP or TGA. Photos that do not repeat get their edges blended");
        pick.Click += async (_, _) => await Pick();
        Grid.SetColumn(pick, 2);
        choice.Children.AddRange([_styleButton, pick]);
        Children.Add(choice);

        var patterns = new UniformGrid { Columns = 6, Margin = new Thickness(-3, 0) };
        foreach (var info in Patterns.All)
        {
            var button = Tile(null, new AvaloniaImage { Height = 42, Stretch = Stretch.UniformToFill });
            ToolTip.SetTip(button, info.Label);
            AutomationProperties.SetName(button, info.Label);
            // Another pattern starts with its own colours, but keeps how worn and how deep somebody likes things.
            button.Click += (_, _) => Change("", m => m is null ? new Material { Pattern = info.Kind } : new Material { Pattern = info.Kind, Relief = m.Relief, Wear = m.Wear, Seed = m.Seed });
            patterns.Children.Add(button);
            _patterns[info.Kind] = button;
        }
        Children.Add(patterns);

        _own.Children.Add(new Border { Child = _preview, ClipToBounds = true, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 10, 0, 6) });
        _fileRow = Labelled("File", _file);
        _color = Picker("Colour", hex => m => m with { Color = hex });
        _colorRow = Labelled("Colour", _color);
        _joint = Picker("Second colour", hex => m => m with { Joint = hex });
        _jointRow = Labelled("Joints", _joint);
        _jointName = (TextBlock)_jointRow.Children[0];
        _metres = Slide("Width", "Metres the picture covers from left to right", Material.MinMetres, 10, 0.05f, (m, v) => m with { Metres = v });
        _size = Slide("Size", "Of the bricks, stones or boards. 1 is their usual size", Material.MinSize, Material.MaxSize, 0.05f, (m, v) => m with { Size = v });
        _relief = Slide("Depth", "How deep it looks. For pictures, dark spots count as deep", 0, 2, 0.05f, (m, v) => m with { Relief = v });
        _wear = Slide("Wear", "New to old: cracks, chips, moss, silvery wood", 0, 1, 0.05f, (m, v) => m with { Wear = v });
        _turned.IsCheckedChanged += (_, _) => { if (!_updating) Change("turned", m => m! with { Turned = _turned.IsChecked == true }); };
        _shuffle = Wide("Shuffle", "The same pattern with other stones, cracks and stains");
        _shuffle.Click += (_, _) => Change("", m => m! with { Seed = (ulong)Random.Shared.Next(1, 1_000_000) });
        var save = Wide("Save as files…", "A colour picture and a normal map that repeat, 1024 x 1024");
        save.Click += async (_, _) => { if (SaveTexture is { } write && Current is { } m) await write(m); };
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*"), Margin = new Thickness(0, 6, 0, 0) };
        Grid.SetColumn(save, 2);
        buttons.Children.AddRange([_shuffle, save]);
        _own.Children.AddRange([_fileRow, _colorRow, _jointRow, _metres.Row, _size.Row, _relief.Row, _wear.Row, _turned, buttons]);
        Children.Add(_own);

        _allBack = Wide("All surfaces as in the style", null);
        _allBack.Margin = new Thickness(0, 18, 0, 0);
        _allBack.Click += (_, _) => _session.Replace(_session.Recipe with { Materials = null });
        Children.Add(_allBack);
    }

    private Material? Current => _session.Recipe.Materials?[_surface];

    public void Bind(EditorSession session)
    {
        _session = session;
        session.RecipeChanged += ShowRecipe;
        session.VillageChanged += ShowSurfaces;
        _ = PaintPatterns();
    }

    private void Change(string key, Func<Material?, Material?> change)
    {
        var surface = _surface;
        VillageRecipe Apply(VillageRecipe r) => r with { Materials = Materials.With(r.Materials, surface, change(r.Materials?[surface])) };
        if (key == "") _session.Replace(Apply(_session.Recipe)); else _session.Edit($"material {surface} {key}", Apply);
    }

    private async Task Pick()
    {
        var surface = _surface;
        if (PickPicture is not { } ask || await ask() is not { } path || surface != _surface) return;
        Change("", m => m is { Pattern: Pattern.Picture } ? m with { File = path } : new Material { Pattern = Pattern.Picture, File = path });
    }

    private async void ShowRecipe()
    {
        ShowSurfaces();
        var m = Current;
        _title.Text = Labels[(int)_surface];
        _styleButton.IsEnabled = m is not null;
        _allBack.IsVisible = _session.Recipe.Materials is not null;
        foreach (var (kind, button) in _patterns) Mark(button, m?.Pattern == kind);
        _own.IsVisible = m is not null;
        int run = ++_run;
        if (m is null) return;

        _updating = true;
        var info = Patterns.Info(m.Pattern);
        bool picture = m.Pattern == Pattern.Picture;
        _fileRow.IsVisible = _metres.Row.IsVisible = picture;
        _size.Row.IsVisible = _wear.Row.IsVisible = _shuffle.IsVisible = !picture;
        _file.Text = Path.GetFileName(m.File);
        ToolTip.SetTip(_file, m.File);
        ((TextBlock)_colorRow.Children[0]).Text = picture ? "Tint" : "Colour";
        _color.Color = Color.Parse(m.Color ?? info.Color);
        _jointRow.IsVisible = info.Joint is not null;
        _jointName.Text = info.JointName;
        if (info.Joint is not null) _joint.Color = Color.Parse(m.Joint ?? info.Joint);
        _metres.Show(m.Metres); _size.Show(m.Size); _relief.Show(m.Relief); _wear.Show(m.Wear);
        _turned.IsChecked = m.Turned;
        _updating = false;

        var image = await Task.Run(() => run == _run ? Paint(m, Preview) : null);
        if (run == _run && image is not null) _preview.Source = MainWindow.ToBitmap(image);
    }

    private void ShowSurfaces()
    {
        foreach (var (surface, (button, picture)) in _surfaces)
        {
            Mark(button, surface == _surface);
            if (_session.Recipe.Materials?[surface] is { } m) picture.Source = Small(m);
            else if (_session.Village is { } village && village.Recipe.Materials?[surface] is null) picture.Source = MainWindow.ToBitmap(StyleSample(village, surface));
        }
    }

    private Bitmap Small(Material m)
    {
        if (_thumbs.TryGetValue(m, out var known)) return known;
        if (_thumbs.Count > 200) _thumbs.Clear();
        return _thumbs[m] = MainWindow.ToBitmap(Paint(m, Thumb * 2));
    }

    /// <summary>A picture that cannot be read shows as plain grey. The note under the 3D view says why.</summary>
    private static Core.Image Paint(Material m, int size) =>
        m.File is { } file && Picture.Get(file).Problem is not null ? Plain(new(0.3f), size) : Patterns.Tile(m, size).Color;

    private static Core.Image Plain(System.Numerics.Vector3 color, int size)
    {
        var image = new Core.Image(size, size);
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) image.Set(x, y, color);
        return image;
    }

    /// <summary>A piece of what the village wears now.</summary>
    private static Core.Image StyleSample(Village village, Surface surface)
    {
        const int size = Thumb * 2, fine = 3;
        if (surface == Surface.Masonry) return Paint(Atlas.MasonryOf(village.Recipe.Masonry(), village.Plan.Style), size);
        Strip? strip = surface switch { Surface.Wall => Atlas.Wall, Surface.Boards => Atlas.Boards, Surface.Stone => Atlas.Stone, Surface.Roof => Atlas.Roof0, Surface.Roof2 => Atlas.Roof1, Surface.Timber => Atlas.Wood, _ => null };
        if (strip is not { } s)
        {
            var c = village.Plan.Style.Colors;
            return Plain(Core.Image.Color(surface switch { Surface.Grass => c["grass"], Surface.Earth => c["dirt"], _ => c.GetValueOrDefault("paving", c["stone"]) }), size);
        }
        var atlas = village.Atlas;
        var image = new Core.Image(size, size);
        float unit = atlas.Width / 1024f, across = s.Height / s.Width * atlas.Width;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var sum = System.Numerics.Vector3.Zero;
                for (int k = 0; k < fine * fine; k++)
                    sum += atlas.Get((int)((x + (k % fine + 0.5f) / fine) / size * across), (int)((s.Top + 4 + (y + (k / fine + 0.5f) / fine) / size * (s.Rows - 8)) * unit));
                image.Set(x, y, sum / (fine * fine));
            }
        return image;
    }

    private async Task PaintPatterns()
    {
        foreach (var (kind, button) in _patterns)
        {
            var image = await Task.Run(() => Patterns.Tile(new Material { Pattern = kind }, 96, kind is Pattern.Bricks or Pattern.Cobbles or Pattern.Gravel ? 1 : 1.5f).Color);
            ((AvaloniaImage)button.Content!).Source = MainWindow.ToBitmap(image);
        }
    }

    // ---------------------------------------------------------------- building blocks

    private static Button Tile(string? label, AvaloniaImage picture)
    {
        Control content = picture;
        if (label is not null) content = new StackPanel { Children = { picture, new TextBlock { Text = label, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 1) } } };
        var button = new Button { Classes = { "tile" }, Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        if (label is not null) AutomationProperties.SetName(button, label);
        return button;
    }

    private static void Mark(Button button, bool chosen) { if (chosen) button.Classes.Add("chosen"); else button.Classes.Remove("chosen"); }

    private static Button Wide(string text, string? tip)
    {
        var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (tip is not null) ToolTip.SetTip(button, tip);
        return button;
    }

    private static Grid Labelled(string label, Control control)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("104,*"), MinHeight = 30 };
        Grid.SetColumn(control, 1);
        grid.Children.AddRange([new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, control]);
        return grid;
    }

    private ColorPicker Picker(string name, Func<string, Func<Material, Material>> change)
    {
        var picker = new ColorPicker { IsAlphaEnabled = false, IsAlphaVisible = false, HorizontalAlignment = HorizontalAlignment.Left, Height = 28 };
        AutomationProperties.SetName(picker, name);
        picker.ColorChanged += (_, e) =>
        {
            if (_updating || Current is null || e.NewColor == e.OldColor) return;
            Change(name, m => change($"#{e.NewColor.R:x2}{e.NewColor.G:x2}{e.NewColor.B:x2}")(m!));
        };
        return picker;
    }

    private (Grid, Action<float>) Slide(string label, string help, float min, float max, float step, Func<Material, float, Material> change) =>
        ParameterPanel.Slide(label, label, help, min, max, step, v => { if (!_updating && Current is not null) Change(label, m => change(m!, v)); });
}
