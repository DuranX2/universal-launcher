using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace UniversalLauncher;

// What a scan found, to tick what is wanted.
public partial class ScanWindow : Window
{
    readonly CancellationTokenSource stop = new();
    List<Programs.Found> found = [];
    public List<Programs.Found> Chosen => [.. found.Where(f => f.Chosen)];

    public ScanWindow(string place, string collection, Func<CancellationToken, List<Programs.Found>> scan)
    {
        InitializeComponent();
        Title = $"Add games to {collection}";
        Place.Text = $"Looking in {place}...";
        Loaded += async (_, _) =>
        {
            try { found = await Task.Run(() => scan(stop.Token)); }
            catch (OperationCanceledException) { return; }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Place.Text = $"{place} could not be read: {x.Message}"; return; }
            int hidden = found.Count(f => !f.Best);
            Place.Text = found.Count == 0 ? $"No programs that are not in the collection yet were found in {place}." : $"Found in {place}. Tick the games you want." +
                (hidden > 0 ? $" {hidden} other programs are hidden, such as patches, tools and DOS programs." : "");
            AllBox.IsEnabled = hidden > 0;
            Show();
            FindBox.Focus();
        };
    }

    void Narrow(object sender, RoutedEventArgs e) => Show();

    new void Show()
    {
        if (List == null) return;
        string text = FindBox.Text.Trim();
        List.ItemsSource = found.Where(f => (f.Best || f.Chosen || AllBox.IsChecked == true) &&
            (f.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) || f.From.Contains(text, StringComparison.CurrentCultureIgnoreCase))).ToList();
        Count();
    }

    void Count()
    {
        int n = found.Count(f => f.Chosen);
        AddButton.Content = n switch { 0 => "Add", 1 => "Add 1 game", _ => $"Add {n} games" };
        AddButton.IsEnabled = n > 0;
    }

    void Ticked(object sender, RoutedEventArgs e) => Count();
    void TickAll(object sender, RoutedEventArgs e) { foreach (Programs.Found f in List.Items) f.Chosen = true; Count(); }
    void UntickAll(object sender, RoutedEventArgs e) { foreach (var f in found) f.Chosen = false; Count(); }

    void ListKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || List.SelectedItem is not Programs.Found f) return;
        f.Chosen = !f.Chosen;
        Count();
        e.Handled = true;
    }

    void Add(object sender, RoutedEventArgs e) => DialogResult = true;
    protected override void OnClosing(CancelEventArgs e) { stop.Cancel(); base.OnClosing(e); }
}
