using Avalonia;
using Avalonia.Input;

namespace BadVillages.App;

/// <summary>Gets every mouse and key event of the view first. Whatever it turns down moves the camera.</summary>
public interface IViewportEditor
{
    bool Press(Point at, int clicks);
    /// <param name="held">Whether the left button is down.</param>
    bool Move(Point at, bool held);
    bool Release(Point at);
    bool Press(Key key, KeyModifiers modifiers);
}

/// <summary>Shares the mouse between buildings and drawn lines. With nothing else picked, whatever is under the mouse gets it.</summary>
public sealed class EditTools(BuildingEditor buildings, SketchEditor lines) : IViewportEditor
{
    /// <summary>False while the village on the screen is out of date and nobody knows yet what stands where.</summary>
    public Func<bool> Ready { get; set; } = () => true;
    public event Action? NotReady;

    private bool Selecting => lines.Tool == SketchTool.Move && !buildings.Placing;

    public bool Press(Point at, int clicks)
    {
        if (!lines.IsVisible) return false;
        if (!Ready()) { NotReady?.Invoke(); return true; }
        if (buildings.Placing) return buildings.Press(at);
        if (!Selecting) return lines.Press(at, clicks);
        if (clicks == 2 && buildings.Open(at)) { lines.Reset(); return true; }
        if (buildings.Press(at)) { lines.Reset(); return true; }
        return lines.Press(at, clicks);
    }

    public bool Move(Point at, bool held)
    {
        if (!lines.IsVisible) return false;
        if (buildings.Placing || buildings.Dragging) return buildings.Move(at, held);
        if (Selecting && !held) buildings.Move(at, false);
        return lines.Move(at, held);
    }

    public bool Release(Point at)
    {
        if (!lines.IsVisible) return false;
        return buildings.Placing || buildings.Dragging ? buildings.Release() : lines.Release(at);
    }

    public bool Press(Key key, KeyModifiers modifiers) => lines.IsVisible && (buildings.Press(key, modifiers) || lines.Press(key, modifiers));
}
