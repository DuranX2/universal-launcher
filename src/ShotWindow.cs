using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace UniversalLauncher;

// One screenshot, large. A click or an arrow key goes to the next, Esc closes it.
sealed class ShotWindow : Window
{
    readonly Image image = new() { Stretch = Stretch.Uniform };
    readonly string[] shots;
    int at;

    public ShotWindow(string[] shots, int first)
    {
        this.shots = shots;
        at = first;
        Background = Brushes.Black;
        Content = image;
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
        image.Source = PictureConverter.Read(shots[at]);
        Title = $"Screenshot {at + 1} of {shots.Length}";
    }
}
