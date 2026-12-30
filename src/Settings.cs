using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UniversalLauncher;

// A game as a port.json describes it, or as it was added in the launcher. README.md lists the fields.
public record Info(string Title, string Start, string? Args, string? Folder, string? Bugs, string? Picture, string? Box, string? System, string? Note, bool? Pause,
    string? About, string? Saves, string? Install, string[]? Parts, string? HardDisk, string? SaveRoot, string[]? SaveFiles, string? Series, int? Year,
    string? WorkIn = null, string? Id = null);

// Games that belong together, with a look of their own.
public class Collection
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = Colors[0];
    public string? Background { get; set; }         // a picture in data\artwork
    public string? Folder { get; set; }             // the games in it that have a port.json show by themselves
    public bool Bugs { get; set; }                  // ask what is wrong when a game marks a bug
    public bool Saves { get; set; }                 // tell the Emulator Save Manager where the saves are
    public string? Sort { get; set; }               // one of Game.Sorts
    public List<Info> Added { get; set; } = [];     // the games that were added by hand or by a scan

    [JsonIgnore] public int Count { get; set; }

    public static string[] Colors { get; } = ["#4CC2FF", "#3DDC97", "#F2D45C", "#FFB35C", "#FF8A80", "#C4A1FF", "#B8C0CC"];
}

// All that is changed in the launcher, in data\settings.json. The games' own files are never written.
public class Settings
{
    public class Extra { public string? Picture { get; set; } public string Notes { get; set; } = ""; public DateTime? Played { get; set; } }

    // A game folder that was put on another drive. From is where its port.json and paths say it is, At is where it is now.
    public class Move
    {
        public string From { get; set; } = "";
        public string At { get; set; } = "";
        public string? Old { get; set; }        // the copy that is not used any more, until it is deleted
        public string[]? Parts { get; set; }    // only these folders in it belong to the game
        public DateTime When { get; set; }
        public string? Info { get; set; }       // its port.json, to still show the game while its drive is not connected
    }

    public List<Collection> Collections { get; set; } = [];
    public string? Open { get; set; }               // the collection that was shown last
    public Dictionary<string, Extra> Games { get; set; } = [];   // by Game.Key
    public List<Move> Moves { get; set; } = [];
    public string? LaunchBox { get; set; }          // its folder, if it is not found by itself
    public string? SaveManager { get; set; }        // the Emulator Save Manager to open, if not the installed one
    public string? Sort { get; set; }               // only read, from the Port Launcher: each collection has its own now

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    static string FileName => Path.Combine(App.Data, "settings.json");

    public static Settings Load(List<string> problems)
    {
        Settings s;
        try { s = File.Exists(FileName) ? Read(FileName) : new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            // kept aside, so that the next save does not wipe what is in it
            string aside = FileName + ".unreadable";
            try { File.Copy(FileName, aside, true); } catch (IOException) { }
            problems.Add($"{FileName} could not be read ({e.Message}). A copy is in {aside}.");
            s = new();
        }
        if (s.Collections.Count == 0) s.Collections.Add(new() { Name = "My games" });
        return s;
    }

    static Settings Read(string file) => JsonSerializer.Deserialize<Settings>(File.ReadAllText(file)) ?? throw new JsonException("it is empty");

    // Takes over a Port Launcher, the program this one grew out of: its games as a collection, notes, artwork and moves.
    // Its folder is only read.
    public static void Import(string launcher)
    {
        launcher = Path.GetFullPath(launcher).TrimEnd('\\');
        string root = Path.GetDirectoryName(launcher)!, file = Path.Combine(launcher, "data", "settings.json"), art = Path.Combine(launcher, "data", "artwork");
        Settings now = File.Exists(FileName) ? Read(FileName) : new();
        if (now.Collections.Any(c => string.Equals(c.Folder?.TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase))) throw new IOException($"The games in {root} are already a collection.");
        Settings old = File.Exists(file) ? Read(file) : new();
        now.Collections.Insert(0, new() { Name = now.FreeName("PC Ports"), Color = Collection.Colors[1], Folder = root, Bugs = true, Saves = true, Sort = old.Sort });
        foreach (var (title, extra) in old.Games) now.Games.TryAdd(title, extra);
        now.Moves.AddRange(old.Moves.Where(m => !now.Moves.Any(n => string.Equals(n.From, m.From, StringComparison.OrdinalIgnoreCase))));
        now.SaveManager ??= old.SaveManager;
        if (Directory.Exists(art))
        {
            Directory.CreateDirectory(Path.Combine(App.Data, "artwork"));
            foreach (string f in Directory.GetFiles(art)) File.Copy(f, Path.Combine(App.Data, "artwork", Path.GetFileName(f)), true);
        }
        now.Save();
    }

    public string FreeName(string name)
    {
        string free = name;
        for (int i = 2; Collections.Any(c => c.Name.Equals(free, StringComparison.OrdinalIgnoreCase)); i++) free = $"{name} {i}";
        return free;
    }

    public void Save()
    {
        Directory.CreateDirectory(App.Data);
        File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this, Json));
        File.Move(FileName + ".tmp", FileName, true);
    }

    public Extra For(Game game) => For(game.Key);
    public Extra For(string key)
    {
        if (!Games.TryGetValue(key, out var extra)) Games[key] = extra = new();
        return extra;
    }

    // a picture is copied, so the chosen file may go. Returns the name to keep in the settings.
    public static string KeepPicture(string file)
    {
        Directory.CreateDirectory(Path.Combine(App.Data, "artwork"));
        string name = Path.Combine("artwork", $"{Guid.NewGuid():N}{Path.GetExtension(file)}");
        File.Copy(file, Path.Combine(App.Data, name));
        return name;
    }

    public static bool Within(string path, string folder) =>
        (path.TrimEnd('\\') + "\\").StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    // where a path from a port.json is now
    public string Now(string path)
    {
        Move? m = Moves.Find(m => Within(path, m.From));
        return m == null ? path : Path.GetFullPath(m.At.TrimEnd('\\') + path[m.From.TrimEnd('\\').Length..]);
    }

    public Move? MoveOf(string folder) => Moves.Find(m => string.Equals(m.At, folder, StringComparison.OrdinalIgnoreCase));
}
