using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;

namespace UniversalLauncher;

// On the page of a game: what LaunchBox knows about it, and the switch that keeps the desktop's resolution.
public partial class MainWindow
{
    readonly Backdrop backdrop = new();
    CancellationTokenSource? factsStop;
    Facts.Page? facts;

    async void ShowFacts()
    {
        factsStop?.Cancel();
        var stop = factsStop = new();
        facts = null;
        FactsPanel.Visibility = FactsBar.Visibility = ShotsPanel.Visibility = Visibility.Collapsed;
        ShotList.ItemsSource = null;
        if (about is not Game game || LaunchBox.Folder(settings) is not string folder || !Facts.Exists(folder)) return;
        int? chosen = settings.Games.TryGetValue(game.Key, out var extra) ? extra.LaunchBoxId : null;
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
        FactsBar.Visibility = Visibility.Visible;
        WrongGameButton.Content = page == null ? "Find it in LaunchBox..." : "Wrong game?";
        FactsFrom.Text = page == null ? state : $"From LaunchBox: {page.Entry.Title} ({page.Entry.Where})";
        if (page == null) return;
        FactsPanel.Visibility = Visibility.Visible;
        FactsLine.Text = page.Line;
        FactsText.Text = page.Text;
        await ShowShots(page, stop.Token);
    }

    async Task ShowShots(Facts.Page page, CancellationToken stop)
    {
        string[] kept = Facts.Kept(page);
        ShotList.ItemsSource = kept;
        ShotsPanel.Visibility = page.Shots.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool all = kept.Length == page.Shots.Length;
        ShotsAsk.Visibility = !all && !settings.Screenshots ? Visibility.Visible : Visibility.Collapsed;
        ShotsState.Text = "";
        if (all || !settings.Screenshots) return;
        ShotsState.Text = "Getting the screenshots...";
        string why = "";
        try { await Facts.Fetch(page, stop); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
        catch (Exception x) when (x is HttpRequestException or OperationCanceledException) { why = "The screenshots could not be fetched. They are tried again when this page is opened."; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { why = "The screenshots were not kept: " + x.Message; }
        if (stop.IsCancellationRequested) return;
        ShotsState.Text = why;
        ShotList.ItemsSource = Facts.Kept(page);
    }

    async void WantShots(object sender, RoutedEventArgs e)
    {
        settings.Screenshots = true;
        TrySave(out _);
        if (facts != null && factsStop != null) await ShowShots(facts, factsStop.Token);
    }

    void OpenShot(object sender, RoutedEventArgs e)
    {
        if (ShotList.ItemsSource is string[] shots) new ShotWindow(shots, Array.IndexOf(shots, (string)((FrameworkElement)sender).DataContext)) { Owner = this }.ShowDialog();
    }

    void WrongGame(object sender, RoutedEventArgs e)
    {
        if (about is not Game game || LaunchBox.Folder(settings) is not string folder) return;
        var window = new InfoWindow(folder, game, facts?.Entry.Id) { Owner = this };
        if (window.ShowDialog() != true) return;
        settings.For(game).LaunchBoxId = window.Id;
        if (!TrySave(out string? why)) Say("The choice was not saved: " + why);
        ShowFacts();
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
