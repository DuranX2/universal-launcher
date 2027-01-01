using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace UniversalLauncher;

// Chooses the main game for an expansion.
public partial class PickWindow : Window
{
    readonly Game[] games;
    public Game? Chosen => List.SelectedItem as Game;

    public PickWindow(Game game, IEnumerable<Game> others)
    {
        InitializeComponent();
        // its own series first: that is where the main game most likely is
        games = [.. others.OrderBy(g => g.Series.Equals(game.Series, StringComparison.OrdinalIgnoreCase) ? 0 : 1)];
        Ask.Text = $"Which game does {game.Title} belong to? They then share one card." + (game.IsStack ? " Its own expansions come along." : "");
        List.ItemsSource = games;
        Loaded += (_, _) => FindBox.Focus();
    }

    void Narrow(object sender, TextChangedEventArgs e)
    {
        var search = new Search(FindBox.Text);
        List.ItemsSource = games.Where(search.Fits).ToArray();
        if (!search.Empty) List.SelectedIndex = 0;
    }

    void FindKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Down or Key.Up) || List.Items.Count == 0) return;
        List.SelectedIndex = Math.Clamp(List.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, List.Items.Count - 1);
        List.ScrollIntoView(List.SelectedItem);
        e.Handled = true;
    }

    void Picked(object sender, SelectionChangedEventArgs e) => UseButton.IsEnabled = Chosen != null;
    void DoubleClicked(object sender, MouseButtonEventArgs e) { if (Chosen != null && ((FrameworkElement)e.OriginalSource).DataContext is Game) DialogResult = true; }
    void Use(object sender, RoutedEventArgs e) => DialogResult = true;
}
