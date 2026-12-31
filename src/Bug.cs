using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace UniversalLauncher;

// One F8 mark: the .txt a port wrote in its logs\bugs, and the .png beside it. The description lives in that .txt, under the
// "What went wrong" line the ports leave for it, so there is no second copy to keep in step.
// Where the bug stands and what was found about it are two small files beside it (see README.md). Another program can write them while the
// launcher is open, so each is read again when it changes, and the player's text is never in a file that others write.
public partial class Bug : Observable
{
    const string Heading = "What went wrong:";
    const string End = "(end of the description)";

    public const string StatusEnd = ".status", FindingsEnd = ".findings.md";
    public static string[] Statuses { get; } = ["New", "Looking into it", "Ready to retest", "Fixed", "Won't fix"];

    public required Game Game { get; init; }
    public required string TextFile { get; init; }
    public DateTime When { get; private set; }
    public string WhenText => When.ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture);
    public string PictureFile => Path.ChangeExtension(TextFile, ".png");
    public string? Picture => File.Exists(PictureFile) ? PictureFile : null;
    public string Place { get; private set; } = "";
    public string Details { get; private set; } = "";
    public string Description { get; private set; } = "";
    public string Summary => Description == "" ? "Not described yet" : Description.ReplaceLineEndings(" ");
    public bool Described => Description != "";

    public string StatusFile => Path.ChangeExtension(TextFile, StatusEnd);
    public string FindingsFile => Path.ChangeExtension(TextFile, FindingsEnd);
    public string Status { get; private set; } = Statuses[0];
    public string Findings { get; private set; } = "";
    public bool HasFindings => Findings != "";

    [GeneratedRegex(@"(\d{4})-?(\d\d)-?(\d\d)[-_](\d\d)-?(\d\d)-?(\d\d)")] private static partial Regex Stamp();
    [GeneratedRegex(@"^What went wrong( \(write it here\))?:\s*$")] private static partial Regex HeadingLine();
    [GeneratedRegex(@"^\s*(Level|Mission|Chapter|Map)\b.*$", RegexOptions.IgnoreCase)] private static partial Regex PlaceLine();

    public static Bug? Load(Game game, string file)
    {
        try
        {
            var bug = new Bug { Game = game, TextFile = file };
            Match m = Stamp().Match(Path.GetFileName(file));
            bug.When = m.Success && DateTime.TryParseExact(string.Concat(m.Groups.Values.Skip(1).Select(g => g.Value)), "yyyyMMddHHmmss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t) ? t : File.GetLastWriteTime(file);
            bug.Read();
            bug.ReadProgress();
            return bug;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public void Read()
    {
        var (lines, _, _) = ReadLines();
        var (from, to, _) = Find(lines);
        Description = from < 0 ? "" : string.Join("\n", lines[from..to]).Trim();
        List<string> rest = from < 0 ? lines : [.. lines.Take(from - 1), .. lines.Skip(to).SkipWhile(l => l == End || l.Trim() == "")];
        Details = string.Join("\n", rest).Trim();
        // the ports say where the player was right after this line, or else in a line that starts with the level
        int about = rest.IndexOf("The game");
        Place = (about >= 0 && about + 1 < rest.Count ? rest[about + 1] : rest.Find(l => PlaceLine().IsMatch(l)) ?? "").Trim();
        Changed(nameof(Description)); Changed(nameof(Summary)); Changed(nameof(Described)); Changed(nameof(Picture));
    }

    // no file: New, without findings. A file that cannot be read just now leaves what is shown.
    public void ReadProgress()
    {
        if (ReadShared(StatusFile) is string s)
        {
            s = s.Trim().Replace('\u2019', '\'');
            Status = Statuses.FirstOrDefault(x => x.Equals(s, StringComparison.OrdinalIgnoreCase)) ?? Statuses[0];
            Changed(nameof(Status));
        }
        if (ReadShared(FindingsFile) is string f)
        {
            Findings = f.ReplaceLineEndings("\n").Trim();
            Changed(nameof(Findings)); Changed(nameof(HasFindings));
        }
    }

    // never in the way of a program that is writing or replacing the file; its last change is seen again
    static string? ReadShared(string file)
    {
        try
        {
            using var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return r.ReadToEnd();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public void SetStatus(string status)
    {
        File.WriteAllText(StatusFile, status + "\n");   // not moved over: that is refused while another program reads it
        ReadProgress();
    }

    public void Describe(string text)
    {
        text = text.ReplaceLineEndings("\n").Trim();
        var (lines, encoding, newline) = ReadLines();
        var (from, to, marked) = Find(lines);
        // a line of the text that looks like our end line would cut it short when read back
        var said = text.Split('\n').Select(l => l == End ? l + " " : l);
        List<string> all;
        if (from < 0) all = [Heading, .. said, End, "", .. lines];
        else all = [.. lines.Take(from), .. said, End, .. marked ? lines.Skip(to + 1) : lines.Skip(to).Prepend("")];
        string content = string.Join(newline, all);
        if (encoding is not UTF8Encoding && content.Any(c => c > 255)) encoding = new UTF8Encoding(false);
        string temp = TextFile + ".tmp";
        File.WriteAllText(temp, content, encoding);
        File.Move(temp, TextFile, true);   // whole or not at all
        Read();
    }

    // the lines of the description: [from, to). marked: our end line is at "to".
    static (int from, int to, bool marked) Find(List<string> lines)
    {
        int from = lines.FindIndex(l => HeadingLine().IsMatch(l)) + 1;
        if (from == 0) return (-1, -1, false);
        int end = lines.IndexOf(End, from);
        if (end >= 0) return (from, end, true);
        // as the port left it, or written by hand in a text editor
        int game = lines.IndexOf("The game", from);
        if (game >= 0) return (from, game, false);
        int at = from;
        while (at < lines.Count && at < from + 3 && lines[at].Trim() == "") at++;
        if (at == from + 3) return (from, at, false);   // still the empty space
        while (at < lines.Count && lines[at].Trim() != "") at++;
        return (from, at, false);
    }

    (List<string>, Encoding, string) ReadLines()
    {
        byte[] bytes = File.ReadAllBytes(TextFile);
        bool bom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        Encoding encoding = new UTF8Encoding(bom, true);
        string text;
        try { text = encoding.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0)); }
        catch (DecoderFallbackException) { encoding = Encoding.Latin1; text = encoding.GetString(bytes); }
        return ([.. text.Replace("\r\n", "\n").Split('\n')], encoding, text.Contains("\r\n") ? "\r\n" : "\n");
    }
}
