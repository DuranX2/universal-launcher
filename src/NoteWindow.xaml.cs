using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace UniversalLauncher;

// The box that asks what is wrong. It covers the game's whole screen with the marked picture, so it does not matter what the
// paused window behind it looks like.
public partial class NoteWindow : Window
{
    readonly TaskCompletionSource<string> answer = new();
    readonly HashSet<int> pressed = [], held = [];
    TaskCompletionSource? seen;
    bool done;

    public Task<string> Answer => answer.Task;

    public NoteWindow(Bug bug, nint game)
    {
        InitializeComponent();
        Heading.Text = $"What is wrong in {bug.Game.Title}?";
        State.Text = "The picture and your place in the game are saved" + (bug.Place == "" ? "." : $": {bug.Place}.");
        Picture.Source = PictureConverter.Read(bug.Picture);
        SourceInitialized += (_, _) =>
        {
            var r = Native.MonitorOf(game);
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, -1, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x0010 /* no activate */);
        };
        SizeChanged += (_, e) =>   // as large on every screen, seen from where one plays
        {
            double scale = Math.Clamp(e.NewSize.Height / 900, 0.8, 2.5);
            Box.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
        };
        ComponentDispatcher.ThreadFilterMessage += Filter;
        Closed += (_, _) => ComponentDispatcher.ThreadFilterMessage -= Filter;
        ContentRendered += (_, _) =>
        {
            for (int k = 8; k < 255; k++) if ((Native.GetAsyncKeyState(k) & 0x8000) != 0) held.Add(k);
            Native.ComeToFront(new WindowInteropHelper(this).Handle);
            Activate();
            Text.Focus();
        };
    }

    public void NotPaused() => State.Text += " The game could not be paused.";

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { e.Handled = true; Finished(); }
        else if (key == Key.Enter && !LaterButton.IsKeyboardFocused && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; Finished(); }
        base.OnPreviewKeyDown(e);
    }

    // Keys still held from playing would type themselves: a key counts from its first press in this box.
    void Filter(ref MSG msg, ref bool handled)
    {
        int key = (int)msg.wParam;
        if (msg.message is 0x0101 or 0x0105) { held.Remove(key); pressed.Remove(key); }   // up
        if (msg.message is not (0x0100 or 0x0104)) return;   // down
        bool repeat = (msg.lParam >> 30 & 1) != 0;
        if (repeat && (held.Contains(key) || !pressed.Contains(key))) handled = true;
        else { held.Remove(key); pressed.Add(key); }
    }

    void Save(object sender, RoutedEventArgs e) => Finished();
    void Later(object sender, RoutedEventArgs e) => Finished();

    // whatever was typed is kept, also with Esc
    void Finished()
    {
        if (seen != null) { seen.TrySetResult(); return; }
        Text.IsReadOnly = true;
        answer.TrySetResult(Text.Text.Trim());
    }

    // the text could not be written: it stays on the screen, to be copied, until the next Enter or Esc
    public Task Failed(string why)
    {
        seen = new();
        State.Text = "This could not be saved: " + why + " Copy it, then press Enter.";
        return seen.Task;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!done) { e.Cancel = true; Finished(); }   // Alt+F4
        base.OnClosing(e);
    }

    public void Finish() { done = true; Close(); }
}
