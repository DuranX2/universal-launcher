using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace UniversalLauncher;

// Where the games are, how big they are, and moving one to another drive. A move is a copy that is compared with the original;
// the original stays until it is deleted here with a separate button.
public partial class MainWindow
{
    List<Install> installs = [];
    Install? copying;
    CancellationTokenSource? stopCopy;
    bool counted;

    void ListInstalls()
    {
        installs = [];
        foreach (Game g in games)
        {
            var i = installs.Find(i => string.Equals(i.Folder, g.InstallFolder, StringComparison.OrdinalIgnoreCase));
            if (i == null) installs.Add(i = new Install { Folder = g.InstallFolder, Parts = g.Parts, Move = settings.MoveOf(g.InstallFolder) });
            i.Games.Add(g);
        }
        InstallList.ItemsSource = installs;
        counted = false;
        if (Tabs.SelectedItem == InstallTab) CountInstalls();
    }

    async void CountInstalls()
    {
        Drives.Text = string.Join("     ", Drive.All());
        if (counted) return;
        counted = true;
        foreach (Install i in installs) await i.Count();
    }

    static Install InstallOf(object sender) => (Install)((FrameworkElement)sender).DataContext;

    void ViewInstall(object sender, RoutedEventArgs e) => Explore(InstallOf(sender).Folder);

    // true if nothing of it runs; asks Windows now, not the list from two seconds ago
    bool Idle(Install i)
    {
        var running = Native.Running();
        if (copying != null) Say($"{copying.Name} is still being copied. One at a time.");
        else if (watcher.Busy) Say("Finish the bug note first.");
        else if (running.Find(p => i.Owns(p.path)).path is string path) Say($"Close the game first: {path} is running.");
        else return true;
        return false;
    }

    async void MoveInstall(object sender, RoutedEventArgs e)
    {
        Install i = InstallOf(sender);
        if (!Idle(i)) return;
        if (i.Games.Any(Scaling.IsOn)) { Say("Turn off \u201cKeep my desktop resolution\u201d on its page first, and on again after the move."); return; }
        var pick = new OpenFolderDialog { Title = $"Where should the folder of {i.Name} go?" };
        if (pick.ShowDialog(this) == true) await Move(i, pick.FolderName);
    }

    // its own folder's name, or the title for a game whose port.json is elsewhere: that folder can be called anything
    static string FolderName(Install i) => i.Move?.Info != null || File.Exists(Path.Combine(i.Folder, "port.json")) ? Path.GetFileName(i.Folder.TrimEnd('\\'))
        : string.Concat(i.Name.Split(Path.GetInvalidFileNameChars()));

    async Task Move(Install i, string parent)
    {
        string from = i.Folder.TrimEnd('\\'), to = Path.Combine(parent, FolderName(i));
        var copier = new Copier(from, to, i.Parts);
        long size;
        try
        {
            var files = await Task.Run(() => Install.Files(from, i.Parts).ToList());
            size = files.Sum(Install.Size);
            if (copier.Problem(files.Sum(f => f.Length), files.Select(f => f.Length).DefaultIfEmpty().Max()) is string problem) { Say("This cannot be moved there. " + problem); return; }
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or ArgumentException) { Say("This cannot be moved: " + x.Message); return; }
        string expect = Native.IsHardDisk(Drive.Name(to)) == true
            ? string.Concat(i.Games.Where(g => g.HardDisk != "").Select(g => $"\n\n{g.Title} on a hard disk: {g.HardDisk}")) : "";
        if (!Ask($"Copy {i.Name} ({Install.Gb(size)}) to\n{to} ?\n\nThe copy is compared with the original, and then the launcher uses the copy. " +
                 $"The original stays where it is until you delete it here.{expect}")) return;
        if (!Idle(i)) return;

        copying = i;
        stopCopy = new();
        CopyPanel.Visibility = Visibility.Visible;
        CancelButton.IsEnabled = true;
        string? failed = null;
        try
        {
            string last = "";
            var progress = new Progress<(string step, double part)>(p =>
            {
                CopyBar.Value = p.part;
                string text = $"{p.step}: {i.Name}, {p.part:P0}";
                if (text != last) CopyText.Text = last = text;
            });
            var stop = stopCopy.Token;
            await Task.Run(() => copier.Run(progress, stop));
            Remember(i, from, to);
        }
        catch (OperationCanceledException) { failed = "The copy was stopped. The game is still where it was."; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { failed = $"{i.Name} was not moved, and is still where it was. {x.Message}"; }
        finally { copying = null; stopCopy = null; CopyPanel.Visibility = Visibility.Collapsed; }
        while (watcher.Busy) await Task.Delay(300);   // a bug of another game is being described
        LoadGames();
        Say(failed ?? $"The launcher now starts {i.Name} from\n{to}\n\nPlay it for a bit. If all is well, delete the old copy in the Installs tab to free the space.");
    }

    void Remember(Install i, string from, string to)
    {
        string port = Path.Combine(from, "port.json");
        string? info = File.Exists(port) ? File.ReadAllText(port) : null;
        var m = i.Move;
        if (m == null) settings.Moves.Add(m = new() { From = from });
        (m.At, m.Old, m.Parts, m.When, m.Info) = (to, from, i.Parts, DateTime.Now, info ?? m.Info);
        settings.Save();
    }

    void CancelCopy(object sender, RoutedEventArgs e) { CancelButton.IsEnabled = false; stopCopy?.Cancel(); }

    void UseOld(object sender, RoutedEventArgs e)
    {
        Install i = InstallOf(sender);
        if (!Idle(i)) return;
        var m = i.Move!;
        if (!Directory.Exists(m.Old)) { Say($"{m.Old} was not found."); return; }
        if (!Ask($"Start {i.Name} from {m.Old} again?\n\nSaves, settings and bugs made since the move are in the other copy and do not come along.")) return;
        (m.At, m.Old, m.When) = (m.Old!, m.At, DateTime.Now);
        settings.Save();
        LoadGames();
    }

    async void DeleteOld(object sender, RoutedEventArgs e)
    {
        Install i = InstallOf(sender);
        if (!Idle(i)) return;
        var m = i.Move!;
        string old = m.Old!;
        if (Directory.Exists(old))
        {
            if (!i.Games.All(g => g.Found)) { Say($"{i.Name} was not found in {i.Folder}, so the old copy stays."); return; }
            try
            {
                var changed = await Task.Run(() => Copier.ChangedSince(old, m.Parts, m.When));
                if (changed.Count > 0)
                {
                    Say($"Something was saved in the old copy after the move, so it stays. Look at these first, and copy what you want to keep:\n\n{string.Join("\n", changed.Take(8))}" +
                        (changed.Count > 8 ? $"\nand {changed.Count - 8} more" : ""));
                    return;
                }
                if (!Ask($"Delete this for good? It does not go to the Recycle Bin.\n{string.Join("\n", Install.Roots(old, m.Parts))}\n\n{i.Name} stays in\n{i.Folder}") || !Idle(i)) return;
                await Task.Run(() => Copier.Remove(old, m.Parts));
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Say("Not everything was deleted. " + x.Message); LoadGames(); return; }
        }
        m.Old = null;
        if (string.Equals(m.At, m.From, StringComparison.OrdinalIgnoreCase)) settings.Moves.Remove(m);
        settings.Save();
        LoadGames();
    }
}
