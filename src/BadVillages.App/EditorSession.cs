using BadVillages.Core;

namespace BadVillages.App;

/// <summary>The document: current recipe, undo history, locks and the generated village. Knows nothing about controls.</summary>
public sealed class EditorSession
{
    private readonly Stack<VillageRecipe> _undo = new(), _redo = new();
    private string? _lastEdit;
    private DateTime _lastEditTime;
    private bool _busy, _dirty;

    public VillageRecipe Recipe { get; private set; } = new();
    /// <summary>The recipe as last saved or opened.</summary>
    public VillageRecipe Saved { get; private set; } = new();
    public Village? Village { get; private set; }
    /// <summary>Settings that Surprise me must leave alone.</summary>
    public HashSet<string> Locked { get; } = [];
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool Busy => _busy;

    /// <summary>The recipe was edited or replaced.</summary>
    public event Action? RecipeChanged;
    /// <summary>A new village is ready, or generating started or stopped.</summary>
    public event Action? VillageChanged;
    public event Action<Exception>? Failed;

    /// <summary>Applies one edit. Quick repeats of the same edit (dragging a slider) become one undo step.</summary>
    public void Edit(string key, Func<VillageRecipe, VillageRecipe> change)
    {
        var next = change(Recipe);
        if (next == Recipe) return;
        var now = DateTime.UtcNow;
        if (key != _lastEdit || now - _lastEditTime > TimeSpan.FromSeconds(1)) _undo.Push(Recipe);
        (_lastEdit, _lastEditTime) = (key, now);
        _redo.Clear();
        Set(next);
    }

    /// <summary>An edit that is always its own undo step.</summary>
    public void Replace(VillageRecipe recipe)
    {
        _lastEdit = null;
        Edit("", _ => recipe);
        _lastEdit = null;
    }

    public void Open(VillageRecipe recipe)
    {
        Saved = recipe;
        Replace(recipe);
        RecipeChanged?.Invoke();
    }

    public void MarkSaved(VillageRecipe recipe)
    {
        Saved = recipe;
        RecipeChanged?.Invoke();
    }

    /// <summary>New random values for everything that is not locked, staying in the sensible middle of each range.</summary>
    public void Surprise()
    {
        var random = Random.Shared;
        var next = Recipe with { Seed = NewSeed(Recipe) };
        foreach (var p in VillageParameters.All)
        {
            if (Locked.Contains(p.Key) || VillageParameters.OnlyByHand(p)) continue;
            float usual = p.Get(VillageRecipe.Usual(Recipe.Settlement, Recipe.Shape)), roll = (random.NextSingle() + random.NextSingle()) - 1; // small changes are likelier
            next = p.With(next, usual + roll * (roll > 0 ? (p.Key == "homes" ? MathF.Min(p.Max, usual * 1.6f) : p.Max) - usual : usual - p.Min) * 0.8f);
        }
        Replace(next);
    }

    public ulong NewSeed(VillageRecipe recipe) => Locked.Contains("seed") ? recipe.Seed : (ulong)Random.Shared.Next(1, 1_000_000);

    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);
    public void Start() => Set(Recipe);

    private void Step(Stack<VillageRecipe> from, Stack<VillageRecipe> to)
    {
        if (!from.TryPop(out var recipe)) return;
        to.Push(Recipe);
        _lastEdit = null;
        Set(recipe);
    }

    private void Set(VillageRecipe recipe)
    {
        bool visible = Village is null || recipe with { Name = "" } != Recipe with { Name = "" };
        Recipe = recipe;
        RecipeChanged?.Invoke();
        if (visible) _ = Regenerate();
    }

    /// <summary>Generates off the UI thread. While one is running, newer edits collapse into a single rerun.</summary>
    private async Task Regenerate()
    {
        _dirty = true;
        if (_busy) return;
        _busy = true;
        while (_dirty)
        {
            _dirty = false;
            var recipe = Recipe;
            var last = Village;
            // One recipe that cannot be built must not stop the next one.
            try
            {
                Village = await Task.Run(() => last?.SameOutside(recipe) == true ? last.WithRooms(recipe) : Village.Generate(recipe));
                VillageChanged?.Invoke();
            }
            catch (Exception e) { Failed?.Invoke(e); }
        }
        _busy = false;
        VillageChanged?.Invoke();
    }
}
