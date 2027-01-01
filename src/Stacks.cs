using System.IO;

namespace UniversalLauncher;

// Expansions under their main game: one card for all of them. Which game is under which is kept in the settings, by Game.Key.
public static class Stacks
{
    public static void Link(List<Game> games, Settings settings)
    {
        foreach (Game g in games) { g.Main = null; g.Stack = []; }
        foreach (var its in games.GroupBy(g => g.Collection))
        {
            var byKey = new Dictionary<string, Game>();
            foreach (Game g in its) byKey.TryAdd(g.Key, g);
            string? Above(Game g) => settings.Games.TryGetValue(g.Key, out var extra) ? extra.Under : null;
            // a main game that is not there, or is itself under another one, leaves it a card of its own
            foreach (Game g in its)
                if (Above(g) is string key && byKey.TryGetValue(key, out Game? main) && main != g && Above(main) is null) g.Main = main;
            foreach (var stack in its.Where(g => g.Main != null).GroupBy(g => g.Main!)) stack.Key.Stack = [.. Game.ByName(stack)];
        }
        foreach (Game g in games) g.StackChanged();
    }

    // what was under it comes along: there is only one level
    public static void Put(Game game, Game main, Settings settings)
    {
        if (main.Main != null) main = main.Main;
        if (main == game) return;
        foreach (Game g in game.Stack) settings.For(g).Under = main.Key;
        settings.For(game).Under = main.Key;
        settings.For(main).Under = null;
    }

    public static void Free(Game game, Settings settings) => settings.For(game).Under = null;

    public class Suggestion(Game game, Game main, bool sure)
    {
        public Game Game => game;
        public Game Main => main;
        public bool Chosen { get; set; } = sure;
        public string Title => game.Title;
        public string Hint => "under " + main.Title;
    }

    // Guesses: "Game: More" belongs to "Game", and so does what is in the folder of an older game of the same series.
    // Only those installed together are sure: a sequel can be named like an expansion too.
    public static List<Suggestion> Suggest(IEnumerable<Game> collection)
    {
        Game[] loose = [.. collection.Where(g => g.Main == null)];
        var found = new Dictionary<Game, (Game main, bool sure)>();
        foreach (Game g in loose.Where(g => g.Stack.Length == 0))
        {
            var others = loose.Where(o => o != g);
            if (others.Where(o => NamedAfter(g, o)).OrderByDescending(o => o.Title.Length).FirstOrDefault() is Game named) found[g] = (named, Together(g, named, loose));
            else if (!IsDosBox(g) && others.Where(o => !IsDosBox(o) && Settings.Within(Dir(g), Dir(o)) && Before(o, g) && loose.Count(x => Settings.Within(Dir(x), Dir(o))) <= 12)
                .OrderByDescending(o => Dir(o).Length).ThenBy(o => o.Year == 0 ? int.MaxValue : o.Year).ThenBy(o => o.Title.Length).FirstOrDefault() is Game host)
                found[g] = (host, host.Year > 0 && g.Year > host.Year && g.Series.Equals(host.Series, StringComparison.OrdinalIgnoreCase));
        }
        // the main game of one can itself have been found to belong to another
        Game Top(Game g) { for (int i = 0; i < 9 && found.TryGetValue(g, out var up); i++) g = up.main; return g; }
        return [.. found.Select(f => new Suggestion(f.Key, Top(f.Value.main), f.Value.sure)).Where(s => s.Game != s.Main)
            .OrderByDescending(s => s.Chosen).ThenBy(s => s.Main.Title, Game.Names).ThenBy(s => s.Game.Year).ThenBy(s => s.Title, Game.Names)];
    }

    // somewhere in one folder that has few other games
    static bool Together(Game a, Game b, Game[] all)
    {
        string? top = Dir(b);
        while (top != null && !Settings.Within(Dir(a), top)) top = Path.GetDirectoryName(top);
        return top != null && Path.GetPathRoot(top) != top && !IsDosBox(a) && all.Count(g => Settings.Within(Dir(g), top)) <= 12;
    }

    static string Dir(Game g) => Path.GetDirectoryName(g.Start) ?? g.Folder;
    static bool IsDosBox(Game g) => Path.GetFileName(g.Start).Contains("dosbox", StringComparison.OrdinalIgnoreCase);

    // in one folder only one of two can be the main game
    static bool Before(Game a, Game b) => !Settings.Within(Dir(a), Dir(b))
        || (a.Year == 0 ? int.MaxValue : a.Year, a.Title.Length, a.Title, a.Key).CompareTo((b.Year == 0 ? int.MaxValue : b.Year, b.Title.Length, b.Title, b.Key)) < 0;

    // "Saga II: The Quest" after "Saga II", and in one series after "The World: Saga II" too
    static bool NamedAfter(Game game, Game other)
    {
        string title = game.Title, main = other.Title;
        bool series = game.Series.Equals(other.Series, StringComparison.OrdinalIgnoreCase);
        foreach (string part in (string[])[": ", " - "])
            for (int i = title.IndexOf(part, StringComparison.Ordinal); i > 0; i = title.IndexOf(part, i + 1, StringComparison.Ordinal))
            {
                string first = title[..i];
                if (main.Equals(first, StringComparison.OrdinalIgnoreCase) 
                    || series && (main.EndsWith(": " + first, StringComparison.OrdinalIgnoreCase) || main.EndsWith(" - " + first, StringComparison.OrdinalIgnoreCase))) return true;
            }
        return false;
    }
}
