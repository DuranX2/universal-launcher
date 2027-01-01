using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace UniversalLauncher;

public partial class MainWindow : Window
{
    const string AllGames = "All games";

    List<Game> all = [];         // of every collection
    List<Game> games = [];       // of the one that is shown
    Collection current = new();
    Settings settings = new();
    readonly ObservableCollection<Bug> bugs = [];
    readonly ICollectionView shown;
    BugWatcher watcher = null!;
    readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(700) };
    readonly HashSet<Game> noted = [];   // running, and written down as played
    Bug? selected;
    bool filling, dirty, polling, closeLater;
    readonly Stopwatch sincePoll = Stopwatch.StartNew(), sinceSaved = Stopwatch.StartNew();

    public MainWindow()
    {
        InitializeComponent();
        shown = CollectionViewSource.GetDefaultView(bugs);
        shown.Filter = o => ((Bug)o).Game.Collection == current && (Filter.SelectedItem is not Game g || IsOf((Bug)o, g));
        BugList.ItemsSource = shown;
        Filter.DisplayMemberPath = "";
        Filter.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse(
            "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><TextBlock Text='{Binding Title, FallbackValue=" + AllGames + "}' /></DataTemplate>");
        SortBox.ItemsSource = Game.Sorts.Keys;
        LoadGames();
        poll.Tick += (_, _) => Poll();
        poll.Start();
        Poll();
        save.Tick += (_, _) => SaveText();
        saveNotes.Tick += (_, _) => SaveNotes();
        LookForUpdate();
    }

    // at the start, and again when a game has moved or was added, or a collection changed
    void LoadGames()
    {
        SaveText();
        CloseAbout();
        watcher?.Dispose();
        var problems = new List<string>();
        settings = Settings.Load(problems);
        all = [];
        noted.Clear();
        foreach (Collection c in settings.Collections)
        {
            var its = Game.Load(c, settings, problems);
            c.Count = its.Count;
            all.AddRange(its);
        }
        Game.FindShared(all);
        Stacks.Link(all, settings);
        SaveList.Write(all, problems);
        LearnKinds();
        ShowProblems(problems);

        bugs.Clear();
        foreach (Bug b in all.Where(g => g.Collection.Bugs).SelectMany(BugsOf).OrderByDescending(b => b.When)) bugs.Add(b);
        ListCollections();

        watcher = new BugWatcher(all, Dispatcher);
        watcher.Marked += OnMarked;
        watcher.Progressed += file =>
        {
            foreach (Bug b in bugs) if (string.Equals(b.TextFile, file, StringComparison.OrdinalIgnoreCase)) b.ReadProgress();
        };
    }

    // The cards are only made again when the order is another one: that also takes the focus from them. Expansions and what does
    // not fit the search have a card too, which is not shown, so that typing stays quick.
    void Arrange()
    {
        ShowFound();
        Game[] sorted = [.. Game.Sorts[(string)SortBox.SelectedItem](games)];
        if (GameList.ItemsSource is not Game[] now || !now.SequenceEqual(sorted)) GameList.ItemsSource = sorted;
    }

    void SortPicked(object sender, SelectionChangedEventArgs e)
    {
        if (filling) return;
        current.Sort = (string)SortBox.SelectedItem;
        Arrange();
        LibraryScroll.ScrollToHome();
        if (!TrySave(out string? why)) Say("The order was not saved: " + why);
    }

    void ShowProblems(List<string> problems)
    {
        Problems.Text = string.Join("\n", problems);
        Problems.Visibility = problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    static IEnumerable<Bug> BugsOf(Game game) => Directory.Exists(game.BugFolder)
        ? Directory.GetFiles(game.BugFolder, "*.txt").Select(f => Bug.Load(game, f)).OfType<Bug>() : [];

    void Count()
    {
        foreach (Game g in all) g.BugCount = bugs.Count(b => IsOf(b, g));
        int here = bugs.Count(b => b.Game.Collection == current);
        BugTab.Header = here == 0 ? "Bugs" : $"Bugs ({here})";
        NoBugs.Visibility = shown.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
    }

    // the bugs of a main game are those of its expansions too
    static bool IsOf(Bug b, Game g) => b.Game == g || b.Game.Main == g;

    void OnMarked(Bug bug)
    {
        bugs.Insert(0, bug);
        Count();
        if (selected == null && bug.Game.Collection == current) BugList.SelectedItem = bug;
    }

    async void Poll()
    {
        if (polling) return;
        polling = true;
        try
        {
            var running = await Task.Run(Native.Running);
            bool started = false, ended = false;
            double passed = sincePoll.Elapsed.TotalSeconds;
            sincePoll.Restart();
            if (passed > 15) passed = 0;      // the PC was asleep
            foreach (Game g in all)
            {
                g.Running = running.Any(p => g.Owns(p.path));
                if (!g.Running) { ended |= noted.Remove(g); continue; }
                if (!noted.Add(g)) { settings.For(g).Seconds = (long)(g.Seconds += passed); continue; }
                settings.For(g).Played = g.Played = DateTime.Now;
                started = true;
            }
            backdrop.For([.. all.Where(g => g.Running && Scaling.IsOn(g))]);
            if (started || ended || noted.Count > 0 && sinceSaved.Elapsed.TotalMinutes >= 1) { TrySave(out _); sinceSaved.Restart(); }
            if (started || ended) Arrange();
            if (closeLater && !all.Any(g => g.Running) && !watcher.Busy && copying == null) Quit();
        }
        finally { polling = false; }
    }

    void Play(object sender, RoutedEventArgs e)
    {
        Play((Game)((FrameworkElement)sender).DataContext);
    }

    void Play(Game game)
    {
        if (copying is Install i && i.Games.Contains(game)) { Say($"{game.Title} is being copied. Play it when that is done, or cancel the copy."); return; }
        try { game.Play(); game.Running = true; }
        catch (Exception x) when (x is Win32Exception or IOException) { Say($"{game.Title} did not start: {x.Message}"); }
    }

    void ShowBugs(object sender, RoutedEventArgs e)
    {
        Filter.SelectedItem = ((FrameworkElement)sender).DataContext;
        Tabs.SelectedItem = BugTab;
    }

    void TabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != Tabs) return;
        SaveNotes();
        if (Tabs.SelectedIndex == 0 && SortBox?.SelectedItem != null) Arrange();   // the numbers of bugs may be others now
        if (Tabs.SelectedItem == InstallTab) CountInstalls();
        if (Tabs.SelectedItem != BugTab || BugList.SelectedItem != null) return;
        BugList.SelectedIndex = 0;
    }

    void FilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (shown == null) return;
        shown.Refresh();
        Count();
        if (BugList.SelectedItem == null) BugList.SelectedIndex = 0;
    }

    void BugChanged(object sender, SelectionChangedEventArgs e)
    {
        SaveText();
        selected = BugList.SelectedItem as Bug;
        selected?.ReadProgress();
        Detail.DataContext = selected;
        Detail.Visibility = selected == null ? Visibility.Hidden : Visibility.Visible;
        if (selected == null) return;
        selected.Read();   // it may have been changed in a text editor
        filling = true;
        DetailTitle.Text = $"{selected.Game.Title}, {selected.WhenText}";
        DetailPicture.Source = PictureConverter.Read(selected.Picture, 1400);
        OpenPictureButton.IsEnabled = selected.Picture != null;
        DetailText.Text = selected.Description;
        DetailNote.Text = selected.Details;
        SaveState.Text = "";
        filling = false;
    }

    void TextEdited(object sender, TextChangedEventArgs e)
    {
        if (filling) return;
        dirty = true;
        SaveState.Text = "";
        save.Stop();
        save.Start();
    }

    void StatusPicked(object sender, SelectionChangedEventArgs e)
    {
        // also comes when another bug is shown or its file changed: then it is what the bug already has
        if (selected == null || StatusBox.SelectedItem is not string status || status == selected.Status) return;
        try { selected.SetStatus(status); SaveState.Text = "Saved"; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            StatusBox.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, selected.Status);
            SaveState.Text = "Not saved: " + x.Message;
        }
    }

    void LeftText(object sender, RoutedEventArgs e) => SaveText();

    void SaveText()
    {
        save.Stop();
        if (!dirty || selected == null) return;
        try { selected.Describe(DetailText.Text); dirty = false; SaveState.Text = "Saved"; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { SaveState.Text = "Not saved: " + x.Message; }
    }

    void OpenPicture(object sender, RoutedEventArgs e)
    {
        if (selected?.Picture is string file) Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
    }

    void ShowInFolder(object sender, RoutedEventArgs e)
    {
        if (selected != null) Process.Start("explorer.exe", $"/select,\"{selected.TextFile}\"");
    }

    public void BringBack()
    {
        closeLater = false;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    // closed while a game runs: out of sight, but F8 still asks what is wrong, and the time played counts. It ends with the game.
    protected override void OnClosing(CancelEventArgs e)
    {
        SaveText();
        SaveNotes();
        if (copying != null)
        {
            e.Cancel = true;
            if (Ask($"{copying.Name} is still being copied. Stop the copy? The game stays where it was.")) stopCopy?.Cancel();
            return;
        }
        if (all.Any(g => g.Running) || watcher.Busy) { e.Cancel = true; closeLater = true; Hide(); }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e) { base.OnClosed(e); Quit(); }

    void Quit() { poll.Stop(); backdrop.For([]); watcher.Dispose(); Application.Current.Shutdown(); }
}
