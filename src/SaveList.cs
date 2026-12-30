using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace UniversalLauncher;

// Tells the Emulator Save Manager which files are saves: ~\.pc_ports\saves.json, written at the start and after a move.
// Its pcports.py reads it. The launcher itself never copies or changes a save.
static class SaveList
{
    static string FileName => App.IsDefault
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".pc_ports", "saves.json")
        : Path.Combine(App.Data, "saves.json");   // a launcher with other data, such as a test

    public static void Write(List<Game> games, List<string> problems)
    {
        var list = games.Where(g => g.Collection.Saves && g.SaveRoot != null && g.SaveFiles.Length > 0).DistinctBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
            .Select(g => new { title = g.Title, root = g.SaveRoot, files = g.SaveFiles, folder = g.Folder }).ToArray();
        if (list.Length == 0) return;
        try
        {
            string text = JsonSerializer.Serialize(new { version = 1, games = list }, new JsonSerializerOptions { WriteIndented = true });
            if (File.Exists(FileName) && File.ReadAllText(FileName) == text) return;
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(FileName + ".tmp", text);
            File.Move(FileName + ".tmp", FileName, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problems.Add($"The list of saves for the Save Manager was not written: {e.Message}"); }
    }

    public static string? Manager(Settings settings)
    {
        string path = settings.SaveManager ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Emulator Save Manager", "EmuSaveManager.exe");
        return File.Exists(path) ? path : null;
    }

    public static void OpenHistory(Settings settings, Game game)
    {
        if (Manager(settings) is not string path) return;
        bool script = path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);
        Process.Start(new ProcessStartInfo(path, $"--port-saves \"{game.Title}\"")
        {
            UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)!,
            WindowStyle = script ? ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal,
        });
    }
}
