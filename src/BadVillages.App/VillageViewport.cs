using System.Diagnostics;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Rendering;
using Avalonia.Threading;
using BadVillages.Rendering;

namespace BadVillages.App;

/// <summary>Camera and input. The GL calls live in <see cref="VillageRenderer"/>.</summary>
public sealed class VillageViewport : OpenGlControlBase, ICustomHitTest
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly HashSet<Key> _keys = [];
    private VillageRenderer? _renderer;
    private ViewScene? _scene;
    private bool _upload;
    private float _yaw = 0.56f, _pitch = 0.55f, _distance = 200;
    private Vector3 _target;
    private (Vector3 Eye, Vector3 Target)? _stand;
    private Point _lastPointer;
    private TimeSpan _lastFrame, _lastReport;
    private ViewMode _mode;
    private int _level = -1;
    private bool _animate = true;

    public ViewMode Mode { get => _mode; set { _mode = value; RequestNextFrameRendering(); } }
    /// <summary>-1 picks levels by distance, like a game would.</summary>
    public int Level { get => _level; set { _level = value; RequestNextFrameRendering(); } }
    public bool Animate { get => _animate; set { _animate = value; RequestNextFrameRendering(); } }

    public ViewScene? Scene => _scene;

    /// <summary>Gets every mouse and key event first.</summary>
    public IViewportEditor? Editor { get; set; }

    /// <summary>The camera moved or the land changed.</summary>
    public event Action? Moved;
    public event Action<FrameStats>? FrameRendered;
    public event Action<string>? Failed;

    public VillageViewport() => Focusable = true;

    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    public void Show(ViewScene scene, bool frame)
    {
        _scene = scene;
        _upload = true;
        if (frame) { _stand = null; Frame(); }
        else if (_stand is null) LiftTarget();
        Redraw();
    }

    public void Frame()
    {
        if (_scene is not { } scene) return;
        if (_stand is { } start) { Stand(start.Eye, start.Target); return; }
        var (eye, target) = Cameras.Around(scene, 0.56f, scene.Ground.Count > 0 ? 0.55f : 0.32f, scene.Ground.Count > 0 ? 1.55f : 1.15f);
        Look(eye, target);
    }

    public void Look(Vector3 eye, Vector3 target)
    {
        _stand = null;
        Aim(eye, target);
    }

    /// <summary>Like a person in a room: dragging turns the head instead of circling around a point.</summary>
    public void Stand(Vector3 eye, Vector3 target)
    {
        _stand = (eye, target);
        // So close a target makes turning around it the same as turning on the spot.
        Aim(eye, eye + Vector3.Normalize(target - eye) * 0.1f);
    }

    private void Aim(Vector3 eye, Vector3 target)
    {
        var back = eye - target;
        _distance = back.Length();
        _yaw = MathF.Atan2(back.X, back.Z);
        _pitch = MathF.Asin(Math.Clamp(back.Y / _distance, -1, 1));
        _target = target;
        Redraw();
    }

    private void Redraw()
    {
        RequestNextFrameRendering();
        Moved?.Invoke();
    }

    private Vector3 Eye
    {
        get
        {
            var eye = _target + new Vector3(MathF.Sin(_yaw) * MathF.Cos(_pitch), MathF.Sin(_pitch), MathF.Cos(_yaw) * MathF.Cos(_pitch)) * _distance;
            // Never under the hill.
            if (_scene is not null && _stand is null) eye.Y = MathF.Max(eye.Y, _scene.HeightAt(new Vector2(eye.X, eye.Z)) + 0.5f);
            return eye;
        }
    }

    // ---------------------------------------------------------------- between the screen and the land

    /// <summary>Where a place on the land is on the screen, or null if it is behind the camera.</summary>
    /// <param name="above">Metres above the ground.</param>
    public Point? Project(Vector2 place, float above = 0.1f)
    {
        if (_scene is null || Bounds.Height < 1) return null;
        var view = Vector3.Transform(new Vector3(place.X, _scene.HeightAt(place) + above, place.Y), Matrix4x4.CreateLookAt(Eye, _target, Vector3.UnitY));
        if (view.Z > -0.1f) return null;
        double scale = Bounds.Height / 2 / MathF.Tan(View.FieldOfView / 2) / -view.Z;
        return new Point(Bounds.Width / 2 + view.X * scale, Bounds.Height / 2 - view.Y * scale);
    }

    /// <summary>The place on the land under a point of the screen. Beside the land, the closest place on its border.</summary>
    public Vector2 Pick(Point point)
    {
        if (_scene is null || Bounds.Height < 1) return Vector2.Zero;
        var eye = Eye;
        float tan = MathF.Tan(View.FieldOfView / 2) / (float)(Bounds.Height / 2);
        Matrix4x4.Invert(Matrix4x4.CreateLookAt(eye, _target, Vector3.UnitY), out var camera);
        var ray = Vector3.Normalize(Vector3.TransformNormal(new Vector3((float)(point.X - Bounds.Width / 2) * tan, (float)(Bounds.Height / 2 - point.Y) * tan, -1), camera));
        float half = _scene.LandSize / 2, near = 0, far = 0, end = _distance + _scene.Radius * 4;
        bool Below(float t) => eye.Y + ray.Y * t < _scene.HeightAt(new Vector2(eye.X + ray.X * t, eye.Z + ray.Z * t));
        while (far < end && !Below(far)) (near, far) = (far, far + 1);
        for (int i = 0; i < 12; i++)
            if (Below((near + far) / 2)) far = (near + far) / 2; else near = (near + far) / 2;
        return Vector2.Clamp(new Vector2(eye.X + ray.X * far, eye.Z + ray.Z * far), new Vector2(-half), new Vector2(half));
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        try { _renderer = new VillageRenderer(gl.GetProcAddress, GlVersion.Type == GlProfileType.OpenGLES); }
        catch (Exception e) { Report(e); }
        _upload = _scene is not null;
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        _renderer?.Dispose();
        _renderer = null;
    }

    protected override void OnOpenGlRender(GlInterface gl, int framebuffer)
    {
        if (_renderer is null || _scene is null) return;
        double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        int width = Math.Max(1, (int)(Bounds.Width * scaling)), height = Math.Max(1, (int)(Bounds.Height * scaling));
        var now = _clock.Elapsed;
        Walk(MathF.Min((float)(now - _lastFrame).TotalSeconds, 0.1f));
        _lastFrame = now;
        try
        {
            if (_upload) { _renderer.Upload(_scene); _upload = false; }
            var eye = Eye;
            var stats = _renderer.Render(new View((uint)framebuffer, width, height, eye, _target, _mode, _level, _animate ? (float)now.TotalSeconds : 0));
            if (now - _lastReport > TimeSpan.FromMilliseconds(250))
            {
                _lastReport = now;
                Dispatcher.UIThread.Post(() => FrameRendered?.Invoke(stats));
            }
        }
        catch (Exception e) { Report(e); _renderer = null; return; }
        if (_animate || _keys.Count > 0) RequestNextFrameRendering();
    }

    private void Report(Exception e) => Dispatcher.UIThread.Post(() => Failed?.Invoke(e.Message));

    private Vector3 Right => new(MathF.Cos(_yaw), 0, -MathF.Sin(_yaw));
    private Vector3 Ahead => new(-MathF.Sin(_yaw), 0, -MathF.Cos(_yaw));

    private void Walk(float seconds)
    {
        var move = Vector3.Zero;
        if (_keys.Contains(Key.W) || _keys.Contains(Key.Up)) move += Ahead;
        if (_keys.Contains(Key.S) || _keys.Contains(Key.Down)) move -= Ahead;
        if (_keys.Contains(Key.D) || _keys.Contains(Key.Right)) move += Right;
        if (_keys.Contains(Key.A) || _keys.Contains(Key.Left)) move -= Right;
        if (move == Vector3.Zero) return;
        MoveTarget(Vector3.Normalize(move) * seconds * (_stand is null ? MathF.Max(5, _distance * 0.7f) : 2));
        Dispatcher.UIThread.Post(() => Moved?.Invoke());
    }

    private void MoveTarget(Vector3 by)
    {
        if (_scene is null) return;
        float above = _target.Y - Ground(_target);
        _target += by;
        float reach = _scene.Radius;
        _target = new Vector3(Math.Clamp(_target.X, -reach, reach), 0, Math.Clamp(_target.Z, -reach, reach));
        _target.Y = Ground(_target) + above;
    }

    private void LiftTarget() => _target.Y = MathF.Max(_target.Y, Ground(_target));
    private float Ground(Vector3 p) => _scene!.HeightAt(new Vector2(p.X, p.Z));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        _lastPointer = e.GetPosition(this);
        e.Pointer.Capture(this);
        bool left = e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed;
        if (left && Editor?.Press(_lastPointer, e.ClickCount) == true) return;
        if (left && e.ClickCount == 2) Frame();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetCurrentPoint(this);
        var delta = p.Position - _lastPointer;
        _lastPointer = p.Position;
        if (Editor?.Move(p.Position, p.Properties.IsLeftButtonPressed) == true) return;
        if (p.Properties.IsLeftButtonPressed && _stand is not null)
        {
            // The room follows the pointer. The eye stays where it is.
            var eye = Eye;
            _yaw += (float)delta.X * 0.004f;
            _pitch = Math.Clamp(_pitch - (float)delta.Y * 0.004f, -1.5f, 1.5f);
            _target += eye - Eye;
        }
        else if (p.Properties.IsLeftButtonPressed)
        {
            _yaw -= (float)delta.X * 0.007f;
            _pitch = Math.Clamp(_pitch + (float)delta.Y * 0.007f, -0.3f, 1.55f);
        }
        else if (p.Properties.IsRightButtonPressed || p.Properties.IsMiddleButtonPressed)
        {
            float scale = MathF.Max(_distance, 3) * 0.75f / MathF.Max((float)Bounds.Height, 1);
            // Across the ground when looking down, so a village can be dragged like a map.
            MoveTarget((Right * (float)-delta.X + Ahead * (float)delta.Y * (1 + 0.6f * (1 - MathF.Sin(MathF.Max(_pitch, 0))))) * scale);
        }
        else return;
        Redraw();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);
        if (e.InitialPressMouseButton == MouseButton.Left) Editor?.Release(e.GetPosition(this));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (_stand is not null) MoveTarget(Ahead * (float)e.Delta.Y * 0.25f);
        else _distance = Math.Clamp(_distance * MathF.Pow(0.88f, (float)e.Delta.Y), 1.5f, 900);
        e.Handled = true;
        Redraw();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Editor?.Press(e.Key, e.KeyModifiers) == true) { e.Handled = true; return; }
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right)
        {
            if (e.KeyModifiers != KeyModifiers.None) return;
            if (_keys.Count == 0) _lastFrame = _clock.Elapsed;
            _keys.Add(e.Key);
            e.Handled = true;
            RequestNextFrameRendering();
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        _keys.Remove(e.Key);
        base.OnKeyUp(e);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        _keys.Clear();
        base.OnLostFocus(e);
    }
}
