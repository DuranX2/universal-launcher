using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace UniversalLauncher;

// One screenshot, large. A click or an arrow key goes to the next, Esc closes it. True as the result: Current is to be removed.
sealed class ShotWindow : Window
{
    readonly Image image = new() { Stretch = Stretch.Uniform };
    readonly Button remove = new() { Content = "Remove this screenshot..." };
    readonly MainWindow.Shot[] shots;
    int at;
    public MainWindow.Shot Current => shots[at];

    public ShotWindow(MainWindow.Shot[] shots, int first)
    {
        this.shots = shots;
        at = first;
        Background = Brushes.Black;
        ThemeMode = ThemeMode.Dark;
        var solid = new Border      // readable on any picture
        {
            Child = remove, Background = new SolidColorBrush(Color.FromRgb(0x20, 0x24, 0x2A)), CornerRadius = new(4), Margin = new(16),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
        };
        Content = new Grid { Children = { image, solid } };
        remove.Click += (_, _) => DialogResult = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        (Width, Height) = (1200, 900);
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        MouseLeftButtonUp += (_, _) => Go(1);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key is Key.Right or Key.Space or Key.Enter) Go(1);
            else if (e.Key == Key.Left) Go(-1);
        };
        Loaded += (_, _) => Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Go(0);
    }

    void Go(int by)
    {
        at = (at + by + shots.Length) % shots.Length;
        image.Source = PictureConverter.Read(Current.File);
        remove.Visibility = Current.Own ? Visibility.Visible : Visibility.Collapsed;
        Title = $"Screenshot {at + 1} of {shots.Length}";
    }
}
