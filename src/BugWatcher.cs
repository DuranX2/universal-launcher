using System.ComponentModel;
using System.IO;
using System.Windows.Threading;

namespace UniversalLauncher;

// Waits for the files F8 makes in each game's logs\bugs, and then asks for the description over the paused game.
// The ports know nothing of this: they only have to write a .txt, and a .png of the same name.
public sealed class BugWatcher : IDisposable
{
    readonly List<FileSystemWatcher> watchers = [];
    readonly Dispatcher dispatcher;
    readonly Queue<(Game game, string file, nint window)> waiting = new();
    bool busy;

    public event Action<Bug>? Marked;
    public event Action<string>? Progressed;   // the status or findings of the mark with this .txt changed
    public bool Busy => busy;

    public BugWatcher(List<Game> games, Dispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
        foreach (Game game in games.Where(g => g.Found && g.Collection.Bugs))
        {
            if (WithoutMarks(game)) continue;
            Directory.CreateDirectory(game.BugFolder);
            var w = new FileSystemWatcher(game.BugFolder, "*.txt") { NotifyFilter = NotifyFilters.FileName };
            w.Created += (_, e) =>
            {
                nint window = Native.GetForegroundWindow();
                dispatcher.BeginInvoke(() => { waiting.Enqueue((game, e.FullPath, window)); Next(); });
            };
            w.EnableRaisingEvents = true;
            watchers.Add(w);

            var p = new FileSystemWatcher(game.BugFolder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
            p.Filters.Add("*" + Bug.StatusEnd);
            p.Filters.Add("*" + Bug.FindingsEnd);
            void Tell(string file)
            {
                string? end = new[] { Bug.StatusEnd, Bug.FindingsEnd }.FirstOrDefault(x => file.EndsWith(x, StringComparison.OrdinalIgnoreCase));
                if (end != null) dispatcher.BeginInvoke(() => Progressed?.Invoke(file[..^end.Length] + ".txt"));
            }
            p.Created += (_, e) => Tell(e.FullPath);
            p.Changed += (_, e) => Tell(e.FullPath);
            p.Deleted += (_, e) => Tell(e.FullPath);
            p.Renamed += (_, e) => { Tell(e.OldFullPath); Tell(e.FullPath); };
            p.EnableRaisingEvents = true;
            watchers.Add(p);
        }
    }

    // nothing is written in the folder of a game that knows no marks
    static bool WithoutMarks(Game game) => game.IsAdded && !Directory.Exists(game.BugFolder);

    async void Next()
    {
        if (busy) return;
        busy = true;
        try
        {
            while (waiting.TryDequeue(out var mark))
            {
                await Finished(mark.file, TimeSpan.FromSeconds(5));
                await Finished(Path.ChangeExtension(mark.file, ".png"), TimeSpan.FromSeconds(3));
                if (Bug.Load(mark.game, mark.file) is not { } bug) continue;
                Marked?.Invoke(bug);
                await Ask(bug, mark.window);
            }
        }
        finally { busy = false; }
    }

    // some ports write the .txt first and some the .png: true once the file is there and its writer is done with it
    static async Task<bool> Finished(string file, TimeSpan limit)
    {
        for (DateTime end = DateTime.UtcNow + limit; DateTime.UtcNow < end; await Task.Delay(30))
        {
            try { using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None); if (f.Length > 0) return true; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return false;
    }

    static async Task Ask(Bug bug, nint window)
    {
        bool inFront = window != 0 && Native.PathOf(Native.ProcessOf(window)) is string path && bug.Game.Owns(path);
        var note = new NoteWindow(bug, window);
        note.Show();
        var holds = new List<Native.Hold>();
        try
        {
            if (inFront && bug.Game.Pause)
            {
                // first the game hears that it lost the keyboard, so it lets go of the mouse and of held keys
                await Task.Delay(200);
                // all of its programs: in some ports the window and the game are two
                foreach (var (id, exe) in Native.Running())
                    if (bug.Game.Owns(exe))
                        try { holds.Add(new Native.Hold(id)); } catch (Win32Exception) { note.NotPaused(); }
            }
            string text = await note.Answer;
            if (text != "")
                try { bug.Describe(text); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    await note.Failed(e.Message);
                }
            await KeysUp();
        }
        finally { foreach (var h in holds) h.Dispose(); }
        if (inFront)
        {
            if (Native.IsIconic(window)) Native.ShowWindowAsync(window, 9 /* restore */);
            Native.ComeToFront(window);
            await Task.Delay(150);   // the game's picture is back before the box goes
        }
        note.Finish();
    }

    // the Enter that saved must not reach the game
    static async Task KeysUp()
    {
        for (int i = 0; i < 50 && Enumerable.Range(1, 254).Any(k => (Native.GetAsyncKeyState(k) & 0x8000) != 0); i++) await Task.Delay(20);
    }

    public void Dispose() { foreach (var w in watchers) w.Dispose(); }
}
