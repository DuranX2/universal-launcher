using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace UniversalLauncher;

// Looks for a new version, shows what is new in it, and downloads it. True from ShowDialog: it is ready to be put in place.
public partial class UpdateWindow : Window
{
    readonly CancellationTokenSource stop = new();
    public Updater.Release? Release { get; private set; }
    public bool Auto => AutoBox.IsChecked == true;

    public UpdateWindow(Updater.Release? known, bool auto)
    {
        InitializeComponent();
        AutoBox.IsChecked = auto;
        Have.Text = $"You have version {Updater.Current}.";
        State.Text = "Looking for a new version...";
        Loaded += async (_, _) =>
        {
            try { Show(known ?? await Updater.Latest()); }
            catch (Updater.Failed x) { State.Text = "Could not look for updates"; Wrong.Text = x.Message; }
        };
    }

    void Show(Updater.Release? r)
    {
        Release = r;
        if (r == null) { State.Text = "There is no release yet."; return; }
        PageButton.Visibility = Visibility.Visible;
        if (r.Version <= Updater.Current) { State.Text = "This is the newest version."; return; }
        State.Text = $"Version {r.Version} is ready";
        Notes.Text = r.Notes.ReplaceLineEndings("\n").Trim();
        Notes.Visibility = Notes.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        UpdateButton.Visibility = Visibility.Visible;
        UpdateButton.Focus();
    }

    async void Update(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        Wrong.Text = "";
        Bar.Visibility = Visibility.Visible;
        CloseButton.Content = "Cancel";
        try
        {
            await Updater.Download(Release!, new Progress<double>(p => Bar.Value = p), stop.Token);
            DialogResult = true;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception x) when (x is Updater.Failed or OperationCanceledException)
        {
            Wrong.Text = (x is Updater.Failed ? x.Message : "The download took too long.") + " Nothing was changed.";
            Bar.Visibility = Visibility.Collapsed;
            CloseButton.Content = "Close";
            UpdateButton.IsEnabled = true;
        }
    }

    void OpenPage(object sender, RoutedEventArgs e)
    {
        if (Release?.Page.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) == true) Process.Start(new ProcessStartInfo(Release.Page) { UseShellExecute = true });
    }

    protected override void OnClosing(CancelEventArgs e) { stop.Cancel(); base.OnClosing(e); }
}
