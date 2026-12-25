using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BadVillages.Core;

public enum VillageLayout
{
    /// <summary>One node per object, copies share their mesh. Best when the engine batches copies, and easy to edit.</summary>
    Instanced,
    /// <summary>Everything baked into square chunks: few draw calls anywhere, but larger files and no moving parts.</summary>
    Merged,
}

public static class Exporter
{
    public const float ChunkSize = 50;

    /// <summary>
    /// The whole village: one GLB per level of detail, the layout as JSON, and the recipe. With the rich look also what
    /// an engine needs to draw the ground up close, which GLB has no way to say: see docs/ground.md.
    /// </summary>
    public static List<string> WriteVillage(Village village, string folder, string name, VillageLayout layout, bool ground = true)
    {
        name = FileName(name);
        Directory.CreateDirectory(folder);
        var files = new List<string>();
        var own = village.Recipe.Materials;
        for (int level = 0; level < village.Ground.Count; level++)
            Write($"{name}_LOD{level}.glb", layout == VillageLayout.Instanced ? Instanced(village, name, level, ground) : Merged(village, name, level, ground));
        if (ground && village.Recipe.Look == Look.Rich)
        {
            if (village.Plan.Paved)
            {
                var (earth, paving) = GroundPainter.Split(village.GroundTexture);
                Write($"{name}_ground_earth.png", earth.ToPng());
                Write($"{name}_ground_paving.png", paving.ToPng());
                Detail(Surface.Paving);
            }
            else Write($"{name}_ground_earth.png", village.GroundTexture.AlphaAsGrey().ToPng());
            Detail(Surface.Grass);
            Detail(Surface.Earth);
        }
        Write($"{name}.layout.json", System.Text.Encoding.UTF8.GetBytes(LayoutJson(village)));
        Write($"{name}.village.json", System.Text.Encoding.UTF8.GetBytes((village.Recipe with { Materials = TakePictures() }).ToJson()));
        return files;

        // The usual tiles are the same for every village. One of its own carries its name, so that others can share the folder.
        void Detail(Surface surface) => Write($"{(own?.Usable(surface) is null ? "" : name + "_")}ground_{surface.ToString().ToLowerInvariant()}_detail.png", GroundDetail.For(surface, own).ToPng());

        // Pictures come along, so that the recipe works wherever the folder ends up.
        Materials? TakePictures() => Materials.Map(own, (surface, m) =>
        {
            if (m.File is null) return m;
            if (Picture.Get(m.File).Problem is not null) return m with { File = Path.GetFileName(m.File) };
            string copy = $"{name}_textures/{surface.ToString().ToLowerInvariant()}{Path.GetExtension(m.File).ToLowerInvariant()}", target = Path.Combine(folder, copy);
            if (!Path.GetFullPath(target).Equals(Path.GetFullPath(m.File), StringComparison.OrdinalIgnoreCase)) Write(copy, File.ReadAllBytes(m.File));
            return m with { File = copy };
        });

        void Write(string file, byte[] bytes)
        {
            string path = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
            files.Add(path);
        }
    }

    /// <summary>One surface as files: colours, and a normal map with green up.</summary>
    public static List<string> WriteTexture(Material material, string folder, string name, int size = 1024)
    {
        Directory.CreateDirectory(folder);
        var (color, normal) = Patterns.Tile(material, size);
        List<string> files = [Path.Combine(folder, name + ".png"), Path.Combine(folder, name + "_normal.png")];
        File.WriteAllBytes(files[0], color.ToPng());
        File.WriteAllBytes(files[1], normal.ToPng());
        return files;
    }

    /// <summary>
    /// What a world needs to take a village in on its own ground: the graded heights, a picture of roads, fields and
    /// worn earth to lay over the grass, and a map of where nothing wild may grow. All cover the same square.
    /// </summary>
    public static List<string> WriteLand(Village village, string folder, string name, int pictureSize = 2048)
    {
        Directory.CreateDirectory(folder);
        string Path_(string end) => Path.Combine(folder, FileName(name) + end);
        List<string> files = [Path_(".heights.r32"), Path_("_ground.png"), Path_("_clearing.png")];
        village.Plan.Terrain.ToLand().Save(files[0]);
        File.WriteAllBytes(files[1], GroundPainter.Paint(village.Plan, pictureSize, overlay: true).ToPng(alpha: true));
        File.WriteAllBytes(files[2], GroundPainter.Clearing(village.Plan).ToPng());
        return files;
    }

