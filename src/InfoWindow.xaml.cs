using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace UniversalLauncher;

// Chooses which game of LaunchBox's database a game is.
public partial class InfoWindow : Window
{
    readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly string folder;
    readonly Game game;
    readonly int? now;
    int asked;
    public int? Id { get; private set; }      // 0: none of them. null: the launcher chooses.

    public InfoWindow(string folder, Game game, int? now)
    {
        InitializeComponent();
        (this.folder, this.game, this.now) = (folder, game, now);
        Title = $"Which game is {game.Title}?";
        FindBox.Text = game.Title;
        wait.Tick += (_, _) => Look();
        Closed += (_, _) => wait.Stop();
        Loaded += (_, _) => { FindBox.Focus(); FindBox.SelectAll(); };
    }

    void Typed(object sender, TextChangedEventArgs e) { wait.Stop(); wait.Start(); }

    async void Look()
    {
        wait.Stop();
        int mine = ++asked;
        string text = FindBox.Text;
        List<Facts.Entry> hits;
        try { hits = await Task.Run(() => Facts.Find(folder, text, game.System)); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { State.Text = x.Message; return; }
        if (mine != asked) return;
        List.ItemsSource = hits;
        List.SelectedItem = hits.Find(h => h.Id == now);
        State.Text = hits.Count == 0 ? "No game with these words. Try fewer words." : hits.Count == 100 ? "The first 100. Type more to narrow it down, such as the year." : "";
    }

    async void Picked(object sender, SelectionChangedEventArgs e)
    {
        UseButton.IsEnabled = List.SelectedItem != null;
        Line.Text = Words.Text = "";
        if (List.SelectedItem is not Facts.Entry entry) return;
        try
        {
            var page = await Task.Run(() => Facts.Read(folder, entry.Id));
            if (!ReferenceEquals(List.SelectedItem, entry) || page == null) return;
            (Line.Text, Words.Text) = (page.Line, page.Text == "" ? "It has no description." : page.Text);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Words.Text = x.Message; }
    }

    void Done(int? id) { Id = id; DialogResult = true; }
    void Use(object sender, RoutedEventArgs e) { if (List.SelectedItem is Facts.Entry entry) Done(entry.Id); }
    void UseNone(object sender, RoutedEventArgs e) => Done(0);
    void UseBest(object sender, RoutedEventArgs e) => Done(null);
    void DoubleClicked(object sender, MouseButtonEventArgs e) { if (((FrameworkElement)e.OriginalSource).DataContext is Facts.Entry) Use(sender, e); }
}
