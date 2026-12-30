using System.IO;
using System.Text.RegularExpressions;

namespace UniversalLauncher;

// Box art from a LaunchBox on this PC. Its Images folder is only read.
public static partial class LaunchBox
{
    public record Cover(string Platform, string Title, string File, int Rank) { public string Plain { get; } = LaunchBox.Plain(Title); }

    static readonly string[] Kinds = ["Box - Front", "Front", "Box - Front - Reconstructed", "Fanart - Box - Front", "GOG Poster", "Steam Poster", "Epic Games Poster", "Origin Poster", "Poster", "Square"];
    static (string folder, List<Cover> covers)? read;

    [GeneratedRegex(@"(\.[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})?-\d+$")] private static partial Regex FileEnd();

    // letters and digits only: a file name cannot hold all that a title can
    public static string Plain(string title)
    {
        string s = string.Concat(title.ToLowerInvariant().Where(char.IsLetterOrDigit));
        return s.StartsWith("the") && s.Length > 5 ? s[3..] : s;
    }

    public static string? Folder(Settings settings)
    {
        IEnumerable<string?> places = [settings.LaunchBox, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "LaunchBox"),
            .. DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => Path.Combine(d.Name, "LaunchBox"))];
        return places.FirstOrDefault(p => p != null && Directory.Exists(Path.Combine(p, "Images")));
    }

    // every cover it has, read once; slow the first time, so not on the window's own thread
    public static List<Cover> Covers(string folder)
    {
        lock (Kinds)
        {
            if (read is { } r && r.folder == folder) return r.covers;
            var all = new List<Cover>();
            foreach (string platform in Directory.EnumerateDirectories(Path.Combine(folder, "Images")))
            {
                string name = Path.GetFileName(platform);
                if (name.StartsWith("Cache-") || name.StartsWith("Platform") || name == "Media Packs") continue;
                int first = name switch { "Windows" => 0, "MS-DOS" => 1, _ => 2 };
                for (int k = 0; k < Kinds.Length; k++)
                {
                    string dir = Path.Combine(platform, Kinds[k]);
                    if (!Directory.Exists(dir)) continue;
                    foreach (string f in Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                        if (Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp")
                            all.Add(new(name, FileEnd().Replace(Path.GetFileNameWithoutExtension(f), "").Replace('_', ' '), f, first * 100 + k));
                }
            }
            read = (folder, all);
            return all;
        }
    }

    // only for the very same title: a wrong cover is worse than none
    public static string? Best(List<Cover> covers, string title)
    {
        string plain = Plain(title);
        return plain == "" ? null : covers.Where(c => c.Plain == plain).OrderBy(c => c.Rank).ThenBy(c => c.File, StringComparer.OrdinalIgnoreCase).FirstOrDefault()?.File;
    }

    public static List<Cover> Search(List<Cover> covers, string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Plain).Where(w => w != "").ToArray();
        string all = Plain(text);
        return words.Length == 0 ? [] : [.. covers.Where(c => words.All(c.Plain.Contains)).OrderBy(c => c.Plain == all ? 0 : c.Plain.StartsWith(all) ? 1 : 2)
            .ThenBy(c => c.Rank).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase).Take(60)];
    }
}