    /// <summary>Models on their own, origin at the floor, one GLB per level. They share one texture file next to them.</summary>
    public static List<string> WriteModels(Village village, string folder, IEnumerable<int> models)
    {
        Directory.CreateDirectory(folder);
        var files = WriteAtlas(village, folder);
        foreach (int index in models.Distinct())
        {
            var model = village.Models[index];
            for (int level = 0; level < model.Lods.Count; level++)
            {
                var glb = new GlbBuilder();
                int material = glb.Material(village.Recipe.Style, village.Atlas, true, AtlasFile(village), village.AtlasNormal, NormalFile(village));
                var extras = Describe(model);
                if (float.IsFinite(model.Lods[level].MaxDistance)) extras["maxDistance"] = model.Lods[level].MaxDistance;
                glb.Node(model.Name, null, glb.Mesh(model.Name, model.Lods[level].Mesh, material), null, extras);
                files.Add(Path.Combine(folder, $"{model.Name}_LOD{level}.glb"));
                File.WriteAllBytes(files[^1], glb.Build());
            }
        }
        return files;
    }

    /// <summary>
    /// Buildings to walk into, one GLB each, for a game to show in place of the closed model when a player comes near.
    /// Storeys and roof are nodes of their own, with doors and furniture under the storey they stand on. Windmills have no inside.
    /// Furniture and fires say in their extras what they are; see <see cref="Props"/>.
    /// </summary>
    /// <param name="slots">Leaves the furniture and fires out but keeps their nodes, for games that bring their own.</param>
    public static List<string> WriteInteriors(Village village, string folder, IEnumerable<int> models, bool slots = false)
    {
        Directory.CreateDirectory(folder);
        var files = WriteAtlas(village, folder);
        foreach (int index in models.Distinct())
        {
            if (village.InteriorOf(index) is not { } interior) continue;
            var plan = interior.Plan;
            string name = village.Models[index].Name;
            var glb = new GlbBuilder();
            int material = glb.Material(village.Recipe.Style, village.Atlas, true, AtlasFile(village), village.AtlasNormal, NormalFile(village));
            var extras = Describe(village.Models[index]);
            extras["replaces"] = name;
            extras["rooms"] = new JsonArray([.. plan.Rooms.Select(r =>
            {
                var middle = interior.At(r.Area.Center, plan.FloorOf(r.Storey));
                var half = Vector3.Abs(Vector3.TransformNormal(new Vector3(r.Area.Width / 2, 0, r.Area.Depth / 2), interior.ToBuilding));
                return (JsonNode)new JsonObject { ["use"] = r.Use.ToString(), ["storey"] = r.Storey, ["middle"] = Numbers(middle.X, middle.Y, middle.Z), ["half"] = Numbers(half.X, half.Z) };
            })]);
            if (slots) extras["slots"] = true;
            int root = glb.Node(name + "_inside", null, null, null, extras);
            var storeys = new Dictionary<int, int>();
            var (parts, fire) = interior.Loose;
            foreach (var part in parts) storeys[part.Level] = glb.Node(part.Name, root, glb.Mesh(part.Name, part.Mesh, material));
            foreach (var door in interior.Doors)
                glb.Node(door.Name, storeys[0], glb.Mesh(door.Name, door.Mesh, material), new Instance(0, door.Hinge, Quaternion.CreateFromAxisAngle(Vector3.UnitY, door.Yaw), Vector3.One), new JsonObject { ["openBy"] = MathF.Round(door.OpenBy, 4) });
            foreach (var kind in plan.Furnishings.GroupBy(f => f.Model))
            {
                int? mesh = slots ? null : glb.Mesh(kind.Key, Furniture.Mesh(kind.Key), material);
                int number = 0;
                var piece = Furniture.Get(kind.Key);
                foreach (var f in kind)
                {
                    var (at, turn) = interior.Place(f);
                    string node = $"{kind.Key}_{++number}";
                    var room = plan.Rooms.FirstOrDefault(r => r.Storey == f.Storey && r.Area.Grow(0.01f).Contains(f.At));
                    glb.Node(node, storeys[f.Storey], mesh, new Instance(0, at, turn, Vector3.One), Slot(Props.Of(piece), Props.SizeOf(piece), node, room));
                }
            }
            if (fire is not null)
                glb.Node("Hearth_1", storeys[0], slots ? null : glb.Mesh("Hearth", fire.Mesh, material), new Instance(0, fire.Position, fire.Rotation, Vector3.One), Slot(fire.Prop, fire.Size, "Hearth_1", null, fire.Chimney));

            // The seed belongs to the village, the building and the node, so it is the same in every export.
            JsonObject Slot(PropInfo prop, Vector3 size, string node, Room? room, PropConnection? chimney = null) => new()
            {
                ["prop"] = prop.ToJson(size, room is null ? [village.Recipe.Style] : [village.Recipe.Style, Props.Tag(room.Use.ToString())], (int)((name + "/" + node).Aggregate(village.Recipe.SeedFor(name), (s, c) => Rng.Key(s, c)) & 0x7FFFFFFF), chimney),
            };
            files.Add(Path.Combine(folder, name + "_inside.glb"));
            File.WriteAllBytes(files[^1], glb.Build());
        }
        return files;
    }

