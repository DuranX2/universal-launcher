using System.IO;
using System.Text.RegularExpressions;

namespace UniversalLauncher;

// Finds out about programs that are not described by a port.json: what a shortcut starts, what a game is called, which program in a folder is the game.
public static partial class Programs
{
    public enum Kind { Windows, Old, Unknown }   // Old: for DOS or 16-bit Windows, which 64-bit Windows does not start

    public record Target(string Start, string Args, string? WorkIn);

    // One program a scan found. Best: the likeliest one of its folder.
    public class Found : Observable
    {
        public required Target Target { get; init; }
        public required string Title { get; set; }
        public required string From { get; init; }      // the file that was found: the program or a shortcut to it
        public required bool Best { get; init; }
        public required bool Old { get; init; }
        public required bool Loose { get; init; }      // most likely a patch or a single file, not a game that can be played from there
        bool chosen;
        public bool Chosen { get => chosen; set { chosen = value; Changed(); } }
        public string Hint => (Loose ? "Looks like a patch or a loose file.  " : "") + (Old ? "For DOS or an old Windows: needs DOSBox or similar.  " : "") + From;
    }

    [GeneratedRegex(@"unins|setup|install|^inst|autorun|codec|cdcs|acroread|adobereader|distrib|wmfdist|msvb|upnp|openal|dos4gw|unrar|tools$|redist|dxweb|directx|dotnet|crash|report|updat|patch|config|cfg|settings|regist|readme|manual|support|cleanup|unpack|7z|winrar|ffmpeg|editor|server|benchmark|test|language|vc_|oalinst|physx|gamespy|punkbuster|pbsvc|eula", RegexOptions.IgnoreCase)]
    private static partial Regex NotTheGame();
    [GeneratedRegex(@"^(bin|binaries|system|system32|win32|win64|x64|x86|release|retail|dosbox|exe|game files|game|app|program|main)$", RegexOptions.IgnoreCase)]
    private static partial Regex PlainFolder();
    [GeneratedRegex(@"no[-_ ]?cd|crack|patch|installer|[-_]setup[-_]|[-_ ]fix[-_ ]|\\(cd|dis[ck])[-_ ]?\d\\", RegexOptions.IgnoreCase)] private static partial Regex LooseFolder();
    [GeneratedRegex(@"[_-](Win|DOS)[_-].*$")] private static partial Regex Edition();
    [GeneratedRegex(@"^(launch|play|start|run)\s+", RegexOptions.IgnoreCase)] private static partial Regex LaunchWord();

