using System.IO;
using System.Windows;

namespace UniversalLauncher;

public partial class App : Application
{
    static Mutex? single;
    static string name = "";
    EventWaitHandle? show;
    public static string Ready => name + ".ready";   // set by a new version once its window is there

    // the version that takes over needs the place of this one
    public static void Release() { single?.Dispose(); single = null; }
    public static void Claim() => single = new Mutex(true, name);

    // collections, notes, pictures, where moved games are: the folder data beside the program, or the one after --data
    public static string Data { get; private set; } = "";
    public static bool IsDefault { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string? After(string option) => Array.IndexOf(e.Args, option) is >= 0 and var i && i + 1 < e.Args.Length ? e.Args[i + 1] : null;
        IsDefault = After("--data") == null;
        Data = Path.GetFullPath(After("--data") ?? Path.Combine(AppContext.BaseDirectory, "data"));
        if (!IsDefault && After("--updates") is string feed && Uri.TryCreate(feed, UriKind.Absolute, out var uri) && uri.IsLoopback) Updater.Feed = feed;   // for tests
        name = "UniversalLauncher." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Data.ToLowerInvariant())))[..16];
        show = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".show");
        single = new Mutex(true, name, out bool first);
        if (!first) { show.Set(); Shutdown(); return; }   // the one that is open comes to the front

        DispatcherUnhandledException += (_, x) =>
        {
            MessageBox.Show(x.Exception.Message, "Universal Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            x.Handled = true;
        };
        var window = new MainWindow();
        MainWindow = window;
        if (e.Args.Contains("--updated"))
            window.ContentRendered += (_, _) => { if (EventWaitHandle.TryOpenExisting(Ready, out var ready)) using (ready) ready.Set(); };
        window.Show();
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(window.BringBack), null, -1, false);
    }
}