    private static byte[] Instanced(Village village, string name, int level, bool ground)
    {
        var glb = new GlbBuilder();
        int material = AddAtlas(glb, village, level), root = glb.Node(name);
        if (ground) AddGround(glb, village, root, level);
        var groups = new Dictionary<ModelKind, int>();
        var meshes = new Dictionary<int, int>();
        var numbers = new Dictionary<int, int>();
        foreach (var i in village.Instances)
        {
            var model = village.Models[i.Model];
            if (Village.MeshAt(model, level) is not { } mesh) continue;
            if (!meshes.TryGetValue(i.Model, out int id)) meshes[i.Model] = id = glb.Mesh(model.Name, mesh, material);
            if (!groups.TryGetValue(model.Kind, out int group)) groups[model.Kind] = group = glb.Node(model.Kind.ToString(), root);
            int number = numbers[i.Model] = numbers.GetValueOrDefault(i.Model) + 1;
            glb.Node($"{model.Name}_{number}", group, id, i, model.Kind == ModelKind.Building && level == 0 ? Describe(model) : null);
        }
        return glb.Build();
    }

    private static byte[] Merged(Village village, string name, int level, bool ground)
    {
        var glb = new GlbBuilder();
        int material = AddAtlas(glb, village, level), root = glb.Node(name);
        if (ground) AddGround(glb, village, root, level);
        foreach (var (key, mesh) in Chunks(village, level))
            glb.Node($"Chunk_{key.X}_{key.Z}", root, glb.Mesh($"Chunk_{key.X}_{key.Z}", mesh, material));
        return glb.Build();
    }

    /// <summary>All objects of a level baked together, by <see cref="ChunkSize"/> squares.</summary>
    public static List<((int X, int Z) Key, MeshData Mesh)> Chunks(Village village, int level)
    {
        var result = new List<((int, int), MeshData)>();
        foreach (var chunk in village.Instances.GroupBy(i => ((int)MathF.Floor((i.Position.X + village.Recipe.Size / 2) / ChunkSize), (int)MathF.Floor((i.Position.Z + village.Recipe.Size / 2) / ChunkSize))).OrderBy(g => g.Key))
        {
            var vertices = new List<Vertex>();
            var indices = new List<int>();
            foreach (var i in chunk)
            {
                if (Village.MeshAt(village.Models[i.Model], level) is not { } mesh) continue;
                int first = vertices.Count;
                var matrix = i.Matrix;
                // Normals of stretched panels need the inverse scale.
                var turn = Matrix4x4.CreateScale(Vector3.One / i.Scale) * Matrix4x4.CreateFromQuaternion(i.Rotation);
                vertices.AddRange(mesh.Vertices.Select(v => v with { Position = Vector3.Transform(v.Position, matrix), Normal = Vector3.Normalize(Vector3.TransformNormal(v.Normal, turn)) }));
                indices.AddRange(mesh.Indices.Select(k => k + first));
            }
            if (indices.Count > 0) result.Add((chunk.Key, new MeshData([.. vertices], [.. indices])));
        }
        return result;
    }

    private static string AtlasFile(Village village) => AtlasName(village) + "_atlas.png";
    private static string NormalFile(Village village) => AtlasName(village) + "_atlas_normal.png";
    /// <summary>Villages of one style share an atlas, except those with materials of their own or a city wall.</summary>
    private static string AtlasName(Village village) => Atlas.OwnKey(BuildingStyle.Find(village.Recipe.Style), village.Recipe.Materials, village.Recipe.Masonry()) is null ? village.Recipe.Style : FileName(village.Recipe.Name);

    /// <summary>The texture files that single models refer to.</summary>
    private static List<string> WriteAtlas(Village village, string folder)
    {
        var files = new List<string> { Path.Combine(folder, AtlasFile(village)) };
        File.WriteAllBytes(files[0], village.Atlas.ToPng());
        if (village.AtlasNormal is not { } normal) return files;
        files.Add(Path.Combine(folder, NormalFile(village)));
        File.WriteAllBytes(files[1], normal.ToPng());
        return files;
    }