    public static bool IsShortcut(string file) => file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);

    // the program a shortcut starts, with its arguments: also how most ready-made DOS games start DOSBox
    public static Target Resolve(string file)
    {
        if (!IsShortcut(file)) return new(file, "", null);
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic link = shell.CreateShortcut(file);
            string target = link.TargetPath, args = link.Arguments, folder = link.WorkingDirectory;
            if (File.Exists(target)) return new(target, args, Directory.Exists(folder) ? folder : null);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        return new(file, "", null);   // to something that is not a file, such as a Store app: Windows opens the shortcut itself
    }

    public static Kind KindOf(string file)
    {
        if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return file.EndsWith(".com", StringComparison.OrdinalIgnoreCase) ? Kind.Old : Kind.Unknown;
        try
        {
            using var r = new BinaryReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            if (r.BaseStream.Length < 64 || r.ReadUInt16() != 0x5A4D) return Kind.Unknown;
            r.BaseStream.Position = 0x3C;
            uint at = r.ReadUInt32();
            if (at + 4L > r.BaseStream.Length) return Kind.Old;
            r.BaseStream.Position = at;
            return r.ReadUInt32() == 0x4550 ? Kind.Windows : Kind.Old;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Kind.Unknown; }
    }

    public static string TitleOf(string file)
    {
        if (IsShortcut(file)) return LaunchWord().Replace(Path.GetFileNameWithoutExtension(file), "").Trim();
        var folder = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(file))!);
        while (folder.Parent?.Parent != null && PlainFolder().IsMatch(folder.Name)) folder = folder.Parent;
        return folder.Parent == null ? Path.GetFileNameWithoutExtension(file) : Clean(folder.Name);
    }

    static string Clean(string name) => Edition().Replace(name, "").Replace('_', ' ').Trim();

    // a game has files beside its program, and downloads are none of them
    static bool IsLoose(string file, string folder) => LooseFolder().IsMatch(file[folder.Length..]) || new DirectoryInfo(Path.GetDirectoryName(file)!).EnumerateFileSystemInfos()
        .Where(f => f.Extension.ToLowerInvariant() is not (".exe" or ".lnk" or ".zip" or ".rar" or ".7z" or ".iso" or ".txt" or ".nfo" or ".pdf" or ".url" or ".jpg" or ".png")).Take(4).Count() < 4 || IsInstaller(file);

    static readonly byte[][] Installers = [.. new[] { "Inno Setup", "NullsoftInst", "WinRAR SFX", "WINRAR.SFX", "7zS.sfx", "7-Zip SFX", "InstallShield", "Wise Installation", "Software\\WinRAR" }.Select(System.Text.Encoding.ASCII.GetBytes)];

    // the makers of installers leave their name near the start of the file
    static bool IsInstaller(string file)
    {
        try
        {
            using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            byte[] start = new byte[512 << 10];
            int n = f.ReadAtLeast(start, start.Length, false);
            return Installers.Any(i => start.AsSpan(0, n).IndexOf(i) >= 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // The programs under a folder. Each folder directly in it counts as one game, and so do the files in it itself.
    public static List<Found> Scan(string root, IReadOnlySet<string> known, CancellationToken stop)
    {
        var all = new List<Found>();
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };
        void Group(string folder, int depth)
        {
            options.RecurseSubdirectories = depth > 0;
            options.MaxRecursionDepth = depth;
            var files = new List<(FileInfo file, Target to, double score)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var infos = new DirectoryInfo(folder).EnumerateFiles("*", options).Where(f => f.Extension.ToLowerInvariant() is ".exe" or ".lnk")
                .Where(f => !NotTheGame().IsMatch(Path.GetFileNameWithoutExtension(f.Name))).OrderBy(f => f.Extension.ToLowerInvariant() == ".lnk" ? 0 : 1);   // a shortcut knows the arguments
            foreach (var f in infos)
            {
                stop.ThrowIfCancellationRequested();
                Target to = Resolve(f.FullName);
                if (IsShortcut(f.Name) && (IsShortcut(to.Start) || !to.Start.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(to.Start)
                    || NotTheGame().IsMatch(Path.GetFileNameWithoutExtension(to.Start)))) continue;
                if (seen.Add(to.Start + "|" + to.Args)) files.Add((f, to, Score(f, folder)));
            }
            // a program that a shortcut starts with arguments is not listed once more without them
            var withArgs = files.Where(x => x.to.Args != "").Select(x => x.to.Start).ToHashSet(StringComparer.OrdinalIgnoreCase);
            files.RemoveAll(x => x.to.Args == "" && withArgs.Contains(x.to.Start));
            bool had = files.RemoveAll(x => known.Contains(x.to.Start + "|" + x.to.Args)) > 0;
            bool first = !had;   // of a game that is in the collection, no other program is proposed
            foreach (var (f, to, score) in files.OrderByDescending(x => x.score))
            {
                bool old = KindOf(to.Start) == Kind.Old;
                bool loose = first && !old && !IsShortcut(f.Name) && IsLoose(f.FullName, folder);
                bool best = first && !old && !loose && !(IsShortcut(f.Name) && score < 100);   // some other shortcut may be to a tool
                all.Add(new Found { Target = to, From = f.FullName, Best = best, Old = old, Loose = loose, Chosen = best,
                    Title = IsShortcut(f.Name) ? TitleOf(f.FullName) : best && depth > 0 ? Clean(Path.GetFileName(folder)) : Path.GetFileNameWithoutExtension(f.Name) });
                if (best) first = false;
            }
        }
        Group(root, 0);
        foreach (string dir in Directory.EnumerateDirectories(root, "*", new EnumerationOptions { IgnoreInaccessible = true })) { stop.ThrowIfCancellationRequested(); Group(dir, 4); }
        return all;
    }

    // What the Start menu and the desktop have. Nothing is ticked: most of it is no game.
    public static List<Found> StartMenu(IReadOnlySet<string> known, CancellationToken stop)
    {
        var all = new List<Found>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Environment.SpecialFolder[] places = [Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.DesktopDirectory];
        foreach (string place in places.Select(Environment.GetFolderPath).Where(Directory.Exists))
            foreach (string file in Directory.EnumerateFiles(place, "*.lnk", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                stop.ThrowIfCancellationRequested();
                string name = Path.GetFileNameWithoutExtension(file);
                Target to = Resolve(file);
                if (NotTheGame().IsMatch(name) || NotTheGame().IsMatch(Path.GetFileNameWithoutExtension(to.Start)) || IsShortcut(to.Start)
                    || !to.Start.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || Settings.Within(to.Start, windows)) continue;
                string key = to.Start + "|" + to.Args;
                if (known.Contains(key) || !seen.Add(key)) continue;
                // "Play" in the folder of a game says less than the folder does
                string title = TitleOf(file), folder = Path.GetFileName(Path.GetDirectoryName(file)!);
                if (LaunchBox.Plain(title) is "play" or "launch" or "start" or "game" or "playgame" or "") title = folder;
                all.Add(new Found { Target = to, From = to.Start, Title = title, Best = true, Old = KindOf(to.Start) == Kind.Old, Loose = false });
            }
        return [.. all.OrderBy(f => f.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    static double Score(FileInfo f, string folder)
    {
        string name = LaunchBox.Plain(Path.GetFileNameWithoutExtension(f.Name)), game = LaunchBox.Plain(Path.GetFileName(folder));
        string initials = string.Concat(Path.GetFileName(folder).Split(' ', '-', '_').Where(w => w != "").Select(w => char.IsDigit(w[0]) ? w : w[..1])).ToLowerInvariant();
        bool alike = name.Length > 2 && (game.Contains(name) || name.Contains(game)) || name.Length > 1 && name == initials;
        if (IsShortcut(f.Name)) return LaunchWord().IsMatch(f.Name) ? 200 : alike ? 150 : 0;
        double score = alike ? 60 : 0;
        score -= 12 * (f.DirectoryName!.Length > folder.Length ? f.DirectoryName[folder.Length..].Count(c => c == '\\') : 0);
        if (f.Name.Contains("dosbox", StringComparison.OrdinalIgnoreCase)) score -= 100;
        return score + Math.Log2(Math.Max(1, f.Length / 1024.0)) * 3;   // the game is mostly the large one
    }
}
