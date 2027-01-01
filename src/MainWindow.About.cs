using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace UniversalLauncher;

// The page of one game: what to know about it, the player's own notes, its artwork and its folders.
public partial class MainWindow
{
    readonly DispatcherTimer saveNotes = new() { Interval = TimeSpan.FromMilliseconds(700) };
    Game? about;
    bool notesDirty;
    const string Pictures = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff|All files|*.*";

    static Game GameOf(object sender) => (Game)((FrameworkElement)sender).DataContext;

    void ShowAbout(object sender, RoutedEventArgs e) { ShowPage(GameOf(sender)); BackButton.Focus(); }

    void ShowPage(Game game)
    {
        SaveNotes();
        about = game;
        AgainButton.Visibility = Visibility.Collapsed;
        AboutPage.DataContext = about;
        filling = true;
        Notes.Text = settings.Games.TryGetValue(about.Key, out var extra) ? extra.Notes : "";
        NotesState.Text = "";
        filling = false;
        SavesButton.Visibility = about.Saves == null ? Visibility.Collapsed : Visibility.Visible;
        HistoryButton.Visibility = about.SaveFiles.Length > 0 && about.Collection.Saves && SaveList.Manager(settings) != null ? Visibility.Visible : Visibility.Collapsed;
        AboutPlace.Text = $"Folder: {about.InstallFolder}" + (about.Saves == null ? "" : $"\nSaves: {about.Saves}") + (about.HardDisk == "" ? "" : $"\nOn a hard disk: {about.HardDisk}");
        ShowOwnArtwork();
        AddedButtons.Visibility = about.IsAdded ? Visibility.Visible : Visibility.Collapsed;
        Library.Visibility = Visibility.Collapsed;
        AboutPage.Visibility = Visibility.Visible;
        AboutScroll.ScrollToHome();
        ShowStack();
        ShowScaling();
        ShowFacts();
    }

    void CloseAbout(object sender, RoutedEventArgs e) => CloseAbout();

    void CloseAbout()
    {
        SaveNotes();
        about = null;
        factsStop?.Cancel();
        AboutPage.Visibility = Visibility.Collapsed;
        Library.Visibility = Visibility.Visible;
    }

    void NotesEdited(object sender, TextChangedEventArgs e)
    {
        if (filling) return;
        notesDirty = true;
        NotesState.Text = "";
        saveNotes.Stop();
        saveNotes.Start();
    }

    void LeftNotes(object sender, RoutedEventArgs e) => SaveNotes();

    void SaveNotes()
    {
        saveNotes.Stop();
        if (!notesDirty || about == null) return;
        settings.For(about).Notes = Notes.Text;
        if (TrySave(out string? why)) { notesDirty = false; NotesState.Text = "Saved"; }
        else NotesState.Text = "Not saved: " + why;
    }

    bool TrySave(out string? why)
    {
        why = null;
        try { settings.Save(); return true; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { why = x.Message; return false; }
    }

    void ChangeArtwork(object sender, RoutedEventArgs e)
    {
        var game = GameOf(sender);
        var pick = new OpenFileDialog { Title = "Artwork for " + game.Title, Filter = Pictures };
        if (pick.ShowDialog(this) == true) SetArtwork(game, pick.FileName);
    }

    void DragPicture(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void DropPicture(object sender, DragEventArgs e)
    {
        if (about != null && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) SetArtwork(about, files[0]);
    }

    // a copy is kept, so the chosen file may go
    void SetArtwork(Game game, string? file)
    {
        if (file != null && PictureConverter.Read(file, 64) == null) { Say($"{Path.GetFileName(file)} could not be read as a picture. PNG and JPG always work."); return; }
        var extra = settings.For(game);
        string? before = extra.Picture;
        try
        {
            if (file == null) extra.Picture = null;
            else
            {
                extra.Picture = Settings.KeepPicture(file);
            }
            settings.Save();
            game.Picture = extra.Picture == null ? game.OwnPicture : Path.Combine(App.Data, extra.Picture);
            if (before != null) File.Delete(Path.Combine(App.Data, before));
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Say("The artwork was not changed: " + x.Message); }
        ShowOwnArtwork();
    }

    void FindArtwork(object sender, RoutedEventArgs e)
    {
        var game = GameOf(sender);
        if (LaunchBoxFolder() is not string folder) return;
        var window = new ArtWindow(folder, game.Title) { Owner = this };
        if (window.ShowDialog() == true) SetArtwork(game, window.Chosen);
    }

    // asked for once, if it is not in one of the usual places
    string? LaunchBoxFolder()
    {
        if (LaunchBox.Folder(settings) is string found) return found;
        if (!Ask("LaunchBox was not found on this PC. Its Images folder is where the box art comes from.\n\nDo you want to show where LaunchBox is?")) return null;
        var pick = new OpenFolderDialog { Title = "The folder of LaunchBox" };
        if (pick.ShowDialog(this) != true) return null;
        settings.LaunchBox = pick.FolderName;
        if (LaunchBox.Folder(settings) != pick.FolderName) { settings.LaunchBox = null; Say($"{pick.FolderName} has no Images folder."); return null; }
        TrySave(out _);
        return pick.FolderName;
    }

    void ResetArtwork(object sender, RoutedEventArgs e) => SetArtwork(GameOf(sender), null);

    void ShowOwnArtwork() => OwnArtwork.Visibility = about != null && about.Picture != about.OwnPicture ? Visibility.Visible : Visibility.Collapsed;

    void ViewInExplorer(object sender, RoutedEventArgs e) => Explore(GameOf(sender).InstallFolder);

    void OpenSaves(object sender, RoutedEventArgs e)
    {
        string saves = GameOf(sender).Saves!;
        if (File.Exists(saves)) Process.Start("explorer.exe", $"/select,\"{saves}\"");
        else if (Directory.Exists(saves)) Explore(saves);
        else Say($"There are no saves yet. They will be in {saves}");
    }

    void SaveHistory(object sender, RoutedEventArgs e)
    {
        try { SaveList.OpenHistory(settings, GameOf(sender)); }
        catch (Exception x) when (x is System.ComponentModel.Win32Exception or IOException) { Say("The Emulator Save Manager did not start: " + x.Message); }
    }

    void Explore(string folder)
    {
        if (Directory.Exists(folder)) Process.Start("explorer.exe", $"\"{folder}\"");
        else Say($"{folder} was not found.");
    }

    void Say(string text) => MessageBox.Show(this, text, Title);
    bool Ask(string text) => MessageBox.Show(this, text, Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
}
