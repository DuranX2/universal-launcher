using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace UniversalLauncher;

// Pictures are read whole and let go, so a port can still write or delete the file.
public class PictureConverter(int width, bool brush) : IValueConverter
{
    public static readonly PictureConverter Small = new(220, false);
    public static readonly PictureConverter Cover = new(480, false);
    public static readonly PictureConverter Glow = new(10, true);     // so few pixels that stretching blurs them: the colours of the cover, behind it
    public static readonly PictureConverter Backdrop = new(800, true);

    public static BitmapImage? Read(string? file, int width = 0)
    {
        if (file == null) return null;
        try
        {
            var image = new BitmapImage();
            using var stream = File.OpenRead(file);
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (width > 0) image.DecodePixelWidth = width;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException) { return null; }
    }

    public object? Convert(object value, Type type, object parameter, CultureInfo culture)
    {
        if (!brush) return Read(value as string, width) ?? DependencyProperty.UnsetValue;
        if (Read(value as string, width) is { } picture) return new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
        return new LinearGradientBrush(Color.FromRgb(0x3A, 0x4A, 0x5C), Color.FromRgb(0x1C, 0x22, 0x2B), 60);
    }

    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
