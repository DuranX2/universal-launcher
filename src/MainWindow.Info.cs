using System.IO;
using System.Net.Http;
using System.Windows;
using Microsoft.Win32;

namespace UniversalLauncher;

// On the page of a game: what LaunchBox knows about it, and the switch that keeps the desktop's resolution.
public partial class MainWindow
{
    readonly Backdrop backdrop = new();
    CancellationTokenSource? factsStop;
    Facts.Page? facts;

    // genres and makers, so that the search finds them too
    async void LearnKinds()
    {
        if (LaunchBox.Folder(settings) is not string folder || !Facts.Exists(folder)) return;
        var games = all;
        var asked = games.DistinctBy(g => g.Key).Select(g => (g.Key, g.Title, g.System, g.Year, settings.Games.GetValueOrDefault(g.Key)?.LaunchBoxId)).ToArray();
        try
        {
            var kinds = await Task.Run(() => Facts.Kinds(folder, asked));
            if (games != all) return;
            foreach (Game g in games) g.Kinds = kinds.GetValueOrDefault(g.Key) ?? "";
            if (FindBox.Text != "") ShowFound();
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or DllNotFoundException) { }      // the page of a game says what is wrong
    }

    readonly HashSet<Game> surprised = [];

    // a game of those that are shown, and no game twice before all had their turn
    void Surprise(object sender, RoutedEventArgs e)
    {
        Game[] from = [.. games.Where(g => g.Listed && g.Found)];
        if (from.Length == 0) { Say("There is no game here to choose from."); return; }
        Game[] left = [.. from.Except(surprised)];
        if (left.Length == 0) { surprised.ExceptWith(from); left = [.. from.Where(g => g != about)]; if (left.Length == 0) left = from; }
        Game game = left[Random.Shared.Next(left.Length)];
        surprised.Add(game);
        ShowPage(game);
        AgainButton.Visibility = from.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        PagePlay.Focus();
    }

    // one of the small pictures on the page
    public record Shot(string File, bool Own)
    {
        public string? Tip => Own ? "Yours. It can be removed in the large view" : null;
    }

    async void ShowFacts()
    {
        factsStop?.Cancel();
        var stop = factsStop = new();
        facts = null;
        FactsLine.Text = FactsText.Text = FactsFrom.Text = "";
        ShotList.ItemsSource = null;
        ShotsPanel.Visibility = WrongGameButton.Visibility = Visibility.Collapsed;
        if (about is not Game game) return;
        var extra = settings.Games.GetValueOrDefault(game.Key);
        bool own = extra?.Text != null;
        FactsText.Text = extra?.Text ?? "";
        DescribeButton.Content = own ? "Edit description..." : "Write a description...";
        ShowShots(null);
        if (LaunchBox.Folder(settings) is not string folder || !Facts.Exists(folder)) return;
        int? chosen = extra?.LaunchBoxId;
        string state = "";
        Facts.Page? page = null;
        try
        {
            page = await Task.Run(() => (chosen ?? Facts.Best(folder, game.Title, game.System, game.Year)?.Id) is int id and not 0 ? Facts.Read(folder, id) : null);
            if (page == null) state = chosen == 0 ? "" : "LaunchBox has no game with exactly this title and year.";
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or DllNotFoundException) { state = x.Message; }
        if (stop.IsCancellationRequested) return;
        facts = page;
        WrongGameButton.Visibility = Visibility.Visible;
        WrongGameButton.Content = page == null ? "Find it in LaunchBox..." : "Wrong game?";
        FactsFrom.Text = page == null ? state : $"From LaunchBox: {page.Entry.Title} ({page.Entry.Where})" + (own ? ". The description is yours." : "");
        if (page == null) return;
        FactsLine.Text = page.Line;
        if (!own) FactsText.Text = page.Text;
        if (FactsText.Text != "") DescribeButton.Content = "Edit description...";
        await FetchShots(page, stop.Token);
    }

    Shot[] OwnShots() => about == null ? [] : [.. (settings.Games.GetValueOrDefault(about.Key)?.Shots ?? []).Select(s => new Shot(Path.Combine(App.Data, s), true)).Where(s => File.Exists(s.File))];

