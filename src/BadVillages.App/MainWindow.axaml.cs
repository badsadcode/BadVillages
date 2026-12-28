using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using BadVillages.Core;
using BadVillages.Rendering;
using AvaloniaImage = Avalonia.Controls.Image;

namespace BadVillages.App;

public sealed partial class MainWindow : Window
{
    private static readonly FilePickerFileType RecipeType = new("BadVillages recipe") { Patterns = ["*.village.json"] };

    private readonly EditorSession _session = new();
    private readonly List<(Button Button, AvaloniaImage Picture)> _maps = [];
    private readonly ulong[] _mapSeeds = new ulong[6];
    private readonly DispatcherTimer _mapDelay = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private int _mapRun;
    private readonly EditTools _tools;
    private readonly Recovery _recovery;
    private bool _updating, _closing, _roomsOnly, _picking;
    /// <summary>How the view and the floor plan last shared their space.</summary>
    private (GridLength View, GridLength Plan) _planRows = (GridLength.Star, GridLength.Star);
    private string _shown = "";
    private Village? _onScreen;
    private float _framedSize;
    /// <summary>Where the last file was opened, saved or exported. File dialogs start here.</summary>
    private string? _folder;
    private string? _pictures;

    /// <summary>In the order of <see cref="FenceKind"/>, after leaving it to the style.</summary>
    private static readonly string[] FenceNames = ["As in the style", "Pickets", "Wattle", "Rails", "Stone wall", "Tall boards", "Stakes", "Crossed rails", "Zigzag rails", "Leaning poles", "Hedge", "Iron railings", "Plastered wall", "Bamboo", "Thorn bushes", "Dry stone wall"];

    /// <summary>For the XAML previewer.</summary>
    public MainWindow() : this(null) { }

