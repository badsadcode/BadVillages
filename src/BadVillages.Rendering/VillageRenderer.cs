using System.Numerics;
using System.Runtime.InteropServices;
using BadVillages.Core;
using Silk.NET.OpenGL;
using CoreImage = BadVillages.Core.Image;

namespace BadVillages.Rendering;

public enum ViewMode { Shaded, Wireframe, Levels }

public readonly record struct FrameStats(long Triangles, int DrawCalls, int Objects);

/// <param name="Level">Fixed level of detail, or -1 to choose by distance.</param>
/// <param name="Time">Seconds, for mills and water.</param>
public readonly record struct View(uint Framebuffer, int Width, int Height, Vector3 Eye, Vector3 Target, ViewMode Mode, int Level = -1, float Time = 0, bool Shadows = true)
{
    public const float FieldOfView = 0.7f;
}

/// <summary>Draws a scene with instancing, sun shadows and 4x MSAA. Works on GL 3.3 and GLES 3.0.</summary>
public sealed unsafe class VillageRenderer : IDisposable
{
    private const int Samples = 4, ShadowSize = 4096;
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(0.55f, 0.72f, 0.42f));
    private static readonly Vector3[] LevelColors = [new(0.95f, 0.55f, 0.25f), new(0.95f, 0.85f, 0.35f), new(0.35f, 0.65f, 0.95f)];

    private sealed record GpuMesh(uint Vao, uint LineVao, uint Vertices, uint Indices, uint Lines, int Count);

    private readonly GL _gl;
    private readonly bool _es;
    private readonly uint _program, _depthProgram, _skyProgram, _emptyVao, _instances, _shadowMap, _shadowTarget;
    private readonly List<GpuMesh> _all = [];
    private ViewScene? _scene;
    private GpuMesh[][] _models = [];
    private GpuMesh[] _ground = [];
    private GpuMesh? _skirt, _water;
    private uint _atlas, _groundTexture, _atlasNormal, _grassDetail, _earthDetail, _pavingDetail;
    private readonly Image?[] _details = new Image?[3];
    private uint _msaa, _msaaColor, _msaaDepth;
    private (int Width, int Height) _size;

    public VillageRenderer(Func<string, nint> getProcAddress, bool es)
    {
        _gl = GL.GetApi(getProcAddress);
        _es = es;
        string header = es ? "#version 300 es\nprecision highp float;\nprecision highp int;\n" : "#version 330 core\n";
        _program = Program(header, Shaders.ObjectVertex, Shaders.ObjectFragment);
        _depthProgram = Program(header, Shaders.ObjectVertex, Shaders.DepthFragment);
        _skyProgram = Program(header, Shaders.FullscreenVertex, Shaders.SkyFragment);
        _emptyVao = _gl.GenVertexArray();
        _instances = _gl.GenBuffer();

        _shadowMap = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _shadowMap);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.DepthComponent24, ShadowSize, ShadowSize, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, null);
        Parameter(TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
        Parameter(TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        Parameter(TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
        Parameter(TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
        Parameter(TextureParameterName.TextureCompareMode, (int)GLEnum.CompareRefToTexture);
        Parameter(TextureParameterName.TextureCompareFunc, (int)GLEnum.Lequal);
        _shadowTarget = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowTarget);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, _shadowMap, 0);
        var none = GLEnum.None;
        _gl.DrawBuffers(1, &none);
        _gl.ReadBuffer(ReadBufferMode.None);
        CheckTarget();
    }

    public void Upload(ViewScene scene)
    {
        Release();
        _scene = scene;
        // Only what stands in the scene; the catalog also holds models this village did not use.
        var used = scene.Instances.Select(i => i.Model).ToHashSet();
        _models = [.. scene.Models.Select((m, i) => used.Contains(i) ? m.Lods.Select(l => Create(l.Mesh)).ToArray() : [])];
        _ground = [.. scene.Ground.Select(Create)];
        _skirt = Create(scene.Skirt);
        _water = scene.Water is { } water ? Create(water) : null;
        _atlas = Texture(scene.Atlas, true);
        _groundTexture = Texture(scene.GroundTexture, false);
        if (scene.AtlasNormal is not { } normal) return;
        _atlasNormal = Texture(normal, true, false);
        if (scene.Ground.Count == 0) return;
        // The same for most villages, so they stay until one brings its own.
        Detail(ref _grassDetail, 0, Surface.Grass);
        Detail(ref _earthDetail, 1, Surface.Earth);
        if (scene.Paved) Detail(ref _pavingDetail, 2, Surface.Paving);

        void Detail(ref uint texture, int slot, Surface surface)
        {
            var image = GroundDetail.For(surface, scene.Own);
            if (_details[slot] == image) return;
            if (texture != 0) _gl.DeleteTexture(texture);
            texture = Texture(image, true, false);
            _details[slot] = image;
        }
    }

    public FrameStats Render(in View v)
    {
        if (_scene is not { } scene) return default;
        EnsureTarget(v.Width, v.Height);
        float distance = Vector3.Distance(v.Eye, v.Target);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(View.FieldOfView, v.Width / (float)v.Height, Math.Clamp(distance * 0.01f, 0.05f, 1.5f), distance + scene.Radius * 6 + 50);
        var viewProjection = Matrix4x4.CreateLookAt(v.Eye, v.Target, Vector3.UnitY) * projection;

        var view = v;
        bool rich = _atlasNormal != 0;
        var buckets = new List<Matrix4x4>?[scene.Models.Count, 3];
        int objects = 0;
        for (int i = 0; i < scene.Instances.Count; i++)
        {
            var instance = scene.Instances[i];
            var model = scene.Models[instance.Model];
            int level = 0;
            if (v.Level >= 0) level = v.Level;
            else
            {
                float away = Vector3.Distance(instance.Position, v.Eye);
                while (level < model.Lods.Count && away > model.Lods[level].MaxDistance) level++;
            }
            if (level >= model.Lods.Count) continue;
            var matrix = instance.Matrix;
            if (scene.Turning.TryGetValue(instance.Model, out float speed)) matrix = Matrix4x4.CreateRotationZ(v.Time * speed) * matrix;
            (buckets[instance.Model, level] ??= []).Add(matrix);
            objects++;
        }

        ResetState();
        // Shadows cover what the camera looks at: sharper when close.
        float reach = MathF.Min(scene.Radius * 1.1f, MathF.Max(distance * 1.1f, 12));
        var focus = scene.Center + Vector3.Clamp(v.Target - scene.Center, new Vector3(-scene.Radius), new Vector3(scene.Radius)) * (1 - reach / (scene.Radius * 1.1f));
        var light = Matrix4x4.CreateLookAt(focus + Sun * scene.Radius * 2.5f, focus, Vector3.UnitY) * Matrix4x4.CreateOrthographic(reach * 2, reach * 2, 0.1f, scene.Radius * 5);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowTarget);
        _gl.Viewport(0, 0, ShadowSize, ShadowSize);
        _gl.Clear(ClearBufferMask.DepthBufferBit);
        if (v is { Shadows: true, Mode: not ViewMode.Wireframe })
        {
            _gl.Enable(EnableCap.PolygonOffsetFill);
            _gl.PolygonOffset(1.5f, 3);
            _gl.UseProgram(_depthProgram);
            Set(_depthProgram, "uViewProjection", light);
            Draw(false, default);
            _gl.Disable(EnableCap.PolygonOffsetFill);
        }

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _msaa);
        _gl.Viewport(0, 0, (uint)v.Width, (uint)v.Height);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        _gl.Disable(EnableCap.DepthTest);
        _gl.UseProgram(_skyProgram);
        _gl.BindVertexArray(_emptyVao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.Enable(EnableCap.DepthTest);

        _gl.UseProgram(_program);
        Set(_program, "uViewProjection", viewProjection);
        Set(_program, "uLight", light);
        Set(_program, "uSun", Sun);
        Set(_program, "uEye", v.Eye);
        _gl.Uniform1(At("uTexture"), 0);
        _gl.Uniform1(At("uShadow"), 1);
        _gl.Uniform1(At("uNormal"), 2);
        _gl.Uniform1(At("uGrass"), 3);
        _gl.Uniform1(At("uEarth"), 4);
        _gl.Uniform1(At("uPaving"), 5);
        _gl.Uniform1(At("uPaved"), scene.Paved ? 1 : 0);
        _gl.Uniform1(At("uTile"), GroundDetail.TileSize);
        foreach (var (unit, texture) in new[] { (TextureUnit.Texture2, _atlasNormal), (TextureUnit.Texture3, _grassDetail), (TextureUnit.Texture4, _earthDetail), (TextureUnit.Texture5, _pavingDetail) })
        {
            _gl.ActiveTexture(unit);
            _gl.BindTexture(TextureTarget.Texture2D, texture);
        }
        _gl.Uniform1(At("uTexel"), reach * 2 / ShadowSize);
        _gl.Uniform1(At("uFog"), scene.Ground.Count > 0 ? scene.Radius * 4.5f : 0);
        _gl.Uniform1(At("uTime"), v.Time);
        _gl.Uniform1(At("uFlat"), v.Mode == ViewMode.Wireframe ? 1 : 0);
        _gl.ActiveTexture(TextureUnit.Texture1);
        _gl.BindTexture(TextureTarget.Texture2D, _shadowMap);
        _gl.ActiveTexture(TextureUnit.Texture0);
        var stats = Draw(true, v.Mode);

        _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _msaa);
        _gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, v.Framebuffer);
        if (_es) _gl.Disable(EnableCap.Dither);
        _gl.BlitFramebuffer(0, 0, v.Width, v.Height, 0, 0, v.Width, v.Height, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, v.Framebuffer);
        _gl.BindVertexArray(0);
        _gl.UseProgram(0);
        var error = _gl.GetError();
        if (error != GLEnum.NoError) throw new InvalidOperationException($"OpenGL error {error} while drawing.");
        return stats with { Objects = objects };

        FrameStats Draw(bool color, ViewMode mode)
        {
            long triangles = 0;
            int calls = 0;
            bool wire = mode == ViewMode.Wireframe;
            if (color) { _gl.BindTexture(TextureTarget.Texture2D, _atlas); _gl.Uniform1(At("uRelief"), rich ? 1 : 0); }
            if (_skirt is { } skirt && !wire && color) { Tint(Vector3.One); Mesh(skirt, [Matrix4x4.Identity], false); }
            for (int m = 0; m < _models.Length; m++)
                for (int level = 0; level < 3; level++)
                    if (buckets[m, level] is { } matrices)
                    {
                        if (color) Tint(mode == ViewMode.Levels ? LevelColors[level] * 1.6f : wire ? LevelColors[level] : Vector3.One);
                        Mesh(_models[m][level], CollectionsMarshal.AsSpan(matrices), wire);
                        triangles += (long)_models[m][level].Count / 3 * matrices.Count;
                        calls++;
                    }
            if (_ground.Length > 0)
            {
                // The ground is one mesh; its level follows the camera's distance to the whole village.
                int level = view.Level >= 0 ? view.Level : distance > scene.Radius * 3.5f ? 1 : 0;
                if (color)
                {
                    _gl.BindTexture(TextureTarget.Texture2D, _groundTexture);
                    _gl.Uniform1(At("uRelief"), rich ? 2 : 0);
                    Tint(mode == ViewMode.Levels ? new Vector3(0.7f) : wire ? new Vector3(0.24f, 0.33f, 0.30f) : Vector3.One);
                }
                Mesh(_ground[level], [Matrix4x4.Identity], wire);
                triangles += _ground[level].Count / 3;
                calls++;
            }
            // Last, so the ground shows through.
            if (_water is { } water && color)
            {
                if (wire || mode == ViewMode.Levels) Tint(new Vector3(0.2f, 0.45f, 0.65f));
                else
                {
                    _gl.Uniform1(At("uFlat"), 2);
                    _gl.Enable(EnableCap.Blend);
                    _gl.BlendFuncSeparate(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
                }
                Mesh(water, [Matrix4x4.Identity], wire);
                _gl.Disable(EnableCap.Blend);
                triangles += water.Count / 3;
                calls++;
            }
            return new FrameStats(triangles, calls, 0);
        }

        void Tint(Vector3 value) => Set(_program, "uTint", value);

        void Mesh(GpuMesh mesh, ReadOnlySpan<Matrix4x4> matrices, bool wire)
        {
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
            fixed (Matrix4x4* p = matrices) _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(matrices.Length * sizeof(Matrix4x4)), p, BufferUsageARB.StreamDraw);
            _gl.BindVertexArray(wire ? mesh.LineVao : mesh.Vao);
            _gl.DrawElementsInstanced(wire ? PrimitiveType.Lines : PrimitiveType.Triangles, (uint)(wire ? mesh.Count * 2 : mesh.Count), DrawElementsType.UnsignedInt, null, (uint)matrices.Length);
        }
    }

    // Avalonia shares its context, so nothing about the state can be taken for granted.
    private void ResetState()
    {
        _gl.Disable(EnableCap.ScissorTest);
        _gl.Disable(EnableCap.StencilTest);
        _gl.Disable(EnableCap.Blend);
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Lequal);
        _gl.DepthMask(true);
        _gl.ColorMask(true, true, true, true);
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);
        _gl.FrontFace(FrontFaceDirection.Ccw);
        _gl.ClearColor(0, 0, 0, 1);
        _gl.BindSampler(0, 0);
        for (uint unit = 1; unit < 5; unit++) _gl.BindSampler(unit, 0);
    }

    // ---------------------------------------------------------------- resources

    private GpuMesh Create(MeshData mesh)
    {
        var lines = new int[mesh.Indices.Length * 2];
        for (int i = 0, o = 0; i < mesh.Indices.Length; i += 3)
            for (int e = 0; e < 3; e++) { lines[o++] = mesh.Indices[i + e]; lines[o++] = mesh.Indices[i + (e + 1) % 3]; }
        uint vertices = Buffer<Vertex>(BufferTargetARB.ArrayBuffer, mesh.Vertices), indices = Buffer<int>(BufferTargetARB.ArrayBuffer, mesh.Indices), lineIndices = Buffer<int>(BufferTargetARB.ArrayBuffer, lines);
        var gpu = new GpuMesh(Vao(vertices, indices), Vao(vertices, lineIndices), vertices, indices, lineIndices, mesh.Indices.Length);
        _all.Add(gpu);
        return gpu;
    }

    private uint Vao(uint vertices, uint indices)
    {
        uint vao = _gl.GenVertexArray();
        _gl.BindVertexArray(vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vertices);
        uint stride = (uint)sizeof(Vertex);
        for (uint i = 0; i < 4; i++) _gl.EnableVertexAttribArray(i);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)12);
        _gl.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, stride, (void*)24);
        _gl.VertexAttribPointer(3, 4, VertexAttribPointerType.UnsignedByte, true, stride, (void*)32);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instances);
        for (uint i = 0; i < 4; i++)
        {
            _gl.EnableVertexAttribArray(4 + i);
            _gl.VertexAttribPointer(4 + i, 4, VertexAttribPointerType.Float, false, (uint)sizeof(Matrix4x4), (void*)(i * 16));
            _gl.VertexAttribDivisor(4 + i, 1);
        }
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, indices);
        _gl.BindVertexArray(0);
        return vao;
    }

    private uint Buffer<T>(BufferTargetARB target, T[] data) where T : unmanaged
    {
        _gl.BindVertexArray(0);
        uint buffer = _gl.GenBuffer();
        _gl.BindBuffer(target, buffer);
        fixed (T* p = data) _gl.BufferData(target, (nuint)(data.Length * sizeof(T)), p, BufferUsageARB.StaticDraw);
        return buffer;
    }

    private uint Texture(CoreImage image, bool repeat, bool color = true)
    {
        uint texture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, texture);
        fixed (byte* p = image.Pixels)
            _gl.TexImage2D(TextureTarget.Texture2D, 0, color ? InternalFormat.Srgb8Alpha8 : InternalFormat.Rgba8, (uint)image.Width, (uint)image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        _gl.GenerateMipmap(TextureTarget.Texture2D);
        Parameter(TextureParameterName.TextureMinFilter, (int)GLEnum.LinearMipmapLinear);
        Parameter(TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        Parameter(TextureParameterName.TextureWrapS, (int)(repeat ? GLEnum.Repeat : GLEnum.ClampToEdge));
        Parameter(TextureParameterName.TextureWrapT, (int)(repeat ? GLEnum.Repeat : GLEnum.ClampToEdge));
        _gl.TexParameter(TextureTarget.Texture2D, (TextureParameterName)0x84FE, 8f); // anisotropy: walls and roads are seen at flat angles
        _gl.GetError(); // not every GLES driver knows it
        return texture;
    }

    private void Parameter(TextureParameterName name, int value) => _gl.TexParameter(TextureTarget.Texture2D, name, value);

    private void EnsureTarget(int width, int height)
    {
        if (_size == (width, height)) return;
        ReleaseTarget();
        _size = (width, height);
        _msaaColor = Storage(InternalFormat.Rgba8);
        _msaaDepth = Storage(InternalFormat.DepthComponent24);
        _msaa = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _msaa);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, _msaaColor);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _msaaDepth);
        CheckTarget();

        uint Storage(InternalFormat format)
        {
            uint buffer = _gl.GenRenderbuffer();
            _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, buffer);
            _gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, Samples, format, (uint)width, (uint)height);
            return buffer;
        }
    }

    private void CheckTarget()
    {
        var status = _gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        if (status != GLEnum.FramebufferComplete) throw new InvalidOperationException($"Framebuffer incomplete: {status}");
    }

    private uint Program(string header, string vertex, string fragment)
    {
        uint program = _gl.CreateProgram();
        foreach (var (type, source) in new[] { (ShaderType.VertexShader, vertex), (ShaderType.FragmentShader, fragment) })
        {
            uint shader = _gl.CreateShader(type);
            _gl.ShaderSource(shader, header + source);
            _gl.CompileShader(shader);
            if (_gl.GetShader(shader, ShaderParameterName.CompileStatus) == 0) throw new InvalidOperationException($"{type}: {_gl.GetShaderInfoLog(shader)}");
            _gl.AttachShader(program, shader);
            _gl.DeleteShader(shader);
        }
        _gl.LinkProgram(program);
        if (_gl.GetProgram(program, ProgramPropertyARB.LinkStatus) == 0) throw new InvalidOperationException(_gl.GetProgramInfoLog(program));
        return program;
    }

    private int At(string name) => _gl.GetUniformLocation(_program, name);
    private void Set(uint program, string name, Matrix4x4 value) => _gl.UniformMatrix4(_gl.GetUniformLocation(program, name), 1, false, (float*)&value);
    private void Set(uint program, string name, Vector3 value) => _gl.Uniform3(_gl.GetUniformLocation(program, name), value.X, value.Y, value.Z);

    private void Release()
    {
        foreach (var m in _all)
        {
            _gl.DeleteVertexArray(m.Vao); _gl.DeleteVertexArray(m.LineVao);
            _gl.DeleteBuffer(m.Vertices); _gl.DeleteBuffer(m.Indices); _gl.DeleteBuffer(m.Lines);
        }
        _all.Clear();
        if (_atlas != 0) { _gl.DeleteTexture(_atlas); _gl.DeleteTexture(_groundTexture); }
        if (_atlasNormal != 0) _gl.DeleteTexture(_atlasNormal);
        _atlas = _groundTexture = _atlasNormal = 0;
        _scene = null;
    }

    private void ReleaseTarget()
    {
        if (_msaa == 0) return;
        _gl.DeleteFramebuffer(_msaa);
        _gl.DeleteRenderbuffer(_msaaColor); _gl.DeleteRenderbuffer(_msaaDepth);
        _msaa = 0;
        _size = default;
    }

    public void Dispose()
    {
        Release();
        ReleaseTarget();
        if (_grassDetail != 0) { _gl.DeleteTexture(_grassDetail); _gl.DeleteTexture(_earthDetail); }
        if (_pavingDetail != 0) _gl.DeleteTexture(_pavingDetail);
        _gl.DeleteFramebuffer(_shadowTarget);
        _gl.DeleteTexture(_shadowMap);
        _gl.DeleteProgram(_program); _gl.DeleteProgram(_depthProgram); _gl.DeleteProgram(_skyProgram);
        _gl.DeleteVertexArray(_emptyVao);
        _gl.DeleteBuffer(_instances);
        _gl.Dispose();
    }
}