    // the player's own first
    void ShowShots(Facts.Page? page)
    {
        Shot[] shots = [.. OwnShots(), .. page == null ? [] : Facts.Kept(page).Select(f => new Shot(f, false))];
        ShotList.ItemsSource = shots;
        ShotsAsk.Visibility = page != null && !settings.Screenshots && Facts.Kept(page).Length < page.Shots.Length ? Visibility.Visible : Visibility.Collapsed;
        ShotsState.Text = "";
        ShotsPanel.Visibility = shots.Length > 0 || page?.Shots.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    async Task FetchShots(Facts.Page page, CancellationToken stop)
    {
        ShowShots(page);
        if (!settings.Screenshots || Facts.Kept(page).Length == page.Shots.Length) return;
        ShotsState.Text = "Getting the screenshots...";
        string why = "";
        try { await Facts.Fetch(page, stop); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
        catch (Exception x) when (x is HttpRequestException or OperationCanceledException) { why = "The screenshots could not be fetched. They are tried again when this page is opened."; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { why = "The screenshots were not kept: " + x.Message; }
        if (stop.IsCancellationRequested) return;
        ShowShots(page);
        ShotsState.Text = why;
    }

    void AddShots(object sender, RoutedEventArgs e)
    {
        if (about is not Game game) return;
        var pick = new OpenFileDialog { Title = "Screenshots of " + game.Title, Filter = Pictures, Multiselect = true };
        if (pick.ShowDialog(this) == true) AddShots(game, pick.FileNames);
    }

    void DropShots(object sender, DragEventArgs e)
    {
        e.Handled = true;      // the rest of the page takes it for box art
        if (about != null && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) AddShots(about, files);
    }

    // copies are kept, so the chosen files may go
    void AddShots(Game game, string[] files)
    {
        var bad = new List<string>();
        var extra = settings.For(game);
        foreach (string file in files)
        {
            if (PictureConverter.Read(file, 64) == null) { bad.Add(Path.GetFileName(file) + " could not be read as a picture. PNG and JPG always work."); continue; }
            try { (extra.Shots ??= []).Add(Settings.KeepPicture(file, Path.Combine("screenshots", "own"))); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { bad.Add(Path.GetFileName(file) + " was not kept: " + x.Message); }
        }
        if (!TrySave(out string? why)) bad.Add("The screenshots were not saved: " + why);
        ShowFacts();
        if (bad.Count > 0) Say(string.Join("\n", bad));
    }

    void RemoveShot(Shot shot)
    {
        if (about is not Game game || !shot.Own) return;
        if (!Ask("Remove this screenshot? The launcher's copy of it is deleted. The picture you added it from stays.")) return;
        string name = Path.GetRelativePath(App.Data, shot.File);
        var extra = settings.For(game);
        extra.Shots?.Remove(name);
        if (extra.Shots?.Count == 0) extra.Shots = null;
        if (TrySave(out string? why)) DropPicture(name);
        else Say("This was not saved: " + why);
        ShowFacts();
    }

    void Describe(object sender, RoutedEventArgs e)
    {
        if (about is not Game game) return;
        string? own = settings.Games.GetValueOrDefault(game.Key)?.Text;
        var window = new DescribeWindow(game.Title, FactsText.Text, own != null, facts?.Text is { Length: > 0 }) { Owner = this };
        if (window.ShowDialog() != true) return;
        // the same as LaunchBox's, or nothing: then it is not the player's own
        settings.For(game).Text = window.Result is "" or null || window.Result == facts?.Text ? null : window.Result;
        if (!TrySave(out string? why)) Say("The description was not saved: " + why);
        ShowFacts();
    }

    async void WantShots(object sender, RoutedEventArgs e)
    {
        settings.Screenshots = true;
        TrySave(out _);
        if (facts != null && factsStop != null) await FetchShots(facts, factsStop.Token);
    }

    void OpenShot(object sender, RoutedEventArgs e)
    {
        if (ShotList.ItemsSource is not Shot[] shots) return;
        var window = new ShotWindow(shots, Array.IndexOf(shots, (Shot)((FrameworkElement)sender).DataContext)) { Owner = this };
        if (window.ShowDialog() == true) RemoveShot(window.Current);
    }

    void WrongGame(object sender, RoutedEventArgs e)
    {
        if (about is not Game game || LaunchBox.Folder(settings) is not string folder) return;
        var window = new InfoWindow(folder, game, facts?.Entry.Id) { Owner = this };
        if (window.ShowDialog() != true) return;
        settings.For(game).LaunchBoxId = window.Id;
        if (!TrySave(out string? why)) Say("The choice was not saved: " + why);
        ShowFacts();
        LearnKinds();
    }

    void ShowScaling()
    {
        if (about is not Game game) return;
        bool on = false, can = false;
        try { on = Scaling.IsOn(game); can = on || Scaling.FileOf(game) != null; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        ScalingPanel.Visibility = can ? Visibility.Visible : Visibility.Collapsed;
        filling = true;
        ScalingBox.IsChecked = on;
        filling = false;
        string[] others = can ? [.. all.Where(g => Scaling.Shares(game, g)).Select(g => g.Title)] : [];
        ScalingNote.Text = others.Length == 0 ? "" : $"Also for {string.Join(", ", others)}, in the same folder.";
        ScalingNote.Visibility = others.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    void ScalingSet(object sender, RoutedEventArgs e)
    {
        if (filling || about is not Game game) return;
        try { if (ScalingBox.IsChecked == true) Scaling.On(game); else Scaling.Off(game); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Say($"The settings of {game.Title} were not changed: {x.Message}"); }
        ShowScaling();
    }
}
