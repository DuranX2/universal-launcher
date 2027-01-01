using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace UniversalLauncher;

public class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

// One game of a collection.
public class Game : Observable
{
    public required Collection Collection { get; init; }
    public Info? Added { get; private init; }            // null: it comes from a port.json, and is only changed there
    public bool IsAdded => Added != null;
    public string Key => Added?.Id ?? Title;             // its notes, artwork and last time played are under this in the settings
    public string WorkIn { get; private init; } = "";
    bool exact;                                          // its folder is shared, so only its own program says that it runs
    public bool ShowBugs => Collection.Bugs;
    public string Title { get; private init; } = "";
    public string System { get; private init; } = "";
    public string Note { get; private init; } = "";
    public string Start { get; private init; } = "";     // what Play opens
    public string Args { get; private init; } = "";
    public string Folder { get; private init; } = "";    // programs running from here are the game
    public string BugFolder { get; private init; } = "";
    public string InstallFolder { get; private init; } = "";   // all that belongs to it, moved as a whole
    public string[]? Parts { get; private init; }        // ... or only these folders in it
    public string About { get; private init; } = "";
    public string? Saves { get; private init; }
    public string? SaveRoot { get; private init; }       // for the Save Manager: the save files, and the folder they are in
    public string[] SaveFiles { get; private init; } = [];
    public string HardDisk { get; private init; } = "";  // what to expect from it on a hard disk
    public string Series { get; private init; } = "";    // games of one series stand together, oldest first
    public int Year { get; private init; }               // when the game first came out, 0 if not known
    public DateTime? Played { get; set; }
    public string Kinds { get; set; } = "";              // genres and makers from LaunchBox, for the search
    double seconds;
    public double Seconds { get => seconds; set { seconds = value; Changed(nameof(PlayedText)); } }
    public double CardSeconds => Whole.Sum(g => g.Seconds);
    public string PlayedText => Played is not DateTime when ? "" : (Seconds < 60 ? "Played for less than a minute" : Seconds < 3600 ? $"Played for {(int)Seconds / 60} min"
        : $"Played for {(int)Seconds / 3600} h {(int)Seconds / 60 % 60} min") + (Running ? "" : $", last on {when:D}");
    public string? Screenshot { get; private init; }
    public string? OwnPicture { get; private init; }     // the port's: its box art, or the screenshot if it has none
    string? picture;
    public string? Picture { get => picture; set { picture = value; StackChanged(); foreach (Game g in Stack) g.StackChanged(); } }
    public string? Shown => Picture ?? Main?.Picture;    // an expansion without a picture has that of its main game
    public System.Windows.Media.ImageSource? Icon => Shown == null ? Native.IconOf(Start) : null;   // better than an empty card
    public bool HasCover => Shown != null && Shown != Screenshot;
    public string CoverTip => Note == "" ? "About and notes" : Note;
    public bool Pause { get; private init; } = true;     // hold the game still while a bug is described

    public bool Found => File.Exists(Start);
    public bool Missing => !Found;
    public string Problem => Found ? "" : "Not found: " + Start + (Directory.Exists(Path.GetPathRoot(Start)) ? "" : ". Is that drive connected?");

    bool running;
    public bool Running
    {
        get => running;
        set { if (running == value) return; running = value; Changed(); Changed(nameof(PlayText)); Changed(nameof(PlayedText)); Changed(nameof(CanPlay)); StackChanged(); Main?.StackChanged(); }
    }
    public string PlayText => Running ? "Running" : "Play";
    public bool CanPlay => Found && !Running;

    // A main game has its expansions here, and its card stands for all of them. An expansion has only Main. See Stacks.
    public Game? Main { get; set; }
    public Game[] Stack { get; set; } = [];
    public IEnumerable<Game> Whole => Stack.Prepend(this);
    public bool IsStack => Stack.Length > 0;
    public string StackText => Stack.Length == 1 ? "1 expansion" : Stack.Length + " expansions";
    public string CardPlayText => Whole.Any(g => g.Running) ? "Running" : "Play";
    public bool CardCanPlay => Whole.Any(g => g.CanPlay);
    public DateTime? CardPlayed => Whole.Max(g => g.Played);
    public string ShortTitle => Main != null && Title.StartsWith(Main.Title, StringComparison.OrdinalIgnoreCase) && Title[Main.Title.Length..].TrimStart(' ', ':', '-') is { Length: > 0 } rest ? rest : Title;
    public void StackChanged()
    {
        foreach (string name in (string[])[nameof(Picture), nameof(Shown), nameof(HasCover), nameof(Icon), nameof(Main), nameof(IsStack), nameof(StackText), nameof(CardPlayText), nameof(CardCanPlay)]) Changed(name);
    }

    bool listed = true;
    public bool Listed { get => listed; set { if (listed == value) return; listed = value; Changed(); } }   // its card is shown

    int bugCount;
    public int BugCount
    {
        get => bugCount;
        set { bugCount = value; Changed(); Changed(nameof(BugText)); }
    }
    public string BugText => BugCount switch { 0 => "No bugs", 1 => "1 bug", _ => BugCount + " bugs" };

