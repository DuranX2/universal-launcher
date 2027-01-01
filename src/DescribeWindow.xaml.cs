using System.Windows;

namespace UniversalLauncher;

// The player's own description of a game.
public partial class DescribeWindow : Window
{
    public string? Result { get; private set; }      // null: not an own one any more

    public DescribeWindow(string title, string text, bool own, bool launchBoxHasOne)
    {
        InitializeComponent();
        Title = "Description of " + title;
        Words.Text = text;
        BackButton.Content = launchBoxHasOne ? "Use LaunchBox's again" : "Remove it";
        BackButton.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => { Words.Focus(); Words.CaretIndex = Words.Text.Length; };
    }

    void Save(object sender, RoutedEventArgs e) { Result = Words.Text.Replace("\r\n", "\n").Trim(); DialogResult = true; }
    void GoBack(object sender, RoutedEventArgs e) => DialogResult = true;
}
