using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace BadVillages.Core;

/// <summary>Builds one binary glTF 2.0 file. Plain core features only, so every engine reads it.</summary>
public sealed class GlbBuilder
{
    private readonly MemoryStream _data = new();
    private readonly JsonArray _views = [], _accessors = [], _meshes = [], _nodes = [], _materials = [], _textures = [], _images = [], _samplers = [], _roots = [];

    /// <param name="uri">Refers to a file next to the GLB instead of embedding the picture.</param>
    /// <param name="normal">A normal map to go with it, and the file it is in if <paramref name="uri"/> is given.</param>
    public int Material(string name, Image image, bool repeat, string? uri = null, Image? normal = null, string? normalUri = null)
    {
        int wrap = repeat ? 10497 : 33071; // the same both ways: Godot has one switch and clamps when they differ
        _samplers.Add(new JsonObject { ["magFilter"] = 9729, ["minFilter"] = 9987, ["wrapS"] = wrap, ["wrapT"] = wrap });
        int color = Texture(name, image, uri);
        _materials.Add(new JsonObject
        {
            ["name"] = name,
            ["pbrMetallicRoughness"] = new JsonObject { ["baseColorTexture"] = new JsonObject { ["index"] = color }, ["metallicFactor"] = 0, ["roughnessFactor"] = 0.95 },
        });
        if (normal is not null) _materials[^1]!["normalTexture"] = new JsonObject { ["index"] = Texture(name + "_normal", normal, normalUri) };
        return _materials.Count - 1;

        int Texture(string called, Image picture, string? file)
        {
            _images.Add(file is not null ? new JsonObject { ["uri"] = file } : new JsonObject { ["name"] = called, ["mimeType"] = "image/png", ["bufferView"] = View(picture.ToPng(), null) });
            _textures.Add(new JsonObject { ["sampler"] = _samplers.Count - 1, ["source"] = _images.Count - 1 });
            return _textures.Count - 1;
        }
    }

    /// <summary>Water: dark, smooth and a little see-through.</summary>
    public int Water(string name)
    {
        _materials.Add(new JsonObject
        {
            ["name"] = name, ["alphaMode"] = "BLEND",
            ["pbrMetallicRoughness"] = new JsonObject { ["baseColorFactor"] = new JsonArray(0.035f, 0.075f, 0.08f, 0.86f), ["metallicFactor"] = 0, ["roughnessFactor"] = 0.08f },
        });
        return _materials.Count - 1;
    }

    public int Mesh(string name, MeshData mesh, int material)
    {
        int count = mesh.Vertices.Length;
        var (min, max) = mesh.Bounds;
        int position = Accessor(Pick(mesh, v => v.Position), 5126, count, "VEC3", 34962);
        _accessors[position]!["min"] = Array3(min);
        _accessors[position]!["max"] = Array3(max);
        int normal = Accessor(Pick(mesh, v => v.Normal), 5126, count, "VEC3", 34962), uv = Accessor(Pick(mesh, v => v.Uv), 5126, count, "VEC2", 34962);
        var attributes = new JsonObject { ["POSITION"] = position, ["NORMAL"] = normal, ["TEXCOORD_0"] = uv };
        if (mesh.Vertices.Any(v => v.Color != 0xFFFFFFFF))
        {
            int color = Accessor(Pick(mesh, v => v.Color), 5121, count, "VEC4", 34962);
            _accessors[color]!["normalized"] = true;
            attributes["COLOR_0"] = color;
        }
        int indices = count <= ushort.MaxValue
            ? Accessor(MemoryMarshal.AsBytes<ushort>(mesh.Indices.Select(i => (ushort)i).ToArray()).ToArray(), 5123, mesh.Indices.Length, "SCALAR", 34963)
            : Accessor(MemoryMarshal.AsBytes<int>(mesh.Indices).ToArray(), 5125, mesh.Indices.Length, "SCALAR", 34963);
        _meshes.Add(new JsonObject { ["name"] = name, ["primitives"] = new JsonArray(new JsonObject { ["attributes"] = attributes, ["indices"] = indices, ["material"] = material }) });
        return _meshes.Count - 1;
    }

    public int Node(string name, int? parent = null, int? mesh = null, Instance? at = null, JsonObject? extras = null)
    {
        var node = new JsonObject { ["name"] = name };
        if (mesh is { } m) node["mesh"] = m;
        if (at is { } i)
        {
            node["translation"] = Array3(i.Position);
            node["rotation"] = new JsonArray(i.Rotation.X, i.Rotation.Y, i.Rotation.Z, i.Rotation.W);
            if (i.Scale != Vector3.One) node["scale"] = Array3(i.Scale);
        }
        if (extras is not null) node["extras"] = extras;
        _nodes.Add(node);
        int id = _nodes.Count - 1;
        if (parent is { } p)
        {
            if (_nodes[p]!["children"] is not JsonArray children) _nodes[p]!["children"] = children = [];
            children.Add(id);
        }
        else _roots.Add(id);
        return id;
    }

    public byte[] Build()
    {
        Pad(_data, 0);
        var root = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "BadVillages" },
            ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = _roots }), ["nodes"] = _nodes, ["meshes"] = _meshes, ["materials"] = _materials,
            ["textures"] = _textures, ["images"] = _images, ["samplers"] = _samplers, ["accessors"] = _accessors, ["bufferViews"] = _views,
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _data.Length }),
        };
        using var json = new MemoryStream();
        json.Write(System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()));
        Pad(json, (byte)' ');
        using var file = new MemoryStream();
        Word(0x46546C67); Word(2); Word((uint)(12 + 8 + json.Length + 8 + _data.Length));
        Word((uint)json.Length); Word(0x4E4F534A); json.WriteTo(file);
        Word((uint)_data.Length); Word(0x004E4942); _data.WriteTo(file);
        return file.ToArray();

        void Word(uint v)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, v);
            file.Write(bytes);
        }
    }

    private static byte[] Pick<T>(MeshData mesh, Func<Vertex, T> part) where T : unmanaged => MemoryMarshal.AsBytes<T>(mesh.Vertices.Select(part).ToArray()).ToArray();
    private static JsonArray Array3(Vector3 v) => new(v.X, v.Y, v.Z);

    private int Accessor(byte[] bytes, int component, int count, string type, int target)
    {
        _accessors.Add(new JsonObject { ["bufferView"] = View(bytes, target), ["componentType"] = component, ["count"] = count, ["type"] = type });
        return _accessors.Count - 1;
    }

    private int View(byte[] bytes, int? target)
    {
        Pad(_data, 0);
        var view = new JsonObject { ["buffer"] = 0, ["byteOffset"] = _data.Length, ["byteLength"] = bytes.Length };
        if (target is { } t) view["target"] = t;
        _data.Write(bytes);
        _views.Add(view);
        return _views.Count - 1;
    }

    private static void Pad(MemoryStream stream, byte with) { while (stream.Length % 4 != 0) stream.WriteByte(with); }
}
