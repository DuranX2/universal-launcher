using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace UniversalLauncher;

// Searching the library, and expansions stacked on their main game.
public partial class MainWindow
{
    void ShowFound()
    {
        var search = new Search(FindBox.Text);
        // an expansion that fits shows by itself, unless the card of its main game is there already
        foreach (Game g in games) g.Listed = search.Fits(g) && (g.Main == null || !search.Empty && !search.Fits(g.Main));
        bool none = !search.Empty && games.Count > 0 && !games.Any(g => g.Listed);
        NoHits.Visibility = none ? Visibility.Visible : Visibility.Collapsed;
        if (!none) return;
        var elsewhere = all.Where(g => g.Collection != current && search.Fits(g)).GroupBy(g => g.Collection).Select(c => $"{c.Key.Name} ({c.Count()})").ToArray();
        NoHits.Text = $"No game in {current.Name} fits \u201c{FindBox.Text.Trim()}\u201d." + (elsewhere.Length > 0 ? " Found in " + string.Join(", ", elsewhere) + "." : "");
    }

    void Find(object sender, TextChangedEventArgs e)
    {
        ClearFind.Visibility = FindBox.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        FindHint.Visibility = FindBox.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        ShowFound();
        LibraryScroll.ScrollToHome();
    }

    void StopFinding(object sender, RoutedEventArgs e) { FindBox.Clear(); FindBox.Focus(); }

    void FindKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && FindBox.Text != "") FindBox.Clear();
        else if (e.Key is Key.Enter or Key.Down) GameList.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        else return;
        e.Handled = true;
    }

    bool InLibrary => Tabs.SelectedIndex == 0 && Library.Visibility == Visibility.Visible;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
        Tabs.SelectedIndex = 0;
        CloseAbout();
        FindBox.Focus();
        FindBox.SelectAll();
        e.Handled = true;
    }

    // typing in the library searches, wherever the focus is
    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        base.OnPreviewTextInput(e);
        if (!InLibrary || Keyboard.FocusedElement is TextBoxBase or ComboBox or ComboBoxItem or MenuItem || e.Text.Length == 0 || !char.IsLetterOrDigit(e.Text[0])) return;
        FindBox.Focus();
        FindBox.Text += e.Text;
        FindBox.CaretIndex = FindBox.Text.Length;
        e.Handled = true;
    }

    // a stack asks which one
    void PlayCard(object sender, RoutedEventArgs e)
    {
        Game game = GameOf(sender);
        if (!game.IsStack) { Play(game); return; }
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = PlacementMode.Bottom };
        foreach (Game g in game.Whole)
        {
            var item = new MenuItem { Header = new TextBlock { Text = g.Title + (g.Missing ? " (not found)" : g.Running ? " (running)" : "") }, IsEnabled = g.CanPlay };
            System.Windows.Automation.AutomationProperties.SetName(item, g.Title);
            item.Click += (_, _) => Play(g);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    void ShowStack()
    {
        Game main = about!.Main ?? about;
        filling = true;
        StackList.ItemsSource = main.IsStack ? main.Whole.ToArray() : null;
        StackList.SelectedItem = about;
        filling = false;
        StackList.Visibility = main.IsStack ? Visibility.Visible : Visibility.Collapsed;
        UnstackButton.Visibility = about.Main != null ? Visibility.Visible : Visibility.Collapsed;
        PutUnderButton.Visibility = about.Main == null && games.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    void StackPicked(object sender, SelectionChangedEventArgs e)
    {
        if (!filling && StackList.SelectedItem is Game g && g != about) ShowPage(g);
    }

    void PutUnder(object sender, RoutedEventArgs e)
    {
        Game game = GameOf(sender);
        var window = new PickWindow(game, games.Where(g => g != game && g.Main == null)) { Owner = this };
        if (window.ShowDialog() != true || window.Chosen is not Game main) return;
        Stacks.Put(game, main, settings);
        Restacked();
    }

    void Unstack(object sender, RoutedEventArgs e) { Stacks.Free(GameOf(sender), settings); Restacked(); }

    void SuggestStacks(object sender, RoutedEventArgs e)
    {
        var window = new StackWindow(Stacks.Suggest(games)) { Owner = this };
        if (window.ShowDialog() != true) return;
        foreach (var s in window.Chosen) Stacks.Put(s.Game, s.Main, settings);
        Restacked();
    }

    void Restacked()
    {
        if (!TrySave(out string? why)) Say("The stacks were not saved: " + why);
        Stacks.Link(all, settings);
        Count();
        Arrange();
        if (about != null) ShowStack();
    }
}
