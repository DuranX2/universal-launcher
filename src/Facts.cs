using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace UniversalLauncher;

// What LaunchBox knows about a game: description, genre, makers and screenshots, from the database on this PC. It is only read.
public static partial class Facts
{
    // one entry of the database, enough to choose by
    public record Entry(int Id, string Title, string Platform, int Year)
    {
        public string Where => Platform + (Year == 0 ? "" : $", {Year}");
    }

    public record Page(Entry Entry, string Text, string Genres, string Developer, string Publisher, int Players, string Rated, string[] Shots)
    {
        // one line, without what is not known
        public string Line => string.Join("  \u00b7  ", new[]
        {
            Genres.Replace("; ", ", "), Developer == "" ? "" : "Made by " + Developer, Publisher == "" || Publisher == Developer ? "" : "Published by " + Publisher,
            Entry.Year == 0 ? "" : Entry.Year.ToString(), Players > 1 ? $"Up to {Players} players" : Players == 1 ? "1 player" : "", Rated,
        }.Where(s => s != ""));
    }

    public static string Pictures { get; set; } = "https://images.launchbox-app.com/";   // another place only for tests
    const int MostShots = 5, LargestShot = 20 << 20;

    static readonly Lock reading = new();
    static string? readFrom;
    static ILookup<string, Entry>? byName;
    static List<Entry> entries = [];

    static string FileOf(string folder) => Path.Combine(folder, "Metadata", "LaunchBox.Metadata.db");
    public static bool Exists(string? folder) => folder != null && File.Exists(FileOf(folder));

    // names alone, for all games: about a second, once
    static ILookup<string, Entry> Names(string folder)
    {
        lock (reading)
        {
            if (byName != null && readFrom == folder) return byName;
            using var db = new Db(FileOf(folder));
            var found = new Dictionary<int, Entry>();
            db.Read("select DatabaseID, Name, Platform, ReleaseDate, ReleaseYear from Games", r =>
                found[r.Int(0)] = new(r.Int(0), r.Text(1), r.Text(2), r.Text(3) is { Length: >= 4 } date && int.TryParse(date[..4], out int y) ? y : r.Int(4)));
            var names = found.Values.Select(e => (name: Search.Plain(e.Title), e)).ToList();
            db.Read("select DatabaseID, AlternateName from GameAlternateTitles", r => { if (found.TryGetValue(r.Int(0), out var e)) names.Add((Search.Plain(r.Text(1)), e)); });
            entries = [.. found.Values];
            readFrom = folder;
            return byName = names.Where(n => n.name != "").Distinct().ToLookup(n => n.name, n => n.e);
        }
    }

    static bool OnPc(string system) => system is "" or "Windows" or "DOS" or "MS-DOS" or "PC";

    // 0: the game's own system
    static int Away(Entry e, string system) => OnPc(system) ? e.Platform is "Windows" or "MS-DOS" ? 0 : 1
        : LaunchBox.Plain(e.Platform).EndsWith(LaunchBox.Plain(system)) ? 0 : 1;

    // Only for the same title, and not from quite another year: wrong facts are worse than none.
    public static Entry? Best(string folder, string title, string system, int year)
    {
        int Years(Entry e) => year == 0 || e.Year == 0 ? 1 : Math.Abs(e.Year - year);
        return Names(folder)[Search.Plain(title)].Where(e => Years(e) <= 3).OrderBy(e => Away(e, system)).ThenBy(Years).ThenBy(e => e.Id).FirstOrDefault();
    }

    public static List<Entry> Find(string folder, string text, string system)
    {
        Names(folder);
        var search = new Search(text);
        string all = Search.Plain(text);
        return search.Empty ? [] : [.. entries.Where(e => search.Fits(e.Title, e.Title, e.Platform, e.Year)).OrderBy(e => Away(e, system))
            .ThenBy(e => Search.Plain(e.Title) is var p && p == all ? 0 : p.StartsWith(all) ? 1 : 2).ThenBy(e => e.Title, Game.Names).ThenBy(e => e.Year).Take(100)];
    }

    // genres and makers of many games, for the search; chosen: the entry picked by hand, 0 for none
    public static Dictionary<string, string> Kinds(string folder, IEnumerable<(string key, string title, string system, int year, int? chosen)> games)
    {
        var kinds = new Dictionary<string, string>();
        Names(folder);
        using var db = new Db(FileOf(folder));
        foreach (var (key, title, system, year, chosen) in games)
            if ((chosen ?? Best(folder, title, system, year)?.Id) is int id and not 0)
                db.Read("select Genres, Developer, Publisher from Games where DatabaseID = " + id, r => kinds[key] = $"{r.Text(0)} {r.Text(1)} {r.Text(2)}");
        return kinds;
    }

