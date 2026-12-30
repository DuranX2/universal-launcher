using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace UniversalLauncher;

// Finds a cover among the pictures of LaunchBox.
public partial class ArtWindow : Window
{
    readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromMilliseconds(250) };
    List<LaunchBox.Cover>? covers;
    public string? Chosen => (List.SelectedItem as LaunchBox.Cover)?.File;

    public ArtWindow(string folder, string title)
    {
        InitializeComponent();
        FindBox.Text = title;
        State.Text = "Reading the covers of LaunchBox...";
        wait.Tick += (_, _) => Search();
        Closed += (_, _) => wait.Stop();
        Loaded += async (_, _) =>
        {
            FindBox.Focus();
            FindBox.SelectAll();
            try { covers = await Task.Run(() => LaunchBox.Covers(folder)); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { State.Text = "The covers could not be read: " + x.Message; return; }
            Search();
        };
    }

    void Typed(object sender, TextChangedEventArgs e) { wait.Stop(); wait.Start(); }

    void Search()
    {
        wait.Stop();
        if (covers == null) return;
        var hits = LaunchBox.Search(covers, FindBox.Text);
        List.ItemsSource = hits;
        State.Text = hits.Count == 0 ? $"No cover with these words among the {covers.Count} in LaunchBox. Try fewer words." : hits.Count == 60 ? "The first 60. Type more to narrow it down." : "";
    }

    void Picked(object sender, SelectionChangedEventArgs e) => UseButton.IsEnabled = Chosen != null;
    void Use(object sender, RoutedEventArgs e) { if (Chosen != null) DialogResult = true; }
}
