using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace UniversalLauncher;

// The collections at the left, and putting games in them.
public partial class MainWindow
{
    void ListCollections()
    {
        filling = true;
        CollectionList.ItemsSource = settings.Collections.ToArray();
        CollectionList.SelectedItem = settings.Collections.Find(c => c.Name == settings.Open) ?? settings.Collections[0];
        filling = false;
        ShowCollection((Collection)CollectionList.SelectedItem);
    }

    void CollectionPicked(object sender, SelectionChangedEventArgs e)
    {
        if (filling || CollectionList.SelectedItem is not Collection c) return;
        SaveText();
        CloseAbout();
        ShowCollection(c);
        LibraryScroll.ScrollToHome();
        settings.Open = c.Name;
        TrySave(out _);
    }

    void ShowCollection(Collection c)
    {
        current = c;
        games = [.. all.Where(g => g.Collection == c)];
        Title = $"{c.Name} - Universal Launcher";
        Paint(c);
        filling = true;
        SortBox.SelectedItem = c.Sort != null && Game.Sorts.ContainsKey(c.Sort) ? c.Sort : "Name";
        filling = false;
        BugList.SelectedItem = null;
        Filter.Items.Clear();
        Filter.Items.Add(AllGames);
        foreach (Game g in games) Filter.Items.Add(g);
        Filter.SelectedIndex = 0;
        Count();
        Arrange();
        ListInstalls();
        NoGames.Visibility = games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StackButton.IsEnabled = games.Count > 1;
        BugTab.Visibility = c.Bugs ? Visibility.Visible : Visibility.Collapsed;
        if (!c.Bugs && Tabs.SelectedItem == BugTab) Tabs.SelectedIndex = 0;
        if (Tabs.SelectedItem == BugTab) BugList.SelectedIndex = 0;
    }