    public static Page? Read(string folder, int id)
    {
        Names(folder);
        if (entries.Find(e => e.Id == id) is not Entry entry) return null;
        using var db = new Db(FileOf(folder));
        Page? page = null;
        var shots = new List<(int, string)>();
        db.Read("select FileName, Type from GameImages where DatabaseId = " + id + " and Type in ('Screenshot - Gameplay', 'Screenshot - Game Title')", r =>
        {
            if (PictureName().IsMatch(r.Text(0))) shots.Add((r.Text(1).EndsWith("Title") ? 1 : 0, r.Text(0)));
        });
        db.Read("select Overview, Genres, Developer, Publisher, MaxPlayers, ESRB from Games where DatabaseID = " + id, r =>
            page = new(entry, r.Text(0).Replace("\r\n", "\n").Trim(), r.Text(1), r.Text(2), r.Text(3), r.Int(4), r.Text(5) is "Not Rated" or "RP - Rating Pending" ? "" : r.Text(5),
                [.. shots.OrderBy(s => s.Item1).Select(s => s.Item2).Take(MostShots)]));
        return page;
    }

    // it becomes a file name here and part of an address
    [GeneratedRegex(@"^[A-Za-z0-9\-_]{1,100}\.(png|jpg|jpeg|webp|gif|bmp)$", RegexOptions.IgnoreCase)] private static partial Regex PictureName();

    static string ShotFolder(Page p) => Path.Combine(App.Data, "screenshots", p.Entry.Id.ToString());
    public static string[] Kept(Page p) => [.. p.Shots.Select(s => Path.Combine(ShotFolder(p), s)).Where(File.Exists)];

    static readonly HttpClient web = new() { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = LargestShot };

    // the screenshots that are not here yet, one after the other; they stay in data
    public static async Task Fetch(Page p, CancellationToken stop)
    {
        Directory.CreateDirectory(ShotFolder(p));
        foreach (string shot in p.Shots)
        {
            string file = Path.Combine(ShotFolder(p), shot);
            if (File.Exists(file)) continue;
            byte[] got = await web.GetByteArrayAsync(Pictures + shot, stop);
            await File.WriteAllBytesAsync(file + ".part", got, stop);
            if (PictureConverter.Read(file + ".part", 64) == null) { File.Delete(file + ".part"); continue; }
            File.Move(file + ".part", file, true);
        }
    }

    public class Failed(string why) : IOException(why);

    // The SQLite that comes with Windows, just enough of it to read.
    sealed class Db : IDisposable
    {
        const string Dll = "winsqlite3.dll";
        [DllImport(Dll)] static extern int sqlite3_open_v2(byte[] file, out nint db, int flags, nint vfs);
        [DllImport(Dll)] static extern int sqlite3_close_v2(nint db);
        [DllImport(Dll)] static extern int sqlite3_busy_timeout(nint db, int ms);
        [DllImport(Dll)] static extern int sqlite3_prepare_v2(nint db, byte[] sql, int length, out nint statement, nint tail);
        [DllImport(Dll)] static extern int sqlite3_step(nint statement);
        [DllImport(Dll)] static extern int sqlite3_finalize(nint statement);
        [DllImport(Dll)] static extern nint sqlite3_column_text(nint statement, int column);
        [DllImport(Dll)] static extern int sqlite3_column_bytes(nint statement, int column);
        [DllImport(Dll)] static extern int sqlite3_column_int(nint statement, int column);
        [DllImport(Dll)] static extern nint sqlite3_errmsg(nint db);

        readonly nint db;

        public Db(string file)
        {
            if (sqlite3_open_v2(Encoding.UTF8.GetBytes(file + "\0"), out db, 1 /* read only */, 0) != 0) { string why = Why(); Dispose(); throw new Failed(why); }
            sqlite3_busy_timeout(db, 3000);
        }

        string Why() => "LaunchBox's database could not be read: " + (db == 0 ? "no memory" : Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));

        public readonly struct Row(nint statement)
        {
            public string Text(int column) => sqlite3_column_text(statement, column) is var p && p == 0 ? "" : Marshal.PtrToStringUTF8(p, sqlite3_column_bytes(statement, column));
            public int Int(int column) => sqlite3_column_int(statement, column);
        }

        public void Read(string sql, Action<Row> row)
        {
            if (sqlite3_prepare_v2(db, Encoding.UTF8.GetBytes(sql + "\0"), -1, out nint statement, 0) != 0) throw new Failed(Why());
            try
            {
                int state;
                while ((state = sqlite3_step(statement)) == 100 /* a row */) row(new(statement));
                if (state != 101 /* done */) throw new Failed(Why());
            }
            finally { sqlite3_finalize(statement); }
        }

        public void Dispose() { if (db != 0) sqlite3_close_v2(db); }
    }
}
