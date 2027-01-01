using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace UniversalLauncher;

// Black behind a game that keeps the desktop's resolution. Some draw their first pictures and films in a corner by themselves, with the desktop
// around them. It goes right behind the game's own window, never takes the focus, and is gone while another program is in front.
sealed class Backdrop
{
    delegate bool Each(nint window, nint extra);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, nint extra);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out Native.RECT rect);
    [DllImport("user32.dll")] static extern nint GetWindow(nint window, uint which);

    const uint NoActivate = 0x10, NoSize = 1, NoMove = 2, Shown = 0x40, Hidden = 0x80;

    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    Game[] games = [];
    HwndSource? black;
    bool visible;

    public Backdrop() => timer.Tick += (_, _) => Look();

    // the games it is for that run now
    public void For(Game[] running)
    {
        games = running;
        if (games.Length > 0) timer.Start();
        else { timer.Stop(); Hide(); }
    }

    void Look()
    {
        int process = Native.ProcessOf(Native.GetForegroundWindow());
        if (Native.PathOf(process) is not string path || !games.Any(g => g.Owns(path)) || FullScreen(process) is not nint game) { Hide(); return; }
        if (visible && GetWindow(game, 2 /* the next one behind */) == black!.Handle) return;
        black ??= new HwndSource(new HwndSourceParameters("Behind the game")
        {
            WindowStyle = unchecked((int)0x80000000) /* popup */, ExtendedWindowStyle = 0x08000080 /* no activate, not in the taskbar */, Width = 1, Height = 1,
        }) { RootVisual = new Border { Background = Brushes.Black }, CompositionTarget = { BackgroundColor = Colors.Black } };
        var m = Native.MonitorOf(game);
        Native.SetWindowPos(black.Handle, game, m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top, NoActivate | Shown);
        visible = true;
    }

    void Hide()
    {
        if (!visible) return;
        visible = false;
        Native.SetWindowPos(black!.Handle, -2 /* not on top */, 0, 0, 0, 0, NoActivate | NoSize | NoMove | Hidden);
    }

    // A window of the game that starts in the corner of the monitor. Its dialogs and start windows do not, and are left alone.
    static nint? FullScreen(int process)
    {
        nint? found = null;
        EnumWindows((w, _) =>
        {
            if (Native.ProcessOf(w) != process || !IsWindowVisible(w) || !GetWindowRect(w, out var r)) return true;
            var m = Native.MonitorOf(w);
            if (r.Left > m.Left || r.Top > m.Top || r.Right - r.Left < 320 || r.Bottom - r.Top < 200) return true;
            found = w;
            return false;
        }, 0);
        return found;
    }
}
