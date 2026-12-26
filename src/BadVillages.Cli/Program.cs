using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using BadVillages.Cli;
using BadVillages.Core;
using BadVillages.Rendering;

CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
try { return Run(args); }
catch (Exception e) when (e is ArgumentException or FormatException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

static int Run(string[] args)
{
    if (args.Length == 0 || args[0] is "help" or "--help" or "-h") { Help(); return 0; }
    string command = args[0];
    var options = Options(args[1..]);
    if (command == "texture") { SaveTexture(options); return 0; }
    string Take(string key, string fallback) => options.Remove(key, out var value) ? value : fallback;

    var recipe = options.Remove("recipe", out var file) ? VillageRecipe.Load(file) : new VillageRecipe();
    // First, because it moves the settings that are given one by one below.
    if (options.Remove("settlement", out var place)) recipe = recipe.As(Enum.TryParse<Settlement>(place, true, out var size_) && Enum.IsDefined(size_) ? size_ : throw new FormatException($"--settlement is one of: {string.Join(", ", Enum.GetNames<Settlement>()).ToLowerInvariant()}."));
    if (options.Remove("name", out var name)) recipe = recipe with { Name = name };
    if (options.Remove("style", out var style)) recipe = recipe with { Style = style };
    if (options.Remove("seed", out var seed)) recipe = recipe with { Seed = ulong.TryParse(seed, out ulong s) ? s : throw new FormatException($"--seed needs a whole number, not '{seed}'.") };
    if (options.Remove("look", out var look)) recipe = recipe with { Look = Enum.TryParse<Look>(look, true, out var painted) && Enum.IsDefined(painted) ? painted : throw new FormatException($"--look is one of: {string.Join(", ", Enum.GetNames<Look>()).ToLowerInvariant()}.") };
    if (options.Remove("landmark", out var landmark)) recipe = recipe with { Landmark = Enum.TryParse<Landmark>(landmark, true, out var l) && Enum.IsDefined(l) ? l : throw new FormatException($"--landmark is one of: {string.Join(", ", Enum.GetNames<Landmark>()).ToLowerInvariant()}.") };
    if (options.Remove("shape", out var shape)) recipe = recipe.Shaped(Enum.TryParse<VillageShape>(shape, true, out var kindOfShape) && Enum.IsDefined(kindOfShape) ? kindOfShape : throw new FormatException($"--shape is one of: {string.Join(", ", Enum.GetNames<VillageShape>()).ToLowerInvariant()}."));
    if (options.Remove("trades", out var trades)) recipe = recipe with { Trades = Enum.TryParse<Trades>(trades, true, out var t) && (t & ~Trades.All) == 0 ? t : throw new FormatException("--trades is none, all, or a list like smithy,tavern.") };
    if (options.Remove("citywall", out var fort)) recipe = recipe with { CityWall = Enum.TryParse<CityWall>(fort, true, out var built) && Enum.IsDefined(built) ? built : throw new FormatException($"--citywall is one of: {string.Join(", ", Enum.GetNames<CityWall>()).ToLowerInvariant()}.") };
    if (options.Remove("castlewall", out var keep)) recipe = recipe with { CastleWall = Enum.TryParse<CityWall>(keep, true, out var strong) && Enum.IsDefined(strong) && strong != CityWall.None ? strong : throw new FormatException($"--castlewall is one of: {string.Join(", ", Enum.GetNames<CityWall>().Skip(1)).ToLowerInvariant()}.") };
    if (options.Remove("detail", out var detail)) recipe = recipe with { Detail = Enum.TryParse<HouseDetail>(detail, true, out var how) && Enum.IsDefined(how) ? how : throw new FormatException($"--detail is one of: {string.Join(", ", Enum.GetNames<HouseDetail>()).ToLowerInvariant()}.") };
    if (options.Remove("houses", out var homes)) recipe = recipe with { HomeShape = Enum.TryParse<HomeShape>(homes, true, out var plan) && Enum.IsDefined(plan) ? plan : throw new FormatException($"--houses is one of: {string.Join(", ", Enum.GetNames<HomeShape>()).ToLowerInvariant()}.") };
    foreach (var (key, set) in new (string, Func<VillageRecipe, FenceKind?, VillageRecipe>)[] { ("yardfence", (r, k) => r with { YardFence = k }), ("farmfence", (r, k) => r with { FarmFence = k }), ("chapelfence", (r, k) => r with { ChapelFence = k }) })
        if (options.Remove(key, out var fence)) recipe = set(recipe, fence == "style" ? null : Enum.TryParse<FenceKind>(fence, true, out var chosen) && Enum.IsDefined(chosen) ? chosen : throw new FormatException($"--{key} is style or one of: {string.Join(", ", Enum.GetNames<FenceKind>()).ToLowerInvariant()}."));
    if (options.Remove("streets", out var paving)) recipe = recipe with { Paving = Enum.TryParse<StreetPaving>(paving, true, out var cover) && Enum.IsDefined(cover) ? cover : throw new FormatException($"--streets is one of: {string.Join(", ", Enum.GetNames<StreetPaving>()).ToLowerInvariant()}.") };
    if (options.Remove("stream", out var stream)) recipe = recipe with { Stream = stream is "yes" or "no" ? stream == "yes" : throw new FormatException("--stream is yes or no.") };
    if (options.Remove("sea", out var sea)) recipe = recipe with { Sea = sea is "yes" or "no" ? sea == "yes" : throw new FormatException("--sea is yes or no.") };
    if (options.Remove("moat", out var moat)) recipe = recipe with { Moat = moat is "yes" or "no" ? moat == "yes" : throw new FormatException("--moat is yes or no.") };
    if (options.Remove("machicolations", out var corbels)) recipe = recipe with { Machicolations = corbels is "yes" or "no" ? corbels == "yes" : throw new FormatException("--machicolations is yes or no.") };
    if (options.Remove("stylefurniture", out var pieces)) recipe = recipe with { StyleFurniture = pieces is "yes" or "no" ? pieces == "yes" : throw new FormatException("--stylefurniture is yes or no.") };
    if (options.Remove("ruinsin", out var fallen)) recipe = recipe with { RuinsIn = Enum.TryParse<RuinPlace>(fallen, true, out var where) && Enum.IsDefined(where) ? where : throw new FormatException("--ruinsin is everywhere, castle or village.") };
    if (options.Remove("ancientkinds", out var sites)) recipe = recipe with { AncientKinds = Enum.TryParse<AncientKinds>(sites, true, out var old) && (old & ~AncientKinds.All) == 0 ? old : throw new FormatException("--ancientkinds is all, or a list like abbey,temple of: temple, rotunda, stonecircle, pyramid, abbey.") };
    if (options.Remove("lighthouse", out var light)) recipe = recipe with { Lighthouse = light is "yes" or "no" ? light == "yes" : throw new FormatException("--lighthouse is yes or no.") };
    foreach (var p in VillageParameters.All)
        if (options.Remove(p.Key, out var value))
            recipe = p.With(recipe, float.TryParse(value, out float v) ? v : throw new FormatException($"--{p.Key} needs a number like 2.5, not '{value}'."));
    foreach (var surface in Materials.Surfaces)
        if (options.Remove(surface.ToString().ToLowerInvariant(), out var material))
            recipe = recipe with { Materials = Materials.With(recipe.Materials, surface, material == "style" ? null : Material.Parse(material)) };
    recipe = recipe.Checked();

    string folder = Take("out", "out"), views = Take("views", string.Join(',', Cameras.Names)), size = Take("size-px", "1600x900"), level = Take("lod", "-1"), mode = Take("mode", "shaded"),
        layout = Take("layout", "instanced"), models = Take("models", "none"), textures = Take("textures", ""), ground = Take("ground", "yes"), landFile = Take("land", ""), interiors = Take("interiors", "no");
    if (options.Count > 0) throw new ArgumentException($"Unknown option --{options.Keys.First()}. Run 'badvillages help'.");
    int textureSize = 0;
    if (textures != "" && (!int.TryParse(textures, out textureSize) || textureSize is not (512 or 1024 or 2048 or 4096))) throw new ArgumentException("--textures is 512, 1024, 2048 or 4096.");

    if (interiors is not ("yes" or "no" or "slots")) throw new ArgumentException("--interiors is yes, no or slots.");

    var clock = Stopwatch.StartNew();
    var village = Village.Generate(recipe, textureSize, landFile == "" ? null : Land.Load(landFile));
    Console.WriteLine($"{recipe.Name}, seed {recipe.Seed}, {recipe.Style}: generated in {clock.ElapsedMilliseconds} ms");
    foreach (var note in village.Notes) Console.WriteLine("  Note: " + note);
    switch (command)
    {
        case "stats": Stats(village); return 0;
        case "export":
            var kind = Enum.TryParse<VillageLayout>(layout, true, out var parsed) && Enum.IsDefined(parsed) ? parsed : throw new ArgumentException("--layout is instanced or merged.");
            var files = Exporter.WriteVillage(village, folder, recipe.Name, kind, ground != "no");
            var chosen = models switch
            {
                "none" => [],
                "all" => Enumerable.Range(0, village.Models.Count),
                "buildings" => Enumerable.Range(0, village.Models.Count).Where(i => village.Models[i].Kind == ModelKind.Building),
                _ => models.Split(',').Select(n => village.Models.ToList().FindIndex(m => m.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i ? i
                    : throw new ArgumentException($"No model '{n}'. Available: {string.Join(", ", village.Models.Select(m => m.Name))}.")),
            };
            if (landFile != "") files.AddRange(Exporter.WriteLand(village, folder, recipe.Name));
            if (models != "none") files.AddRange(Exporter.WriteModels(village, Path.Combine(folder, "models"), chosen));
            if (interiors != "no") files.AddRange(Exporter.WriteInteriors(village, Path.Combine(folder, "models"), models == "none" ? Enumerable.Range(0, village.Models.Count) : chosen, interiors == "slots"));
            files = [.. files.Distinct()];
            Stats(village);
            Console.WriteLine($"Wrote {files.Count} files, {files.Sum(f => new FileInfo(f).Length) / 1e6:0.0} MB, to {Path.GetFullPath(folder)}");
            return 0;
        case "kit":
            var parts = AbbeyKit.Names.Select(village.Plan.Catalog.Piece).ToList();
            var made = Exporter.WriteModels(village, folder, parts);
            foreach (int piece in parts) Console.WriteLine($"    {village.Models[piece].Name,-20} {string.Join(" / ", village.Models[piece].Lods.Select(l => l.Mesh.TriangleCount))}");
            Console.WriteLine($"Wrote {parts.Count} parts, {made.Count} files, {made.Sum(f => new FileInfo(f).Length) / 1e6:0.0} MB, to {Path.GetFullPath(folder)}");
            return 0;
        case "render":
            Render(village, folder, views, size, int.Parse(level), Enum.Parse<ViewMode>(mode, true));
            return 0;
        case "sheet":
            Sheet(village, folder);
            return 0;
        default: throw new ArgumentException($"Unknown command '{command}'. Run 'badvillages help'.");
    }
}

// A surface on its own, for use anywhere.
static void SaveTexture(Dictionary<string, string> options)
{
    if (!options.Remove("material", out var text)) throw new ArgumentException("texture needs --material, for example bricks or \"planks,color=#805030,wear=0.8\".");
    var material = Material.Parse(text);
    if (material.File is { } file && Picture.Get(file).Problem is { } problem) throw new ArgumentException($"{Path.GetFileName(file)}: {problem}");
    int size = options.Remove("textures", out var pixels) ? int.TryParse(pixels, out int n) && n is 512 or 1024 or 2048 or 4096 ? n : throw new ArgumentException("--textures is 512, 1024, 2048 or 4096.") : 1024;
    string folder = options.Remove("out", out var given) ? given : "out", name = Exporter.FileName(options.Remove("name", out var called) ? called : material.Pattern.ToString().ToLowerInvariant());
    if (options.Count > 0) throw new ArgumentException($"Unknown option --{options.Keys.First()}. Run 'badvillages help'.");
    foreach (string path in Exporter.WriteTexture(material, folder, name, size)) Console.WriteLine("  " + path);
    Console.WriteLine($"  It repeats every {Patterns.TileMetres(material):0.##} m.");
}

static void Stats(Village village)
{
    Console.WriteLine($"  {village.Plan.Households} homes, {village.Plan.Buildings.Count} buildings, {village.Instances.Count} objects from {village.Instances.Select(i => i.Model).Distinct().Count()} meshes, {(village.Water.TriangleCount > 0 ? 3 : 2)} materials");
    for (int level = 0; level < 3; level++)
    {
        var c = village.Cost(level);
        Console.WriteLine($"  LOD{level}: {c.Triangles,7:N0} triangles ({c.GroundTriangles:N0} of them ground), {c.Batches} draw calls instanced, {Exporter.Chunks(village, level).Count + (village.Water.TriangleCount > 0 ? 2 : 1)} merged, {c.Objects} with neither");
    }
    foreach (var m in village.Instances.GroupBy(i => i.Model).OrderByDescending(g => g.Count() * village.Models[g.Key].Lods[0].Mesh.TriangleCount))
    {
        var model = village.Models[m.Key];
        Console.WriteLine($"    {model.Name,-16} x{m.Count(),-4} {string.Join(" / ", model.Lods.Select(l => l.Mesh.TriangleCount))}");
    }
}

static void Render(Village village, string folder, string views, string size, int level, ViewMode mode)
{
    var parts = size.Split('x');
    if (parts.Length != 2 || !int.TryParse(parts[0], out int width) || !int.TryParse(parts[1], out int height) || width < 16 || height < 16) throw new ArgumentException("--size-px looks like 1600x900.");
    Directory.CreateDirectory(folder);
    using var camera = new Snapshot();
    foreach (var name in views.Split(','))
    {
        // A model's name works as a view too, and a building's inside with a word behind it.
        var words = name.Split(':');
        if (AbbeyKit.Names.FirstOrDefault(n => ("Abbey" + n).Equals(words[0], StringComparison.OrdinalIgnoreCase)) is { } part) village.Plan.Catalog.Piece(part);
        int model = village.Models.ToList().FindIndex(m => m.Name.Equals(words[0], StringComparison.OrdinalIgnoreCase));
        ViewScene scene;
        Vector3 eye, target;
        if (words.Length > 1)
        {
            var interior = (model >= 0 ? village.InteriorOf(model) : null) ?? throw new ArgumentException($"'{words[0]}' has no inside to show.");
            int upTo = words[1] switch { "open" or "indoors" => interior.RoofLevel, "ground" => 0, "upper" => interior.RoofLevel - 1, var n when int.TryParse(n, out int storey) && storey >= 0 && storey < interior.RoofLevel => storey, _ => throw new ArgumentException($"'{words[1]}' is not one of: open, ground, upper, indoors.") };
            scene = ViewScene.Inside(village, model, upTo);
            (eye, target) = words[1] == "indoors" ? Cameras.Indoors(interior) : words[1] == "open" ? Cameras.Around(scene, 0.4f, 0.25f) : Cameras.Around(scene, 0.35f, 0.95f, 1.25f);
        }
        else
        {
            scene = model >= 0 ? ViewScene.Of(village, model) : ViewScene.Of(village);
            (eye, target) = model >= 0 ? Cameras.Around(scene, 0.65f, 0.3f) : Cameras.Get(village, name);
        }
        camera.Show(scene);
        var (picture, stats) = camera.Take(eye, target, width, height, mode, level);
        string path = Path.Combine(folder, $"{Exporter.FileName(village.Recipe.Name)}_{name.Replace(':', '-')}.png");
        File.WriteAllBytes(path, picture.ToPng());
        Console.WriteLine($"  {path}: {stats.Triangles:N0} triangles, {stats.DrawCalls} draw calls, {stats.Objects} objects");
    }
}

// Every model at every level on one picture, plus the atlas.
static void Sheet(Village village, string folder)
{
    const int cell = 300;
    Directory.CreateDirectory(folder);
    File.WriteAllBytes(Path.Combine(folder, $"{village.Recipe.Style}_atlas.png"), village.Atlas.ToPng());
    if (village.AtlasNormal is { } normal) File.WriteAllBytes(Path.Combine(folder, $"{village.Recipe.Style}_atlas_normal.png"), normal.ToPng());
    var models = village.Models.Select((m, i) => (Model: m, Index: i)).Where(m => m.Model.Kind != ModelKind.Part || m.Model.Name is "Steps4" or "Ramp3" or "WindmillSails" or "WaterWheel" or "Bridge1").ToList();
    using var camera = new Snapshot();
    const int across = 4;
    var sheet = new Image(cell * 3 * across, cell * ((models.Count + across - 1) / across));
    for (int n = 0; n < models.Count; n++)
    {
        var scene = ViewScene.Of(village, models[n].Index);
        camera.Show(scene);
        var (eye, target) = Cameras.Around(scene, 0.65f, 0.3f, 1.1f);
        for (int level = 0; level < 3; level++)
        {
            var (picture, _) = camera.Take(eye, target, cell, cell, ViewMode.Shaded, level);
            int left = (n % across * 3 + level) * cell, top = n / across * cell;
            for (int y = 0; y < cell; y++) Array.Copy(picture.Pixels, y * cell * 4, sheet.Pixels, ((top + y) * sheet.Width + left) * 4, cell * 4);
        }
    }
    File.WriteAllBytes(Path.Combine(folder, $"{village.Recipe.Style}_models.png"), sheet.ToPng());
    Console.WriteLine($"  Models, left to right and down: {string.Join(", ", models.Select(m => m.Model.Name))}");
}

static Dictionary<string, string> Options(string[] args)
{
    var result = new Dictionary<string, string>();
    for (int i = 0; i < args.Length; i += 2)
    {
        if (!args[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Expected an option like --seed, not '{args[i]}'.");
        if (i + 1 >= args.Length) throw new ArgumentException($"{args[i]} needs a value.");
        result[args[i][2..]] = args[i + 1];
    }
    return result;
}

static void Help()
{
    Console.WriteLine($"""
        badvillages <command> [options]

          stats    Triangles, draw calls and models
          export   GLB files, layout and recipe.  --layout instanced|merged  --models none|buildings|all|HouseA,Well  --ground yes|no
                   --textures 512|1024|2048|4096 is the size of the atlas; without it, 2048 for the rich look and 1024 for the simple one
                   --interiors yes adds a <Model>_inside.glb to walk into for every building (or only the ones named with --models);
           --interiors slots leaves furniture and fires out, but keeps their nodes, which say what belongs there
                   --land heights.r32 builds on existing ground (a square of 32-bit floats); the graded heights, a ground picture and a clearing map come back with the village
          render   PNG pictures.  --views {string.Join(',', Cameras.Names)},HouseA,HouseA:ground  --size-px 1600x900  --lod 0  --mode shaded|wireframe|levels
          sheet    Every model at every level of detail, and the texture atlas

          kit      Pieces of a ruined abbey to build with by hand, a GLB for each: arches, walls, columns, steps, paving, rubble
          texture  A generated surface as a colour picture and a normal map that repeat.  --material bricks,color=#a05040  --textures 1024

                   A building's inside: HouseA:open, HouseA:ground and HouseA:upper (or Keep:1, Keep:2) without what is above, HouseA:indoors from within

        Every command takes --out <folder>, --recipe <file>, --name, --seed, --settlement hamlet|village|town, --style {string.Join('|', BuildingStyle.All.Select(s => s.Id))}, --look rich|simple, --landmark none|chapel|windmill|both, --trades none|smithy|tavern|all, --citywall {string.Join('|', Enum.GetNames<CityWall>()).ToLowerInvariant()}, --castlewall {string.Join('|', Enum.GetNames<CityWall>().Skip(1)).ToLowerInvariant()}, --detail {string.Join('|', Enum.GetNames<HouseDetail>()).ToLowerInvariant()}, --houses {string.Join('|', Enum.GetNames<HomeShape>()).ToLowerInvariant()},
        --yardfence, --farmfence, --chapelfence style|{string.Join('|', Enum.GetNames<FenceKind>()).ToLowerInvariant()},
        --shape street|crossroads|ring|longgreen|market|shore|grod|port|castle|fortress|drawn (drawn takes the lines from the recipe file), --streets usual|earth|cobbles|logs, --stream yes|no, --sea yes|no (shore, grod and port always have one), --lighthouse yes|no (only beside a quay), --moat yes|no (only around a fortress), --machicolations yes|no (on walls of ashlar and brick), --stylefurniture yes|no (or the same in every style), --ruinsin everywhere|castle|village (which part --ruins and --decay are about), --ancientkinds all, or a list of temple,rotunda,stonecircle,pyramid,abbey, and:

        """);
    Console.WriteLine($"""
          --{string.Join(", --", Materials.Surfaces.Select(s => s.ToString().ToLowerInvariant()))}
                       A surface of your own: a picture ("wall.jpg,metres=3") or one of {string.Join(", ", Patterns.All.Select(p => p.Kind.ToString().ToLowerInvariant()))}.
                       Behind a comma: color=#rrggbb, joint=#rrggbb, size=1.5, relief=1, wear=0.5, turned=yes, seed=7. "style" goes back to the style's own.

        """);
    foreach (var p in VillageParameters.All) Console.WriteLine($"  --{p.Key,-11} {p.Min,5} to {p.Max,-5} {p.Label}. {p.Help}");
}