    /// <summary>Rich textures shrink with the level: from that far away nobody sees the difference, and a file carries its own copy.</summary>
    private static Image ForLevel(Village village, Image image, int level)
    {
        if (village.Recipe.Look == Look.Rich) for (int i = 0; i < level; i++) image = image.Half();
        return image;
    }

    private static int AddAtlas(GlbBuilder glb, Village village, int level) =>
        glb.Material(village.Recipe.Style, ForLevel(village, village.Atlas, level), true, null, level < 2 && village.AtlasNormal is { } normal ? ForLevel(village, normal, level) : null);

    private static void AddGround(GlbBuilder glb, Village village, int root, int level)
    {
        int material = glb.Material("Ground", ForLevel(village, village.GroundTexture, level), false);
        glb.Node("Ground", root, glb.Mesh("Ground", village.Ground[level], material));
        if (village.Water.TriangleCount > 0) glb.Node("Water", root, glb.Mesh("Water", village.Water, glb.Water("Water")));
    }

    private static JsonObject Describe(Model model)
    {
        var extras = new JsonObject { ["kind"] = model.Plan is { } plan ? plan.Kind.ToString() : model.Kind.ToString() };
        if (model.Plan is { } p)
        {
            if (p.Decay != Decay.None) extras["decay"] = p.Decay.ToString();
            extras["door"] = Numbers(p.DoorX, 0, p.DoorZ);
            extras["footprint"] = Numbers(p.Half.X * 2, p.Half.Y * 2);
            // Centre x z, width and depth of every part.
            if (p.Hall.Wings.Count > 0) extras["blocks"] = new JsonArray([.. p.Blocks().Select(r => (JsonNode)Numbers(r.Center.X, r.Center.Y, r.Width, r.Depth))]);
        }
        return extras;
    }

