using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UniversalLauncher;

// "Keep my desktop resolution": for a game that already comes with the graphics wrapper dgVoodoo, this sets it to draw at the monitor's own
// resolution. (cnc-ddraw was tried too: it leaves the menus of Red Alert 2 small in a corner.) It is the one thing the launcher writes in a game's folder, and only when asked to. The file as it was is kept
// in data\desktop-resolution.json, apart from the settings, so that it can always be put back.
public static partial class Scaling
{
    public class Change
    {
        public string File { get; set; } = "";
        public byte[] Before { get; set; } = [];
        public byte[] After { get; set; } = [];
    }

    static string FileName => Path.Combine(App.Data, "desktop-resolution.json");
    static List<Change>? changes;
    static List<Change> Changes => changes ??= Load();

    static List<Change> Load()
    {
        if (!File.Exists(FileName)) return [];
        try { return JsonSerializer.Deserialize<List<Change>>(File.ReadAllText(FileName)) ?? []; }
        catch (JsonException) { File.Move(FileName, FileName + ".unreadable", true); return []; }
    }

    static void Keep()
    {
        Directory.CreateDirectory(App.Data);
        File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(Changes));
        File.Move(FileName + ".tmp", FileName, true);
    }

    static IEnumerable<string> Folders(Game g) => new[] { g.WorkIn, Path.GetDirectoryName(g.Start) ?? "" }.Where(f => f != "").Distinct(StringComparer.OrdinalIgnoreCase);

    static Change? Of(Game g) => Changes.Find(c => Folders(g).Contains(Path.GetDirectoryName(c.File), StringComparer.OrdinalIgnoreCase));
    public static bool IsOn(Game g) => Of(g) != null;
    public static bool Shares(Game a, Game b) => a != b && Folders(a).Intersect(Folders(b), StringComparer.OrdinalIgnoreCase).Any();

    // the settings file of the game's wrapper, null if it has none or a very old one
    public static string? FileOf(Game g)
    {
        foreach (string folder in Folders(g))
        {
            string conf = Path.Combine(folder, "dgVoodoo.conf");
            if (File.Exists(conf) && Value(Read(conf), "ScalingMode") != null) return conf;
        }
        return null;
    }

    // Latin1 takes every byte as it is and gives it back the same
    static string Read(string file) => Encoding.Latin1.GetString(File.ReadAllBytes(file));

    static Regex Line(string key) => new(@"^([ \t]*" + key + @"[ \t]*=[ \t]*)([^;\r\n]*?)(?=[ \t]*(;[^\r\n]*)?\r?$)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
    static string? Value(string text, string key) => Line(key).Match(text) is { Success: true } m ? m.Groups[2].Value : null;
    static string Set(string text, string key, Func<string, string> to) => Line(key).Replace(text, m => m.Groups[1].Value + to(m.Groups[2].Value));

    // The largest picture that fits the monitor in the game's own shape. A resolution that follows the monitor already stays.
    public static string Scaled(string text)
    {
        text = Set(text, "Resolution", v => v.StartsWith("max", StringComparison.OrdinalIgnoreCase) || v.StartsWith("desktop", StringComparison.OrdinalIgnoreCase) ? v : "max");
        return Set(text, "ScalingMode", v => v.Equals("unspecified", StringComparison.OrdinalIgnoreCase) || v == "" ? "stretched_ar" : v);
    }

    public static void On(Game g)
    {
        if (IsOn(g) || FileOf(g) is not string file) return;
        byte[] before = File.ReadAllBytes(file), after = Encoding.Latin1.GetBytes(Scaled(Encoding.Latin1.GetString(before)));
        var change = new Change { File = file, Before = before, After = after };
        Changes.Add(change);
        try { Keep(); File.WriteAllBytes(file, after); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Changes.Remove(change);
            try { Keep(); } catch (Exception y) when (y is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    public static void Off(Game g) { if (Of(g) is Change c) Off(c); }

    static void Off(Change c)
    {
        // not there: the game is gone, or its drive is not connected. Then the change is not forgotten.
        if (!File.Exists(c.File))
        {
            if (!Directory.Exists(Path.GetPathRoot(c.File))) throw new IOException($"{c.File} was not found. Is that drive connected?");
        }
        else
        {
            byte[] now = File.ReadAllBytes(c.File);
            File.WriteAllBytes(c.File, now.AsSpan().SequenceEqual(c.After) ? c.Before : PutBack(c, now));
        }
        Changes.Remove(c);
        Keep();
    }

    // Something else was changed in it since: then only the lines from here go back, each to what it was.
    static byte[] PutBack(Change c, byte[] now)
    {
        string text = Encoding.Latin1.GetString(now), before = Encoding.Latin1.GetString(c.Before), after = Encoding.Latin1.GetString(c.After);
        foreach (string key in (string[])["Resolution", "ScalingMode"])
        {
            string[] old = [.. Line(key).Matches(before).Select(m => m.Groups[2].Value)], set = [.. Line(key).Matches(after).Select(m => m.Groups[2].Value)];
            int i = 0;
            text = Line(key).Replace(text, m => i++ is var k && k < old.Length && m.Groups[2].Value == set[k] ? m.Groups[1].Value + old[k] : m.Value);
        }
        return Encoding.Latin1.GetBytes(text);
    }

    // after games left the launcher: their files go back to how they were
    public static void Tidy(List<Game> all, List<string> problems)
    {
        foreach (Change c in Changes.ToArray())
        {
            if (all.Any(g => Of(g) == c)) continue;
            try { Off(c); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { problems.Add($"The old settings were not put back: {x.Message}"); }
        }
    }
}