    void Paint(Collection c)
    {
        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(c.Color); }
        catch (FormatException) { color = (Color)ColorConverter.ConvertFromString(Collection.Colors[0]); }
        SolidColorBrush Brush(double opacity) { var b = new SolidColorBrush(color) { Opacity = opacity }; b.Freeze(); return b; }
        Resources["CollectionBrush"] = Resources["AccentButtonBackground"] = Brush(1);
        Resources["AccentButtonBackgroundPointerOver"] = Brush(0.9);
        Resources["AccentButtonBackgroundPressed"] = Brush(0.8);
        Wallpaper.Source = PictureConverter.Read(c.Background == null ? null : Path.Combine(App.Data, c.Background), 1600);
    }

    // everything is loaded again after a change here, which would get in the way of these
    bool Free()
    {
        if (copying != null) Say($"{copying.Name} is still being copied. Wait until that is done, or cancel it.");
        else if (watcher.Busy) Say("Finish the bug note first.");
        else return true;
        return false;
    }

    void Changed()
    {
        if (!TrySave(out string? why)) Say("This was not saved: " + why);
        LoadGames();
        var problems = new List<string>();
        Scaling.Tidy(all, problems);
        if (problems.Count > 0) Say(string.Join("\n", problems));
    }

    void NewCollection(object sender, RoutedEventArgs e)
    {
        if (!Free()) return;
        var c = new Collection { Name = settings.FreeName("New collection"), Color = Collection.Colors[settings.Collections.Count % Collection.Colors.Length] };
        if (new CollectionWindow(c, settings, true) { Owner = this }.ShowDialog() != true) return;
        settings.Collections.Add(c);
        settings.Open = c.Name;
        Changed();
    }

    void EditCollection(object sender, RoutedEventArgs e)
    {
        if (!Free()) return;
        SaveNotes();
        var window = new CollectionWindow(current, settings, false) { Owner = this };
        if (window.ShowDialog() != true) return;
        if (window.Remove)
        {
            settings.Collections.Remove(current);
            foreach (Info i in current.Added) Forget(i);
            DropPicture(current.Background);
            settings.Open = null;
            if (settings.Collections.Count == 0) settings.Collections.Add(new() { Name = "My games" });
        }
        else settings.Open = current.Name;
        Changed();
    }

    // its notes and picture go with it; the game itself is not touched
    void Forget(Info i)
    {
        foreach (var other in settings.Games.Values) if (i.Id != null && other.Under == i.Id) other.Under = null;
        if (i.Id == null || !settings.Games.Remove(i.Id, out var extra)) return;
        DropPicture(extra.Picture);
        foreach (string shot in extra.Shots ?? []) DropPicture(shot);
    }

    static void DropPicture(string? kept)
    {
        try { if (kept != null) File.Delete(Path.Combine(App.Data, kept)); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }

    HashSet<string> Known() => new(current.Added.Select(i => i.Start + "|" + (i.Args ?? "")), StringComparer.OrdinalIgnoreCase);

    static Info NewInfo(Programs.Target to, string title, string system) => new(title, to.Start, to.Args == "" ? null : to.Args, null, null, null, null, system, null, null, null, null, null,
        null, null, null, null, null, null, to.WorkIn, Guid.NewGuid().ToString("N"));

    static string SystemOf(Programs.Target to) => Path.GetFileName(to.Start).Contains("dosbox", StringComparison.OrdinalIgnoreCase) ? "DOS" : "Windows";

    async void AddGame(object sender, RoutedEventArgs e)
    {
        if (!Free()) return;
        var pick = new OpenFileDialog { Title = "The program of the game, or a shortcut to it", Filter = "Programs and shortcuts|*.exe;*.lnk;*.bat;*.cmd|All files|*.*", DereferenceLinks = false };
        if (pick.ShowDialog(this) != true) return;
        var to = Programs.Resolve(pick.FileName);
        if (Programs.KindOf(to.Start) == Programs.Kind.Old && !Ask($"{Path.GetFileName(to.Start)} is a program for DOS or an old Windows, and Windows cannot start it by itself. " +
            "Add a shortcut or a .bat that starts it in DOSBox instead.\n\nAdd it anyway?")) return;
        if (Known().Contains(to.Start + "|" + to.Args) && !Ask("This program is already in the collection. Add it once more?")) return;
        var info = NewInfo(to, Programs.TitleOf(pick.FileName), SystemOf(to));
        string? cover = null;
        if (LaunchBox.Folder(settings) is string folder) cover = (await Covers([info.Title], folder))[0];
        if (!Free()) return;
        Edit(info, cover, true);
    }

    static async Task<string?[]> Covers(string[] titles, string folder)
    {
        try { return await Task.Run(() => { var covers = LaunchBox.Covers(folder); return titles.Select(t => LaunchBox.Best(covers, t)).ToArray(); }); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return new string?[titles.Length]; }
    }

    void EditGame(object sender, RoutedEventArgs e)
    {
        if (!Free()) return;
        SaveNotes();
        Game g = GameOf(sender);
        Edit(g.Added!, g.Picture, false);
    }

    void Edit(Info info, string? cover, bool isNew)
    {
        var window = new GameWindow(info, cover, current.Saves, isNew, LaunchBoxFolder) { Owner = this };
        if (window.ShowDialog() != true) return;
        if (isNew) { current.Added.Add(window.Result); FindBox.Clear(); }
        else current.Added[current.Added.FindIndex(i => i.Id == info.Id)] = window.Result;
        if (window.Cover != null && (isNew || window.Cover != cover)) Keep(info.Id!, window.Cover);
        Changed();
    }

    void Keep(string id, string cover)
    {
        if (PictureConverter.Read(cover, 64) == null) return;
        var extra = settings.For(id);
        string? before = extra.Picture;
        try { extra.Picture = Settings.KeepPicture(cover); DropPicture(before); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Say("The artwork was not kept: " + x.Message); }
    }

    void TakeOut(object sender, RoutedEventArgs e)
    {
        if (!Free()) return;
        Game g = GameOf(sender);
        if (!Ask($"Take {g.Title} out of {current.Name}?\n\nYour notes and artwork for it here go too. The game itself stays on your PC." + (g.IsStack ? " Its expansions stay in the collection, each with a card of its own." : ""))) return;
        SaveNotes();
        current.Added.RemoveAll(i => i.Id == g.Added!.Id);
        Forget(g.Added!);
        Changed();
    }

    void ScanFolder(object sender, RoutedEventArgs e)
    {
        if (!Free()) return;
        var pick = new OpenFolderDialog { Title = "Which folder has the games? One game, or a folder for each." };
        if (pick.ShowDialog(this) == true) Scan(pick.FolderName, (known, stop) => Programs.Scan(pick.FolderName, known, stop));
    }

    void ScanStartMenu(object sender, RoutedEventArgs e) { if (Free()) Scan("the Start menu and the desktop", Programs.StartMenu); }

    async void Scan(string place, Func<IReadOnlySet<string>, CancellationToken, List<Programs.Found>> find)
    {
        var known = Known();
        var window = new ScanWindow(place, current.Name, stop => find(known, stop)) { Owner = this };
        if (window.ShowDialog() != true || window.Chosen.Count == 0) return;
        var infos = window.Chosen.Select(f => NewInfo(f.Target, f.Title, f.Old ? "DOS" : SystemOf(f.Target))).ToArray();
        string?[] covers = LaunchBox.Folder(settings) is string folder ? await Covers([.. infos.Select(i => i.Title)], folder) : new string?[infos.Length];
        while (copying != null || watcher.Busy) await Task.Delay(300);
        current.Added.AddRange(infos);
        FindBox.Clear();
        for (int i = 0; i < infos.Length; i++) if (covers[i] is string cover) Keep(infos[i].Id!, cover);
        Changed();
    }
}