    /// <summary>Every object's model and transform, for engines that place their own instances, plus paths for game logic.</summary>
    public static string LayoutJson(Village village)
    {
        var plan = village.Plan;
        var objects = new JsonArray();
        foreach (var group in village.Instances.GroupBy(i => i.Model))
        {
            var model = village.Models[group.Key];
            var entry = new JsonObject { ["model"] = model.Name };
            if (Props.Of(model, plan.Style) is { } prop) entry["prop"] = prop.ToJson(Props.SizeOf(model), [village.Recipe.Style, "outdoor"]);
            entry["at"] = new JsonArray([.. group.Select(i => (JsonNode)Numbers(i.Position.X, i.Position.Y, i.Position.Z, i.Rotation.X, i.Rotation.Y, i.Rotation.Z, i.Rotation.W, i.Scale.X, i.Scale.Y, i.Scale.Z))]);
            objects.Add(entry);
        }
        var buildings = new JsonArray();
        foreach (var b in plan.Buildings)
            buildings.Add(new JsonObject { ["model"] = b.Plan.Name, ["kind"] = b.Plan.Kind.ToString(), ["plot"] = b.Plot, ["door"] = Numbers(b.Door.X, b.Floor, b.Door.Y), ["outside"] = Point(b.Foot), ["walls"] = Numbers(b.Footprint.Center.X, b.Footprint.Center.Y, b.Footprint.Half.X, b.Footprint.Half.Y, b.Footprint.Yaw) });
        var root = new JsonObject
        {
            ["units"] = "metres, +Y up, right-handed", ["walls"] = "centre x z, half width and depth, turn around +Y in radians", ["at"] = "position xyz, rotation quaternion xyzw, scale xyz",
            ["size"] = plan.Terrain.Size, ["street"] = plan.Streets.Count > 0 ? Line(plan.Streets[0]) : null, ["lane"] = plan.Lane is { } lane ? Line(lane) : null,
            ["streets"] = Lines(plan.Streets), ["tracks"] = Lines(plan.Tracks), ["greens"] = new JsonArray([.. plan.Greens.Select(g => (JsonNode)Area(g))]), ["squares"] = new JsonArray([.. plan.Squares.Select(g => (JsonNode)Area(g))]),
            ["ponds"] = new JsonArray([.. plan.Ponds.Select(w => (JsonNode)new JsonObject { ["level"] = MathF.Round(w.Level, 4), ["shore"] = Area(w.Shore) })]),
            ["streams"] = new JsonArray([.. plan.Watercourses.Select(w => (JsonNode)new JsonObject { ["width"] = w.Width, ["line"] = Downstream(w) })]),
            ["bridges"] = new JsonArray([.. plan.Bridges.Select(b => (JsonNode)new JsonObject { ["deck"] = MathF.Round(b.Deck, 4), ["area"] = Numbers(b.Area.Center.X, b.Area.Center.Y, b.Area.Half.X, b.Area.Half.Y, b.Area.Yaw) })]),
            ["buildings"] = buildings, ["objects"] = objects,
        };
        if (plan.Sea is { } sea) root["sea"] = new JsonObject { ["level"] = MathF.Round(sea.Level, 4), ["coast"] = Area(new Polygon(sea.Coast.IsLoop ? sea.Coast.Points[..^1] : sea.Coast.Points)), ["island"] = sea.Coast.IsLoop };
        if (plan.Piers.Count > 0) root["piers"] = new JsonArray([.. plan.Piers.Select(p => (JsonNode)new JsonObject { ["deck"] = MathF.Round(p.Deck, 4), ["area"] = Box(p.Area), ["head"] = p.Head is { } head ? Box(head) : null })]);
        if (plan.Quay is { } quay)
            root["quay"] = new JsonObject
            {
                ["top"] = MathF.Round(quay.Top, 4), ["edge"] = Line(quay.Edge), ["blocks"] = new JsonArray([.. quay.Pieces.Select(p => (JsonNode)Box(p))]),
                ["mole"] = quay.Mole is { } mole ? new JsonObject { ["area"] = Box(mole.Area), ["head"] = Numbers(mole.Head.X, mole.Head.Y, Mole.HeadRadius) } : null,
            };
        if (plan.Ancients.Count > 0) root["ancients"] = new JsonArray([.. plan.Ancients.Select(a => (JsonNode)new JsonObject { ["kind"] = a.Kind.ToString(), ["area"] = Box(a.Area) })]);
        if (plan.Rampart is { } city) root["cityWall"] = Wall(city);
        if (plan.Garrisons.Count > 0) root["garrisons"] = new JsonArray([.. plan.Garrisons.Select(g => (JsonNode)Area(g))]);
        if (plan.Castle is { } castle) root["castle"] = new JsonObject { ["level"] = MathF.Round(castle.Level, 4), ["area"] = Area(castle.Area), ["wall"] = castle.Wall is { } own ? WithButtresses(Wall(own), own) : null };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });

        static JsonObject WithButtresses(JsonObject json, Rampart wall)
        {
            if (wall.Buttresses.Count > 0) json["buttresses"] = new JsonArray([.. wall.Buttresses.Select(t => (JsonNode)Box(t))]);
            return json;
        }
        JsonObject Wall(Rampart wall) => new()
            {
                ["kind"] = wall.Kind.ToString(), ["height"] = MathF.Round(wall.Height, 4), ["thickness"] = Rampart.Thickness(wall.Kind), ["ring"] = Area(wall.Ring),
                ["towers"] = new JsonArray([.. wall.Towers.Select(t => (JsonNode)Box(t))]),
                ["gates"] = new JsonArray([.. wall.Gates.Select(g => (JsonNode)new JsonObject { ["kind"] = g.Kind.ToString(), ["passage"] = MathF.Round(g.Passage, 4), ["area"] = Box(g.Area) })]),
            };
        JsonArray Downstream(Watercourse w) => new([.. w.Line.Points.Select((p, i) => (p, i)).Where(q => plan.Terrain.Inside(q.p, 0)).Select(q => (JsonNode)Numbers(q.p.X, w.Levels[q.i], q.p.Y))]);
        static JsonArray Box(Obb b) => Numbers(b.Center.X, b.Center.Y, b.Half.X, b.Half.Y, b.Yaw);
        JsonArray Point(Vector2 p) => Numbers(p.X, plan.Terrain.HeightAt(p), p.Y);
        JsonArray Area(Polygon area) => new([.. area.Points.Select(p => (JsonNode)Numbers(p.X, p.Y))]);
        JsonArray Lines(IEnumerable<Polyline> lines) => new([.. lines.Select(l => (JsonNode)Line(l))]);
        JsonArray Line(Polyline line) => new([.. line.Points.Select(p => (JsonNode)Point(p))]);
    }

    private static JsonArray Numbers(params float[] values) => new([.. values.Select(v => (JsonNode)MathF.Round(v, 4))]);

    /// <summary>The name without anything a file system refuses.</summary>
    public static string FileName(string name)
    {
        var clean = string.Concat(name.Trim().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_')).Trim('_');
        return clean.Length == 0 ? "Village" : clean;
    }
}
