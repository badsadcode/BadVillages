using System.Diagnostics;
using Avalonia.Threading;
using BadVillages.Core;

namespace BadVillages.App;

/// <summary>
/// Keeps a copy of unsaved work on disk, a moment after each change. A clean close deletes it, so a copy that is still
/// there at the next start comes from a crash.
/// </summary>
public sealed class Recovery
{
    private const string Prefix = "unsaved-", Extension = ".village.json";
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BadVillages");

    private readonly EditorSession _session;
    private readonly string _file = Path.Combine(Folder, $"{Prefix}{Environment.ProcessId}{Extension}");
    private readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromSeconds(1) };
    /// <summary>What came back from the last crash. It is not written again until it changes: if it is what crashes the app, the next start must be a clean one.</summary>
    private VillageRecipe? _recovered;

    public Recovery(EditorSession session)
    {
        _session = session;
        _delay.Tick += (_, _) => Write();
        _session.RecipeChanged += () => { _delay.Stop(); _delay.Start(); };
    }

    /// <summary>Where the work of the last crash stays, also after it was opened.</summary>
    public static string LastCrash => Path.Combine(Folder, "last-crash" + Extension);

    /// <summary>The newest work that a crashed app left behind, or null.</summary>
    public VillageRecipe? Take()
    {
        try
        {
            if (!Directory.Exists(Folder)) return null;
            var left = new DirectoryInfo(Folder).GetFiles(Prefix + "*" + Extension).Where(f => !StillOpen(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            if (left.Count == 0) return null;
            left[0].MoveTo(LastCrash, true);
            return _recovered = VillageRecipe.Load(LastCrash);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or FormatException or System.Text.Json.JsonException) { return null; }
    }

    public void Write()
    {
        _delay.Stop();
        if (_session.Recipe == _recovered) return;
        try
        {
            if (_session.Recipe == _session.Saved) { File.Delete(_file); return; }
            Directory.CreateDirectory(Folder);
            // First beside it, so that a crash in the middle of writing leaves the last good copy.
            File.WriteAllText(_file + ".new", _session.Recipe.ToJson());
            File.Move(_file + ".new", _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // a full disk must not stop anybody from working
    }

    public void Forget()
    {
        _delay.Stop();
        try { File.Delete(_file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static bool StillOpen(string name)
    {
        if (!int.TryParse(name[Prefix.Length..^Extension.Length], out int id)) return false;
        try
        {
            using var process = Process.GetProcessById(id);
            using var me = Process.GetCurrentProcess();
            return process.ProcessName == me.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }
}
