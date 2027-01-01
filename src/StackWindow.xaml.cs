using System.Windows;
using System.Windows.Input;

namespace UniversalLauncher;

// The expansions the launcher thinks it found, to tick what is right.
public partial class StackWindow : Window
{
    readonly List<Stacks.Suggestion> found;
    public IEnumerable<Stacks.Suggestion> Chosen => found.Where(s => s.Chosen);

    public StackWindow(List<Stacks.Suggestion> found)
    {
        InitializeComponent();
        this.found = found;
        Place.Text = found.Count == 0 ? "No more expansions were found. To stack one yourself, right-click its card and choose \u201cPut under another game...\u201d."
            : "These look like expansions of another game here. Each ticked one moves onto the card of its main game. Nothing changes in the games themselves, and it can be undone on the game's page.";
        List.ItemsSource = found;
        Count();
    }

    void Count()
    {
        int n = Chosen.Count();
        StackButton.Content = n == 0 ? "Stack" : $"Stack {n}";
        StackButton.IsEnabled = n > 0;
    }

    void Ticked(object sender, RoutedEventArgs e) => Count();
    void UntickAll(object sender, RoutedEventArgs e) { foreach (var s in found) s.Chosen = false; List.Items.Refresh(); Count(); }

    void ListKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || List.SelectedItem is not Stacks.Suggestion s) return;
        s.Chosen = !s.Chosen;
        List.Items.Refresh();
        Count();
        e.Handled = true;
    }

    void Use(object sender, RoutedEventArgs e) => DialogResult = true;
}