    public MainWindow(string? file)
    {
        InitializeComponent();
        Parameters.Bind(_session);
        MaterialEditor.Bind(_session);
        MaterialEditor.PickPicture = PickPicture;
        MaterialEditor.SaveTexture = m => Guard(() => SaveTexture(m));
        PageList.SelectionChanged += (_, _) =>
        {
            (SettingsPage.IsVisible, MaterialsPage.IsVisible, HousesPage.IsVisible, RoomsPage.IsVisible) = (PageList.SelectedIndex <= 0, PageList.SelectedIndex == 1, PageList.SelectedIndex == 2, PageList.SelectedIndex == 3);
            OpenRooms(RoomsPage.IsVisible);
        };
        PageList.SelectedIndex = 0;
        SeedLock.Content = ParameterPanel.Lock(_session, "seed", "Seed");
        StyleList.ItemsSource = BuildingStyle.All.Select(s => s.Name).ToList();
        ModeList.SelectedIndex = LevelList.SelectedIndex = InsideList.SelectedIndex = 0;
        foreach (var name in Cameras.Names)
        {
            var button = new Button { Content = char.ToUpperInvariant(name[0]) + name[1..], Tag = name };
            button.Click += (_, _) =>
            {
                if (_session.Village is not { } village) return;
                var (eye, target) = Cameras.Get(village, name);
                Viewport.Look(eye, target);
            };
            ViewButtons.Children.Add(button);
        }
        for (int i = 0; i < _mapSeeds.Length; i++)
        {
            int index = i;
            var picture = new AvaloniaImage { Height = 104 };
            var button = new Button { Classes = { "tile" }, Content = picture };
            AutomationProperties.SetName(button, $"Seed suggestion {i + 1}");
            button.Click += (_, _) => _session.Replace(_session.Recipe with { Seed = _mapSeeds[index] });
            SeedGrid.Children.Add(button);
            _maps.Add((button, picture));
        }

        _session.RecipeChanged += ShowRecipe;
        _session.VillageChanged += ShowVillage;
        _session.Failed += e => Status($"Could not build the village: {e.Message}");
        Viewport.Failed += message => Status($"The 3D view stopped: {message}");
        Viewport.FrameRendered += f => FrameText.Text = $"On screen: {f.Triangles:N0} triangles, {f.DrawCalls} draw call{(f.DrawCalls == 1 ? "" : "s")}, {f.Objects:N0} object{(f.Objects == 1 ? "" : "s")}";

        StyleList.SelectionChanged += (_, _) => { if (!_updating && StyleList.SelectedIndex >= 0) _session.Edit("style", r => r with { Style = BuildingStyle.All[StyleList.SelectedIndex].Id }); };
        SettlementList.SelectionChanged += (_, _) => { if (!_updating && SettlementList.SelectedIndex >= 0) _session.Edit("settlement", r => r.As((Settlement)SettlementList.SelectedIndex)); };
        LandmarkList.SelectionChanged += (_, _) => { if (!_updating && LandmarkList.SelectedIndex >= 0) _session.Edit("landmark", r => r with { Landmark = (Landmark)LandmarkList.SelectedIndex }); };
        WallList.SelectionChanged += (_, _) => { if (!_updating && WallList.SelectedIndex >= 0) _session.Edit("citywall", r => r with { CityWall = (CityWall)WallList.SelectedIndex }); };
        CastleWallList.SelectionChanged += (_, _) => { if (!_updating && CastleWallList.SelectedIndex >= 0) _session.Edit("castlewall", r => r with { CastleWall = (CityWall)(CastleWallList.SelectedIndex + 1) }); };
        PavingList.SelectionChanged += (_, _) => { if (!_updating && PavingList.SelectedIndex >= 0) _session.Edit("paving", r => r with { Paving = (StreetPaving)PavingList.SelectedIndex }); };
        DetailList.SelectionChanged += (_, _) => { if (!_updating && DetailList.SelectedIndex >= 0) _session.Edit("detail", r => r with { Detail = (HouseDetail)DetailList.SelectedIndex }); };
        HomeList.SelectionChanged += (_, _) =>
        {
            if (_updating || HomeList.SelectedIndex < 0) return;
            _session.Edit("houses", r => r with { HomeShape = (HomeShape)HomeList.SelectedIndex });
            if (_session.Recipe.HomeShape == HomeShape.Drawn) PageList.SelectedIndex = 2;
        };
        DrawHousesButton.Click += (_, _) => PageList.SelectedIndex = 2;
        // Whoever draws a house wants to see it.
        Houses.Changed += houses => _session.Replace(_session.Recipe with { Designs = houses, HomeShape = houses.All.Count > 0 ? HomeShape.Drawn : _session.Recipe.HomeShape });
        Rooms.Bind(FloorPlan);
        Rooms.BuildingPicked += name => ShownBox.SelectedItem = name;
        Rooms.StoreyPicked += storey => InsideList.SelectedIndex = 2 + storey;
        Rooms.Dropped += () => { if (FloorPlan.Reading is { } r) _session.Replace(_session.Recipe with { Interiors = _session.Recipe.Interiors.Without(r.Design.Building) }); };
        FloorPlan.Changed += design => _session.Replace(_session.Recipe with { Interiors = _session.Recipe.Interiors.With(design) });
        foreach (var (list, key, set) in new (ComboBox, string, Func<VillageRecipe, FenceKind?, VillageRecipe>)[]
            { (YardFenceList, "yardfence", (r, k) => r with { YardFence = k }), (FarmFenceList, "farmfence", (r, k) => r with { FarmFence = k }), (ChapelFenceList, "chapelfence", (r, k) => r with { ChapelFence = k }) })
        {
            list.ItemsSource = FenceNames;
            list.SelectionChanged += (_, _) => { if (!_updating && list.SelectedIndex >= 0) _session.Edit(key, r => set(r, list.SelectedIndex == 0 ? null : (FenceKind)(list.SelectedIndex - 1))); };
        }
        ShapeList.SelectionChanged += (_, _) => { if (!_updating && ShapeList.SelectedIndex >= 0) PickShape((VillageShape)ShapeList.SelectedIndex); };
        RichBox.IsCheckedChanged += (_, _) => { if (!_updating) _session.Edit("look", r => r with { Look = RichBox.IsChecked == true ? Look.Rich : Look.Simple }); };
        foreach (var (box, trade) in new[] { (SmithyBox, Trades.Smithy), (TavernBox, Trades.Tavern) })
            box.IsCheckedChanged += (_, _) => { if (!_updating) _session.Edit("trades", r => r with { Trades = box.IsChecked == true ? r.Trades | trade : r.Trades & ~trade }); };
        StreamBox.IsCheckedChanged += (_, _) => { if (!_updating) _session.Edit("stream", r => r with { Stream = StreamBox.IsChecked == true }); };
        FurnitureBox.IsCheckedChanged += (_, _) => { if (!_updating) _session.Edit("furniture", r => r with { StyleFurniture = FurnitureBox.IsChecked == true }); };
        LightBox.IsCheckedChanged += (_, _) => { if (!_updating) _session.Edit("lighthouse", r => r with { Lighthouse = LightBox.IsChecked == true }); };
        foreach (var (box, kind) in Sites) box.IsCheckedChanged += (_, _) => { if (!_updating) _session.Edit("ancientkinds", r => r with { AncientKinds = box.IsChecked == true ? r.AncientKinds | kind : r.AncientKinds & ~kind }); };
        RuinList.SelectionChanged += (_, _) => { if (!_updating && RuinList.SelectedIndex >= 0) _session.Edit("ruinsin", r => r with { RuinsIn = (RuinPlace)RuinList.SelectedIndex }); };
        MoatBox.IsCheckedChanged += (_, _) => { if (!_updating) _session.Edit("moat", r => r with { Moat = MoatBox.IsChecked == true }); };
        CorbelBox.IsCheckedChanged += (_, _) => { if (!_updating) _session.Edit("machicolations", r => r with { Machicolations = CorbelBox.IsChecked == true }); };
        SeaBox.IsCheckedChanged += (_, _) => { if (!_updating) _session.Edit("sea", r => r with { Sea = SeaBox.IsChecked == true }); };
        _tools = new EditTools(Builder, Sketcher) { Ready = Settled };
        _tools.NotReady += () => Status("The village is still being built. One moment.");
        Viewport.Editor = _tools;
        Viewport.Moved += Sketcher.InvalidateVisual;
        Viewport.Moved += Builder.InvalidateVisual;
        Sketcher.Viewport = Builder.Viewport = Viewport;
        // From the first change on, everything stays where it is unless somebody moves it.
        Sketcher.Changed += sketch => { if (_session.Village is { } village) _session.Replace(_session.Recipe.TakenOver(village.Plan, sketch)); };
        Builder.Changed += yards => { if (_session.Village is { } village) _session.Replace(_session.Recipe.TakenOver(village.Plan) with { Placed = yards }); };
        Builder.OwnPlaced += put =>
        {
            if (_session.Village is not { } village) return;
            var mine = _session.Recipe.TakenOver(village.Plan);
            // Not all of them should look the same.
            var house = OwnHouse.Start(mine.OwnHouses.NextName(), "House" + (char)('A' + mine.OwnHouses.All.Count % 8));
            _session.Replace(mine with { OwnHouses = mine.OwnHouses.With(house), Placed = mine.Placed!.With(put with { Buildings = [put.Buildings[0] with { Model = house.Name }] }) });
            Pick(null, null);
            OpenPlan(put.Id, 0);
        };
        Builder.Opened += () => { if (Builder.Selected is { } yard) OpenPlan(yard.Id, Builder.SelectedBuilding); };
        Builder.OwnLookWanted += () => { if (Builder is { Selected: { } yard, SelectedModel: { } model } && _session.Recipe.OwnHouses.Of(model) is { } house) ChangePlan((yard.Id, Builder.SelectedBuilding), OwnEditing.NextLook(house)); };
        PlanButton.Click += (_, _) => { if (Settled() && Builder.Selected is { } yard) OpenPlan(yard.Id, Builder.SelectedBuilding); };
        OwnPlan.Changed += house => { if (_planned is { } place) ChangePlan(place, house); };
        OwnPlan.Done += ClosePlan;
        OwnPlan.FurnitureWanted += () => { if (OwnPlan.House is { } house && _session.Village is { } village && village.Models.Any(m => m.Name == house.Name)) { EditButton.IsChecked = false; ShownBox.SelectedItem = house.Name; PageList.SelectedIndex = 3; } else Status("The house is still being built. One moment."); };
        Sketcher.Refused += Status;
        Builder.Refused += Status;
        Sketcher.StateChanged += ShowDrawing;
        Builder.StateChanged += ShowDrawing;
        EditButton.IsCheckedChanged += (_, _) => Draw(EditButton.IsChecked == true);
        DoneButton.Click += (_, _) => EditButton.IsChecked = false;
        SelectButton.Click += (_, _) => Pick(null, null);
        PlaceList.SelectionChanged += (_, _) => { if (!_picking && PlaceList.SelectedItem is ListBoxItem item) Pick(item, null); };
        ToolList.SelectionChanged += (_, _) => { if (!_picking && ToolList.SelectedIndex >= 0) Pick(null, (SketchTool)(ToolList.SelectedIndex + 1)); };
        TurnButton.Click += (_, _) => { if (Settled()) Builder.Turn(15); Viewport.Focus(); };
        LookButton.Click += (_, _) => { if (Settled()) Builder.NextLook(); Viewport.Focus(); };
        CopyButton.Click += (_, _) => { Builder.Copy(); Viewport.Focus(); };
        FinishButton.Click += (_, _) => { if (Settled()) Sketcher.Finish(); Viewport.Focus(); };
        DeleteButton.Click += (_, _) => { if (Settled()) { if (Builder.Selected is not null) Builder.Delete(); else Sketcher.DeleteSelected(); } Viewport.Focus(); };
        ClearButton.Click += (_, _) => { Pick(null, null); _session.Replace(_session.Recipe.Drawn(Sketch.Empty) with { Placed = Placements.Empty, AddHomes = false }); };
        AddHomesButton.Click += (_, _) =>
        {
            if (!Settled() || _session.Village is not { } village) { Status("The village is still being built. One moment."); return; }
            Pick(null, null);
            var mine = _session.Recipe.TakenOver(village.Plan);
            if (mine.Sketch?.Of(SketchKind.Road).Any() != true) { Status("Homes need a road. Draw one first."); return; }
            int homes = mine.Placed!.All.Count(p => p.Kind is PlotKind.Home or PlotKind.Farm or PlotKind.Townhouse) + village.Plan.Plots.Count(p => p.Kind == PlotKind.Rowhouse);
            _session.Replace(mine with { AddHomes = true, Homes = Math.Min(homes + 8, 80) });
        };
        AutomaticButton.Click += (_, _) => { Pick(null, null); _session.Replace(_session.Recipe with { Placed = null, AddHomes = false }); };
        ModeList.SelectionChanged += (_, _) => Viewport.Mode = (ViewMode)Math.Max(ModeList.SelectedIndex, 0);
        LevelList.SelectionChanged += (_, _) => { Viewport.Level = Math.Max(LevelList.SelectedIndex, 0) - 1; ShowCost(); };
        ShownBox.SelectionChanged += (_, _) =>
        {
            if (_updating || ShownBox.SelectedItem is not string name) return;
            _shown = ShownBox.SelectedIndex == 0 ? "" : name;
            if (_shown != "") EditButton.IsChecked = false;
            // Whoever designs rooms wants to look into them.
            if (RoomsPage.IsVisible && InsideList.SelectedIndex == 0) { _updating = true; InsideList.SelectedIndex = 2; _updating = false; }
            ShowScene(true);
        };
        InsideList.SelectionChanged += (_, _) => { if (!_updating && InsideList.SelectedIndex >= 0) ShowScene(true); };
        AnimateBox.IsCheckedChanged += (_, _) => Viewport.Animate = AnimateBox.IsChecked == true;
        SeedBox.ValueChanged += (_, e) => { if (!_updating && e.NewValue is { } v) _session.Edit("seed", r => r with { Seed = (ulong)v }); };
        NameBox.TextChanged += (_, _) => { if (!_updating) _session.Edit("name", r => r with { Name = NameBox.Text ?? "" }); };
        UndoButton.Click += (_, _) => Undo();
        RedoButton.Click += (_, _) => _session.Redo();
        ShuffleButton.Click += (_, _) => Shuffle();
        SurpriseButton.Click += (_, _) => _session.Surprise();
        ResetButton.Click += (_, _) => _session.Replace(VillageRecipe.Usual(_session.Recipe.Settlement, _session.Recipe.Shape) with { Name = _session.Recipe.Name, Seed = _session.Recipe.Seed, Style = _session.Recipe.Style, Shape = _session.Recipe.Shape, Stream = _session.Recipe.Stream, Sea = _session.Recipe.Sea, Lighthouse = _session.Recipe.Lighthouse, Paving = _session.Recipe.Paving, CityWall = _session.Recipe.CityWall, CastleWall = _session.Recipe.CastleWall, Detail = _session.Recipe.Detail, HomeShape = _session.Recipe.HomeShape, Designs = _session.Recipe.Designs, OwnHouses = _session.Recipe.OwnHouses, Interiors = _session.Recipe.Interiors, Placed = _session.Recipe.Placed, AddHomes = _session.Recipe.AddHomes, YardFence = _session.Recipe.YardFence, FarmFence = _session.Recipe.FarmFence, ChapelFence = _session.Recipe.ChapelFence, Sketch = _session.Recipe.Sketch, Materials = _session.Recipe.Materials });
        MoreButton.Click += (_, _) => RefreshMaps(true);
        OpenButton.Click += async (_, _) => await Guard(Open);
        SaveButton.Click += async (_, _) => await Guard(Save);
        ExportNowButton.Click += async (_, _) => { ExportButton.Flyout?.Hide(); await Guard(Export); };
        _mapDelay.Tick += (_, _) => { _mapDelay.Stop(); RefreshMaps(false); };

        if (file is not null)
        {
            try { _session.Open(VillageRecipe.Load(file)); Remember(file); }
            catch (Exception e) when (IsUserError(e)) { Status($"Could not open {Path.GetFileName(file)}: {e.Message}"); }
        }
        _recovery = new Recovery(_session);
        // A file that somebody asked for comes first. The rescued work waits for the next start without one.
        if (file is null && _recovery.Take() is { } rescued)
        {
            _session.Replace(rescued);
            Status("The app closed unexpectedly last time. This is the village you were working on.");
        }
        AppDomain.CurrentDomain.UnhandledException += (_, _) => _recovery.Write();
        // A mistake in one click must not take the whole village with it.
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            _recovery.Write();
            Status($"Something went wrong: {e.Exception.Message} Your village is still here; undo if it looks odd.");
            e.Handled = true;
        };
        Closed += (_, _) => _recovery.Forget();
        for (int i = 0; i < _mapSeeds.Length; i++) _mapSeeds[i] = (ulong)Random.Shared.Next(1, 1_000_000);
        _session.Start();
    }

    private void Undo()
    {
        // A drawing that could not be built is not in the village yet, so there is nothing to undo but the drawing.
        if (_planned is not null && OwnPlan.House != _drawn) { _drawn = null; ShowPlan(); }
        else _session.Undo();
    }

    private void Shuffle()
    {
        if (_session.Locked.Contains("seed")) Status("The seed is locked.");
        else _session.Replace(_session.Recipe with { Seed = _session.NewSeed(_session.Recipe) });
    }

    // ---------------------------------------------------------------- shape

    private void PickShape(VillageShape shape) => _session.Edit("shape", r => r.Shaped(shape) with
    {
        // Somebody who has not drawn anything yet starts from what is on the screen.
        Sketch = shape == VillageShape.Drawn ? r.Sketch ?? _session.Village?.Plan.Sketch : r.Sketch,
    });

    private void Draw(bool on)
    {
        if (on && RoomsPage.IsVisible) PageList.SelectedIndex = 0;
        if (on && _shown != "") ShownBox.SelectedIndex = 0;
        if (!on) ClosePlan();
        Sketcher.IsVisible = Builder.IsVisible = DrawBar.IsVisible = on;
        Pick(null, null);
        if (!on || _session.Village is not { } village) return;
        ShowSketch();
        // From above, but not so far that the roads become threads.
        var (eye, target) = Cameras.Get(village, "top");
        Viewport.Look(eye, target);
        Viewport.Focus();
    }

    /// <summary>Whether it is known what stands where: always once it has been written down, else when the village is up to date.</summary>
    private bool Settled() => _session.Village is not null && (_session.Recipe is { ByHand: true, AddHomes: false } || !_session.Busy);

    /// <summary>Takes one tool: a building to place, something to draw, or neither to select things.</summary>
    private void Pick(ListBoxItem? place, SketchTool? draw)
    {
        _picking = true;
        PlaceList.SelectedItem = place;
        ToolList.SelectedIndex = draw is { } tool ? (int)tool - 1 : -1;
        _picking = false;
        Sketcher.Tool = draw ?? SketchTool.Move;
        Builder.Reset();
        if (place?.Tag is string what && what.Split(':') is [var kind, var model]) Builder.StartPlacing(Enum.Parse<PlotKind>(kind), model == "" ? null : model);
        ShowDrawing();
        if (Sketcher.IsVisible) Viewport.Focus();
    }

    private void ShowSketch()
    {
        var r = _session.Recipe;
        if (_session.Village is { } shown) Builder.Show(r.ByHand && !r.AddHomes ? r.Placed! : Placements.Of(shown.Plan), shown.Plan, r.OwnHouses);
        if (r.Shape == VillageShape.Drawn) Sketcher.Show(r.Sketch ?? Sketch.Empty);
        else if (_session.Village is { } village) Sketcher.Show(village.Plan.Sketch);
        ShowPlan();
    }

    private void ShowDrawing()
    {
        // Esc in the view lets go of a building without telling the lists.
        if (!Builder.Placing && PlaceList.SelectedItem is not null && !_picking) { _picking = true; PlaceList.SelectedItem = null; _picking = false; }
        bool chosen = Builder.Selected is not null, drawing = Sketcher.Tool != SketchTool.Move;
        SelectButton.IsChecked = !Builder.Placing && !drawing;
        // Buttons are greyed out and never hidden, so that the view below does not jump.
        FinishButton.IsEnabled = Sketcher.Drafting;
        TurnButton.IsEnabled = chosen || Builder.Placing;
        CopyButton.IsEnabled = chosen;
        PlanButton.IsEnabled = Builder.SelectedModel is { } model && OwnEditing.CanDraw(model);
        LookButton.IsEnabled = Builder.HasLooks;
        DeleteButton.IsEnabled = chosen || Sketcher.HasSelection;
        AutomaticButton.IsEnabled = _session.Recipe.ByHand;
        Viewport.Cursor = !Sketcher.IsVisible || !Builder.Placing && !drawing ? Cursor.Default : new Cursor(StandardCursorType.Cross);
        EditHint.Text = Builder.Placing ? "Click where it should stand. It looks at the nearest road by itself; R turns it. Esc when you have enough"
            : chosen ? $"Selected: {Builder.SelectedName}. Drag it to move it, pull the round handle to turn it. C copies, N shows another look, Del deletes{(PlanButton.IsEnabled ? ". Double-click it to draw its rooms" : "")}"
            : drawing ? Sketcher.Drafting ? "Click for the next point. Enter or double-click finishes, clicking the first point closes the line, Backspace takes a point back, Esc drops the line" : "Click point by point, or hold the button and draw in one stroke"
            : Sketcher.HasSelection ? "Drag a point to move it, a line to bend it, or an area by its middle to move all of it. Del deletes"
            : "Click a building, a road or an area to change it, or pick something above to add it. Drag empty ground to look around";
        HintText.Text = _planned is not null ? "The view above works as always: drag to look around, scroll to zoom. Press House done to go back to the village" : RoomsPage.IsVisible ? "Click anything in the floor plan to pick it, drag to move it. R turns, C copies, Del deletes, arrows move by 5 cm. The view above works as always" : !Sketcher.IsVisible ? InsideList is { IsVisible: true, SelectedIndex: LookAround } ? "Drag to look around, WASD or scroll to walk, double-click to go back to where you came in" : "Drag to orbit, right-drag or WASD to move, scroll to zoom, double-click to frame. To change the village, press Edit village"
            : "Right-drag or WASD moves the view, scroll zooms";
    }

    // ---------------------------------------------------------------- houses with rooms of one's own

    /// <summary>The house whose plan is open: its yard, and which building there.</summary>
    private (int Yard, int Building)? _planned;
    /// <summary>What the plan showed last, to tell somebody's undo from their drawing.</summary>
    private OwnHouse? _drawn;

    private void OpenPlan(int yard, int building)
    {
        if (_session.Village is not { } village || Yards(village).Of(yard) is not { } place || building >= place.Buildings.Count) return;
        string model = place.Buildings[building].Model;
        if (!OwnEditing.CanDraw(model)) { Status($"Only homes can have rooms of your own so far, and this is a {Planner.NameOf(model)}. You can still change its inner walls and furniture on the Rooms page."); return; }
        (_planned, _drawn) = ((yard, building), null);
        FloorPlan.IsVisible = false;
        OwnPlan.IsVisible = true;
        // One set of buttons at a time, and the view above is only for looking.
        Pick(null, null);
        Sketcher.IsVisible = Builder.IsVisible = DrawBar.IsVisible = false;
        ShowPlanPane(true);
        Builder.Select(yard, building);
        ShowPlan();
        // From the side its street was on when it was drawn, so that both pictures are the same way up.
        var area = place.Footprint(building, new(1));
        var house = OwnPlan.House;
        float yaw = area.Yaw + (house is not null && OwnHouses.IsName(model) ? OwnLayout.Read(house).ToBuilding.Quarters * MathF.PI / 2 : 0);
        var target = new System.Numerics.Vector3(area.Center.X, village.Plan.Terrain.HeightAt(area.Center) + 1.5f, area.Center.Y);
        Viewport.Look(target + new System.Numerics.Vector3(MathF.Sin(yaw) * 17, 15, MathF.Cos(yaw) * 17), target);
        ShowDrawing();
        OwnPlan.TakeKeys();
    }

    private void ClosePlan()
    {
        if (_planned is null) return;
        (_planned, _drawn) = (null, null);
        OwnPlan.IsVisible = false;
        Sketcher.IsVisible = Builder.IsVisible = DrawBar.IsVisible = EditButton.IsChecked == true;
        FloorPlan.IsVisible = true;
        ShowPlanPane(false);
        ShowDrawing();
        Viewport.Focus();
    }

    /// <summary>What stands where: as written down, or as on the screen.</summary>
    private Placements Yards(Village village) => _session.Recipe is { ByHand: true, AddHomes: false, Placed: { } placed } ? placed : Placements.Of(village.Plan);

    private void ShowPlan()
    {
        if (_planned is not var (yard, building) || _session.Village is not { } village) return;
        if (Yards(village).Of(yard) is not { } place || building >= place.Buildings.Count) { ClosePlan(); return; }
        var house = village.Drawing(_session.Recipe, place.Buildings[building].Model);
        if (house is null) { ClosePlan(); return; }
        if (house == _drawn) return;
        _drawn = house;
        OwnPlan.Show(house, _session.Recipe.OwnHouses.Of(house.Name) is null ? null : village.Plan.Catalog.Own(house));
    }

    private void ChangePlan((int Yard, int Building) place, OwnHouse house)
    {
        if (_session.Village is not { } village) return;
        if (!Settled()) { OwnPlan.Refuse("The village is still being built. Try that again in a moment."); return; }
        var (recipe, problem) = village.WithOwn(_session.Recipe, place.Yard, place.Building, house);
        if (recipe is null) { OwnPlan.Refuse(problem!); return; }
        // Also if nothing has changed for the village: the drawing on the paper may differ from what gets built.
        _drawn = null;
        _session.Replace(recipe);
        ShowPlan();
    }

    /// <summary>Makes place for a drawing under the view, or takes it away again.</summary>
    private void ShowPlanPane(bool open)
    {
        if (PlanPane.IsVisible == open) return;
        PlanPane.IsVisible = PlanSplitter.IsVisible = open;
        if (!open) _planRows = (Stage.RowDefinitions[0].Height, Stage.RowDefinitions[2].Height);
        (Stage.RowDefinitions[0].Height, Stage.RowDefinitions[2].Height) = open ? _planRows : (GridLength.Star, new GridLength(0));
    }

    // ---------------------------------------------------------------- rooms

    /// <summary>Puts the floor plan under the view, and shows a building that has one.</summary>
    private void OpenRooms(bool open)
    {
        if (open) EditButton.IsChecked = false;
        ShowPlanPane(open);
        if (!open || _session.Village is not { } village) return;
        var buildings = BuildingsWithRooms(village);
        if (!buildings.Contains(_shown) && buildings.Count > 0) ShownBox.SelectedItem = buildings[0];
        else if (InsideList.SelectedIndex == 0) InsideList.SelectedIndex = 2;
        else ShowRooms();
    }

    private static List<string> BuildingsWithRooms(Village village) => [.. village.Models.Where(m => m.Plan is { } p && InteriorPlan.Fits(p)).Select(m => m.Name)];

    private void ShowRooms()
    {
        // While a change is still being built, the floor plan is ahead of the village.
        if (!RoomsPage.IsVisible || _session.Village is not { } village || !village.Recipe.Interiors.Equals(_session.Recipe.Interiors)) return;
        int model = village.Models.ToList().FindIndex(m => m.Name == _shown);
        var reading = model < 0 ? null : village.RoomsOf(model);
        FloorPlan.Show(reading, village.Atlas);
        if (InsideList.SelectedIndex is >= 2 and < LookAround) FloorPlan.Storey = InsideList.SelectedIndex - 2;
        Rooms.Show(BuildingsWithRooms(village), reading is null ? null : _shown, reading is not null && village.Recipe.Interiors.Of(_shown) is not null);
    }

    // ---------------------------------------------------------------- display

    private void ShowRecipe()
    {
        var r = _session.Recipe;
        _updating = true;
        if (NameBox.Text != r.Name) NameBox.Text = r.Name;
        StyleList.SelectedIndex = BuildingStyle.All.ToList().FindIndex(s => s.Id == r.Style);
        SettlementList.SelectedIndex = (int)r.Settlement;
        LandmarkList.SelectedIndex = (int)r.Landmark;
        RichBox.IsChecked = r.Look == Look.Rich;
        FurnitureBox.IsChecked = r.StyleFurniture;
        RuinList.SelectedIndex = (int)r.RuinsIn;
        foreach (var (box, kind) in Sites) box.IsChecked = r.AncientKinds.HasFlag(kind);
        SmithyBox.IsChecked = r.Trades.HasFlag(Trades.Smithy);
        TavernBox.IsChecked = r.Trades.HasFlag(Trades.Tavern);
        WallList.SelectedIndex = (int)r.CityWall;
        CastleWallList.SelectedIndex = (int)r.CastleWall - 1;
        CastleWallRow.IsVisible = r.WantsCastle();
        PavingList.SelectedIndex = (int)r.Paving;
        DetailList.SelectedIndex = (int)r.Detail;
        HomeList.SelectedIndex = (int)r.HomeShape;
        Houses.Show(r.Designs, r.HomeShape == HomeShape.Drawn);
        (YardFenceList.SelectedIndex, FarmFenceList.SelectedIndex, ChapelFenceList.SelectedIndex) = ((int?)r.YardFence + 1 ?? 0, (int?)r.FarmFence + 1 ?? 0, (int?)r.ChapelFence + 1 ?? 0);
        ShapeList.SelectedIndex = (int)r.Shape;
        bool drawn = r.Shape == VillageShape.Drawn, fortress = r.Shape == VillageShape.Fortress;
        // A drawing has the streams that are in it.
        StreamBox.IsEnabled = !drawn && !fortress;
        StreamBox.IsChecked = drawn ? r.Sketch?.Of(SketchKind.Stream).Any() == true : r.Stream && !fortress;
        ToolTip.SetTip(StreamBox, drawn ? "Press Edit village to add a stream or take one away" : fortress ? "A fortress has a moat instead" : "With bridges, and a watermill instead of the windmill");
        bool lake = r.Shape is VillageShape.Shore or VillageShape.Grod or VillageShape.Port;
        SeaBox.IsEnabled = !drawn && !lake && !fortress;
        SeaBox.IsChecked = drawn ? r.Sketch?.Coast is not null : r.Sea && !fortress || lake;
        ToolTip.SetTip(SeaBox, drawn ? "Press Edit village to draw a coast, or to delete the one there is" : fortress ? "There is no room for a sea beside a fortress" : lake ? "This shape always lies by the water" : "A beach, piers and fishing boats on one side of the village");
        MoatBox.IsEnabled = fortress;
        MoatBox.IsChecked = fortress ? r.Moat : drawn && r.Sketch?.Of(SketchKind.Stream).Any(s => s.IsLoop) == true;
        ToolTip.SetTip(MoatBox, fortress ? "Water all around the outer wall, with a bridge to the gate" : "Comes with the fortress. In a drawing, end a stream where it starts");
        bool corbels = r.CityWall is CityWall.Ashlar or CityWall.Brick || r.WantsCastle() && r.CastleKind() is CityWall.Ashlar or CityWall.Brick;
        CorbelBox.IsEnabled = corbels;
        CorbelBox.IsChecked = corbels && r.Machicolations;
        ToolTip.SetTip(CorbelBox, corbels ? "Battlements that stand out on brackets, open to the ground between them, and small turrets hanging on the walls" : "Only on walls of dressed stone or brick");
        bool quay = r.Shape == VillageShape.Port || drawn && r.Sketch?.Quay is not null;
        LightBox.IsEnabled = quay;
        LightBox.IsChecked = quay && r.Lighthouse;
        ToolTip.SetTip(LightBox, quay ? "At the end of a stone mole beside the quay" : "Needs a quay: pick the port, or draw one along a coast");
        // These decide what the planner builds, and somebody else does that now.
        LandmarkList.IsEnabled = SmithyBox.IsEnabled = TavernBox.IsEnabled = !r.ByHand;
        foreach (var box in new Control[] { LandmarkList, SmithyBox, TavernBox }) ToolTip.SetShowOnDisabled(box, true);
        ToolTip.SetTip(LandmarkList, r.ByHand ? "You decide what stands where: press Edit village to place one" : null);
        if (drawn) ShowSketch();
        SeedBox.Value = r.Seed;
        UndoButton.IsEnabled = _session.CanUndo;
        RedoButton.IsEnabled = _session.CanRedo;
        Title = $"{(r == _session.Saved ? "" : "• ")}{r.Name} - BadVillages";
        _updating = false;
        _mapDelay.Stop();
        _mapDelay.Start();
        BusyText.IsVisible = _session.Busy;
    }

    private void ShowVillage()
    {
        BusyText.IsVisible = _session.Busy;
        if (_session.Village is not { } village || village == _onScreen) return;
        // Somebody standing in a room they are changing stays where they are.
        _roomsOnly = _onScreen?.SameOutside(village.Recipe) == true;
        _onScreen = village;
        ShowSketch();
        _updating = true;
        var names = new List<string> { "Whole village" };
        names.AddRange(village.Models.Select(m => m.Name));
        ShownBox.ItemsSource = names;
        int index = _shown == "" ? 0 : names.IndexOf(_shown);
        if (index < 0) (index, _shown) = (0, ""); // that model is gone, for example another style's fence
        ShownBox.SelectedIndex = index;
        _updating = false;
        NoteText.Text = string.Join("  ", village.Notes);
        NoteText.IsVisible = village.Notes.Count > 0;
        // The camera stays put between edits, unless the land itself changed size.
        ShowScene(_shown == "" && _framedSize != village.Recipe.Size);
        _roomsOnly = false;
    }

    /// <summary>The last way to look into a building. The storeys come before it, from index 2 on.</summary>
    private const int LookAround = 6;

    private void ShowScene(bool frame)
    {
        if (_session.Village is not { } village) return;
        int model = _shown == "" ? -1 : village.Models.ToList().FindIndex(m => m.Name == _shown);
        var interior = model < 0 ? null : village.InteriorOf(model);
        InsideList.IsVisible = interior is not null;
        for (int storey = 1; storey < LookAround - 2; storey++) ((ListBoxItem)InsideList.Items[2 + storey]!).IsVisible = interior?.RoofLevel > storey;
        if (InsideList.SelectedIndex is > 2 and < LookAround && interior?.RoofLevel <= InsideList.SelectedIndex - 2) { _updating = true; InsideList.SelectedIndex = 2; _updating = false; }
        int inside = interior is null ? 0 : InsideList.SelectedIndex;
        Viewport.Show(model < 0 ? ViewScene.Of(village) : inside == 0 ? ViewScene.Of(village, model) : ViewScene.Inside(village, model, inside is >= 2 and < LookAround ? inside - 2 : interior!.RoofLevel), frame);
        if (inside == LookAround && !_roomsOnly)
        {
            // Another house has its walls elsewhere, so step into it anew.
            var (eye, target) = Cameras.Indoors(interior!);
            Viewport.Stand(eye, target);
        }
        else if (inside > 1 && frame)
        {
            var (eye, target) = Cameras.Around(Viewport.Scene!, 0.35f, 0.95f, 1.3f);
            Viewport.Look(eye, target);
        }
        _framedSize = model < 0 ? village.Recipe.Size : 0;
        ViewButtons.IsVisible = model < 0;
        // The rest are always there; these would only crowd the bar.
        foreach (var button in ViewButtons.Children) button.IsVisible = button.Tag switch { "harbour" => village.Plan.Sea is not null, "quay" => village.Plan.Quay is not null, "castle" => village.Plan.Castle is not null, "garrison" => village.Plan.Garrisons.Count > 0, "entrance" => village.Plan.Catalog.Find("StreetGate") is not null, "walkway" => village.Plan.Catalog.Find("WallLanding") is not null, _ => true };
        AnimateBox.IsVisible = model < 0 || village.Models[model].Name.Contains("mill", StringComparison.OrdinalIgnoreCase);
        ShowDrawing();
        ShowCost();
        ShowRooms();
    }

    private void ShowCost()
    {
        if (_session.Village is not { } village) return;
        int level = Math.Max(LevelList.SelectedIndex - 1, 0);
        if (_shown != "" && village.Models.FirstOrDefault(m => m.Name == _shown) is { } model)
        {
            if (InsideList is { IsVisible: true, SelectedIndex: > 0 } && village.InteriorOf(village.Models.ToList().IndexOf(model)) is { } interior)
            {
                var plan = interior.Plan;
                CostText.Text = $"{model.Name}, to walk into: {interior.Triangles:N0} triangles  ·  {interior.Parts.Count + interior.Doors.Count + plan.Furnishings.Select(f => f.Model).Distinct().Count()} draw calls if the engine batches copies  ·  1 material  ·  {string.Join(", ", plan.Rooms.GroupBy(r => r.Use).Select(g => g.Count() > 1 ? $"{g.Count()} {(g.Key == RoomUse.Pantry ? "pantries" : InteriorReading.Name(g.Key) + "s")}" : InteriorReading.Name(g.Key)))}";
                return;
            }
            var used = village.Instances.Count(i => village.Models[i.Model] == model);
            CostText.Text = $"{model.Name}: {string.Join(" / ", model.Lods.Select(l => $"{l.Mesh.TriangleCount:N0}"))} triangles by level  ·  1 material  ·  {(used == 0 ? "not used in this village" : $"used {used:N0} time{(used == 1 ? "" : "s")}")}";
            return;
        }
        var cost = village.Cost(level);
        CostText.Text = $"LOD{level} everywhere: {cost.Triangles:N0} triangles, {cost.GroundTriangles:N0} of them ground  ·  {cost.Batches} draw calls if the engine batches copies, {cost.Objects:N0} if not  ·  {(village.Water.TriangleCount > 0 ? 3 : 2)} materials  ·  {village.Plan.Households} homes, {village.Plan.Buildings.Count} buildings";
    }

    /// <summary>Little maps of what other seeds give with the current settings.</summary>
    private async void RefreshMaps(bool newSeeds)
    {
        int run = ++_mapRun;
        var recipe = _session.Recipe;
        for (int i = 0; i < _mapSeeds.Length; i++)
        {
            if (newSeeds) _mapSeeds[i] = (ulong)Random.Shared.Next(1, 1_000_000);
            ulong seed = _mapSeeds[i];
            Core.Image image;
            // A suggestion is not worth an error message. The village itself reports its own.
            try { image = await Task.Run(() => MapPainter.Paint(Planner.Plan(recipe with { Seed = seed }), 108)); }
            catch (Exception) { if (run != _mapRun) return; continue; }
            if (run != _mapRun) return;
            _maps[i].Picture.Source = ToBitmap(image);
            ToolTip.SetTip(_maps[i].Button, $"Seed {seed}");
        }
    }

    internal static WriteableBitmap ToBitmap(Core.Image image, AlphaFormat alpha = AlphaFormat.Opaque)
    {
        var bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Rgba8888, alpha);
        using var target = bitmap.Lock();
        for (int y = 0; y < image.Height; y++) Marshal.Copy(image.Pixels, y * image.Width * 4, target.Address + y * target.RowBytes, image.Width * 4);
        return bitmap;
    }

    private void Status(string text)
    {
        StatusText.Text = text;
        StatusText.IsVisible = true;
        DispatcherTimer.RunOnce(() => { if (StatusText.Text == text) StatusText.IsVisible = false; }, TimeSpan.FromSeconds(10));
    }

    // ---------------------------------------------------------------- files

    private static bool IsUserError(Exception e) => e is IOException or UnauthorizedAccessException or ArgumentException or FormatException or System.Text.Json.JsonException;

    private async Task Guard(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) when (IsUserError(e)) { Status(e.Message); }
    }

    private void Remember(string? file) => _folder = file is null ? _folder : Path.GetDirectoryName(Path.GetFullPath(file)) ?? _folder;

    private async Task<IStorageFolder?> StartFolder() => _folder is null ? null : await StorageProvider.TryGetFolderFromPathAsync(_folder);

    private async Task Open()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open recipe", SuggestedStartLocation = await StartFolder(), FileTypeFilter = [RecipeType] });
        if (files.Count == 0) return;
        if (files[0].TryGetLocalPath() is { } path) { _session.Open(VillageRecipe.Load(path)); Remember(path); return; }
        await using var stream = await files[0].OpenReadAsync();
        using var reader = new StreamReader(stream);
        _session.Open(VillageRecipe.FromJson(await reader.ReadToEndAsync()));
    }

    private async Task Save()
    {
        var recipe = _session.Recipe;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Save recipe", SuggestedStartLocation = await StartFolder(), SuggestedFileName = Exporter.FileName(recipe.Name) + ".village.json", FileTypeChoices = [RecipeType] });
        if (file is null) return;
        await using (var stream = await file.OpenWriteAsync())
        {
            stream.SetLength(0);
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(file.TryGetLocalPath() is { } path ? recipe.ToJson(Path.GetDirectoryName(path)!) : recipe.ToJson());
        }
        Remember(file.TryGetLocalPath());
        _session.MarkSaved(recipe);
        Status($"Saved {file.Name}");
    }

    private async Task<string?> PickPicture()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a picture", SuggestedStartLocation = _pictures is null ? await StartFolder() : await StorageProvider.TryGetFolderFromPathAsync(_pictures),
            FileTypeFilter = [new("Pictures") { Patterns = [.. Picture.Extensions.Select(e => "*" + e)] }],
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return null;
        _pictures = Path.GetDirectoryName(path);
        if (await Task.Run(() => Picture.Get(path).Problem) is not { } problem) return path;
        Status($"{files[0].Name} cannot be used: {problem}");
        return null;
    }

    private async Task SaveTexture(Material material)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save texture", SuggestedStartLocation = await StartFolder(), SuggestedFileName = material.Pattern.ToString().ToLowerInvariant() + ".png", DefaultExtension = "png",
            FileTypeChoices = [new("PNG picture") { Patterns = ["*.png"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        var written = await Task.Run(() => Exporter.WriteTexture(material, Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path)));
        Remember(path);
        Status($"Saved {string.Join(" and ", written.Select(Path.GetFileName))}. It repeats every {Patterns.TileMetres(material).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} m");
    }

    private (CheckBox Box, AncientKinds Kind)[] Sites => [(AbbeyBox, AncientKinds.Abbey), (TempleBox, AncientKinds.Temple), (RotundaBox, AncientKinds.Rotunda), (CircleBox, AncientKinds.StoneCircle), (PyramidBox, AncientKinds.Pyramid)];

    private async Task Export()
    {
        bool modelsOnly = ModelsOnlyOption.IsChecked == true, ground = GroundBox.IsChecked == true;
        int which = ModelsBox.SelectedIndex;
        bool inside = InteriorsBox.IsChecked == true, slots = SlotsBox.IsChecked == true, kit = KitBox.IsChecked == true;
        if (modelsOnly && which == 0 && !inside && !kit) which = 1;
        if (which == 3 && _shown == "") { Status("Pick a model above the 3D view first, then export \"The one shown\"."); return; }
        var layout = MergedOption.IsChecked == true ? VillageLayout.Merged : VillageLayout.Instanced;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a folder for the GLB files", SuggestedStartLocation = await StartFolder() });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } folder) return;
        _folder = folder;
        var recipe = _session.Recipe;
        string shown = _shown;
        Status("Exporting…");
        var written = await Task.Run(() =>
        {
            // Generated again on purpose: the view may still be catching up with the last edit.
            var village = Village.Generate(recipe);
            var files = modelsOnly ? [] : Exporter.WriteVillage(village, folder, recipe.Name, layout, ground);
            var models = Enumerable.Range(0, village.Models.Count).Where(i => which == 2 || (which == 1 && village.Models[i].Kind == ModelKind.Building) || (which == 3 && village.Models[i].Name == shown)).ToList();
            string folderForModels = modelsOnly ? folder : Path.Combine(folder, "models");
            if (models.Count > 0) files.AddRange(Exporter.WriteModels(village, folderForModels, models));
            if (inside) files.AddRange(Exporter.WriteInteriors(village, folderForModels, which == 3 ? models : Enumerable.Range(0, village.Models.Count), slots));
            if (kit) files.AddRange(Exporter.WriteModels(village, Path.Combine(folder, "ruin-kit"), [.. AbbeyKit.Names.Select(village.Plan.Catalog.Piece)]));
            return files.Distinct().ToList();
        });
        Status($"Exported {written.Count} files to {folder}");
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        e.Handled = true;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (e.Key)
        {
            case Key.Z when shift: _session.Redo(); break;
            case Key.Z: Undo(); break;
            case Key.Y: _session.Redo(); break;
            case Key.R when shift: _session.Surprise(); break;
            case Key.R: Shuffle(); break;
            case Key.O: await Guard(Open); break;
            case Key.S: await Guard(Save); break;
            case Key.E: await Guard(Export); break;
            default: e.Handled = false; break;
        }
    }

    /// <summary>Asks once before unsaved settings are lost.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closing || _session.Recipe == _session.Saved || !_session.CanUndo || e.CloseReason == WindowCloseReason.OSShutdown) return;
        e.Cancel = true;
        var save = new Button { Content = "Save recipe", Classes = { "primary" } };
        var drop = new Button { Content = "Close without saving" };
        var stay = new Button { Content = "Keep editing" };
        var dialog = new Window
        {
            Title = "Unsaved recipe", SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background,
            Content = new StackPanel
            {
                Margin = new Thickness(20), Spacing = 16,
                Children = { new TextBlock { Text = "This village's recipe is not saved." }, new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { save, drop, stay } } },
            },
        };
        save.Click += async (_, _) => { dialog.Close(); await Guard(Save); if (_session.Recipe == _session.Saved) { _closing = true; Close(); } };
        drop.Click += (_, _) => { dialog.Close(); _closing = true; Close(); };
        stay.Click += (_, _) => dialog.Close();
        _ = dialog.ShowDialog(this);
    }
}
