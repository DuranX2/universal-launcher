using System.IO;
using System.Windows;

namespace UniversalLauncher;

public partial class App : Application
{
    Mutex? single;
    EventWaitHandle? show;

    // collections, notes, pictures, where moved games are: the folder data beside the program, or the one after --data
    public static string Data { get; private set; } = "";
    public static bool IsDefault { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string? After(string option) => Array.IndexOf(e.Args, option) is >= 0 and var i && i + 1 < e.Args.Length ? e.Args[i + 1] : null;
        IsDefault = After("--data") == null;
        Data = Path.GetFullPath(After("--data") ?? Path.Combine(AppContext.BaseDirectory, "data"));
        string name = "UniversalLauncher." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Data.ToLowerInvariant())))[..16];
        show = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".show");
        single = new Mutex(true, name, out bool first);
        if (!first) { show.Set(); Shutdown(); return; }   // the one that is open comes to the front

        DispatcherUnhandledException += (_, x) =>
        {
            MessageBox.Show(x.Exception.Message, "Universal Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            x.Handled = true;
        };
        // the first start beside a Port Launcher takes that over
        string beside = Path.GetFullPath(Path.Combine(Data, "..", "..", "Port Launcher"));
        bool fresh = !File.Exists(Path.Combine(Data, "settings.json")) && File.Exists(Path.Combine(beside, "data", "settings.json"));
        if ((After("--import") ?? (fresh ? beside : null)) is string old)
            try { Settings.Import(old); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
            {
                MessageBox.Show("Nothing was taken over. " + x.Message, "Universal Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(window.BringBack), null, -1, false);
    }
}
