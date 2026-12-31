using System.Windows;

namespace UniversalLauncher;

// The version at the bottom left, and changing to a new one.
public partial class MainWindow
{
    Updater.Release? newer;

    async void LookForUpdate()
    {
        ShowVersion();
        Updater.CleanUp();
        if (settings.NoUpdateCheck) return;
        try { if (await Updater.Latest() is { } r && r.Version > Updater.Current) newer = r; }
        catch (Updater.Failed) { }   // no connection is nothing to tell at every start; the button says it
        ShowVersion();
    }

    void ShowVersion()
    {
        VersionButton.Content = newer == null ? $"Version {Updater.Current}" : $"Update to {newer.Version}...";
        if (newer == null) VersionButton.ClearValue(StyleProperty);
        else VersionButton.SetResourceReference(StyleProperty, "AccentButtonStyle");
    }

    async void OpenUpdates(object sender, RoutedEventArgs e)
    {
        var window = new UpdateWindow(newer, !settings.NoUpdateCheck) { Owner = this };
        bool ready = window.ShowDialog() == true;
        if (settings.NoUpdateCheck == window.Auto) { settings.NoUpdateCheck = !window.Auto; TrySave(out _); }
        if (window.Release is { } r) { newer = r.Version > Updater.Current ? r : null; ShowVersion(); }
        if (!ready || !Free()) return;
        if (all.Find(g => g.Running && g.Collection.Bugs) is { } game) { Say($"Close {game.Title} first, so that no bug mark is missed. Then update again."); return; }

        SaveText();
        SaveNotes();
        settings.Save();
        CloseAbout();
        poll.Stop();
        watcher.Dispose();
        IsEnabled = false;
        string? why = null;
        App.Release();
        try { if (await Updater.Swap(App.Ready)) { Application.Current.Shutdown(); return; } why = $"Version {newer?.Version} did not start, so you still have version {Updater.Current}. Nothing was lost."; }
        catch (Updater.Failed x) { why = x.Message; }
        App.Claim();
        IsEnabled = true;
        LoadGames();
        poll.Start();
        Say(why);
    }
}