    // the games that were added to a collection, and every folder in its own folder that has a port.json: one game, or a list of them
    public static List<Game> Load(Collection collection, Settings settings, List<string> problems)
    {
        var games = new List<Game>();
        foreach (Info i in collection.Added)
            try { games.Add(From(i, Path.GetDirectoryName(i.Start)!, collection, settings, i)); }
            catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { problems.Add($"{i.Title}: {e.Message}"); }
        if (collection.Folder is not string root) return [.. ByName(games)];
        if (!Directory.Exists(root)) { problems.Add($"{root} was not found, so some games of {collection.Name} are missing."); return [.. ByName(games)]; }
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip };
        // a moved game's folder may be gone from here
        var dirs = Directory.GetDirectories(root).Union(settings.Moves.Select(m => m.From).Where(f => string.Equals(Path.GetDirectoryName(f), root.TrimEnd('\\'),
            StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
        foreach (string dir in dirs)
        {
            string file = settings.Now(Path.Combine(dir, "port.json"));
            string? known = settings.Moves.Find(m => string.Equals(m.From, dir, StringComparison.OrdinalIgnoreCase))?.Info;
            if (!File.Exists(file) && known == null) continue;
            try
            {
                string text = File.Exists(file) ? File.ReadAllText(file) : known!;
                bool list = text.TrimStart().StartsWith('[');
                Info[] infos = list ? JsonSerializer.Deserialize<Info[]>(text, json)! : [JsonSerializer.Deserialize<Info>(text, json)!];
                foreach (Info i in infos)
                {
                    if (string.IsNullOrWhiteSpace(i.Title) || string.IsNullOrWhiteSpace(i.Start)) throw new JsonException("title and start are needed");
                    games.Add(From(i, dir, collection, settings, null));
                }
            }
            catch (Exception e) { problems.Add($"{file}: {e.Message}"); }
        }
        return [.. ByName(games)];
    }

    static Game From(Info i, string dir, Collection collection, Settings settings, Info? added)
    {
        string Full(string path) => settings.Now(Path.GetFullPath(Environment.ExpandEnvironmentVariables(path), dir));
        string start = Full(i.Start), here = settings.Now(dir);
        string folder = i.Folder == null ? Path.GetDirectoryName(start)! : Full(i.Folder);
        string? Existing(string? path) => path != null && File.Exists(Full(path)) ? Full(path) : null;
        string? screenshot = Existing(i.Picture), own = Existing(i.Box) ?? screenshot;
        settings.Games.TryGetValue(added?.Id ?? i.Title, out var extra);
        string? chosen = extra?.Picture == null ? null : Path.Combine(App.Data, extra.Picture);
        return new Game
        {
            Collection = collection, Added = added, WorkIn = i.WorkIn == null ? Path.GetDirectoryName(start)! : Full(i.WorkIn),
            Title = i.Title, System = i.System ?? "", Note = i.Note ?? "", Start = start, Args = i.Args ?? "", Folder = folder,
            BugFolder = i.Bugs == null ? Path.Combine(folder, "logs", "bugs") : Full(i.Bugs),
            Screenshot = screenshot, OwnPicture = own, Picture = File.Exists(chosen) ? chosen : own, About = i.About ?? "", Saves = i.Saves == null ? null : Full(i.Saves),
            SaveRoot = (i.SaveRoot ?? i.Saves) is string saveRoot ? Full(saveRoot) : null, SaveFiles = i.SaveFiles ?? [],
            Series = i.Series ?? i.Title, Year = i.Year ?? 0, Played = extra?.Played, Seconds = extra?.Seconds ?? 0,
            HardDisk = i.HardDisk ?? "", Parts = i.Parts, InstallFolder = i.Install != null ? Full(i.Install) : Settings.Within(start, here) ? here : folder, Pause = i.Pause ?? true,
        };
    }

    // Two added games can share a folder, or the folder of one can be in that of another. Then a program in it does not say which one runs.
    public static void FindShared(List<Game> all)
    {
        foreach (Game g in all.Where(g => g.IsAdded))
            g.exact = Path.GetPathRoot(g.Folder) == g.Folder || all.Any(o => o != g && (Settings.Within(o.Folder, g.Folder) || Settings.Within(g.Folder, o.Folder)));
    }

    // "Game 2" before "Game 10"
    public static readonly StringComparer Names = StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    public static IOrderedEnumerable<Game> ByName(IEnumerable<Game> games) => games.OrderBy(g => g.Series, Names).ThenBy(g => g.Year).ThenBy(g => g.Title, Names);

    // The choices of "Sort by". Each gets the games by name, and leaves equal ones in that order.
    public static readonly Dictionary<string, Func<IEnumerable<Game>, IEnumerable<Game>>> Sorts = new()
    {
        ["Name"] = games => games,
        ["Recently played"] = games => games.OrderByDescending(g => g.CardPlayed),
        ["Most played"] = games => games.OrderByDescending(g => (int)g.CardSeconds / 60),
        ["Oldest first"] = games => games.OrderBy(g => g.Year == 0 ? int.MaxValue : g.Year),
        ["Newest first"] = games => games.OrderByDescending(g => g.Year),
        ["System"] = games => games.OrderBy(g => g.System, Names),
        ["Most bugs"] = games => games.OrderByDescending(g => g.BugCount),
    };

    public void Play() => Process.Start(new ProcessStartInfo(Start, Args)
    {
        UseShellExecute = true, WorkingDirectory = WorkIn,
        WindowStyle = Start.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) ? ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal,
    });

    public bool Owns(string exe) => exact ? exe.Equals(Start, StringComparison.OrdinalIgnoreCase) : exe.StartsWith(Folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
}
