using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace UniversalLauncher;

public partial class CollectionWindow : Window
{
    readonly Collection collection;
    readonly Settings settings;
    string? background;   // as kept before, or a file that was just chosen
    public bool Remove { get; private set; }

    public CollectionWindow(Collection collection, Settings settings, bool isNew)
    {
        InitializeComponent();
        (this.collection, this.settings, background) = (collection, settings, collection.Background);
        Title = isNew ? "New collection" : collection.Name;
        NameBox.Text = collection.Name;
        ColorList.ItemsSource = Collection.Colors.Union([collection.Color]);
        ColorList.SelectedItem = collection.Color;
        BugsBox.IsChecked = collection.Bugs;
        SavesBox.IsChecked = collection.Saves;
        FolderBox.Text = collection.Folder ?? "";
        RemoveButton.Visibility = isNew ? Visibility.Collapsed : Visibility.Visible;
        ShowBackground();
        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    void ShowBackground()
    {
        BackgroundText.Text = background == null ? "" : background == collection.Background ? "Set" : Path.GetFileName(background);
        NoBackground.IsEnabled = background != null;
    }

    void PickBackground(object sender, RoutedEventArgs e)
    {
        var pick = new OpenFileDialog { Title = "Picture behind the games", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|All files|*.*" };
        if (pick.ShowDialog(this) != true) return;
        if (PictureConverter.Read(pick.FileName, 64) == null) { Wrong.Text = "That file could not be read as a picture."; return; }
        background = pick.FileName;
        ShowBackground();
    }

    void ClearBackground(object sender, RoutedEventArgs e) { background = null; ShowBackground(); }

    void PickFolder(object sender, RoutedEventArgs e)
    {
        var pick = new OpenFolderDialog { Title = "Folder with port.json games" };
        if (pick.ShowDialog(this) == true) FolderBox.Text = pick.FolderName;
    }

    void Save(object sender, RoutedEventArgs e)
    {
        string name = NameBox.Text.Trim(), folder = FolderBox.Text.Trim().Trim('"');
        if (name == "") { Wrong.Text = "It needs a name."; return; }
        if (settings.Collections.Any(c => c != collection && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) { Wrong.Text = "Another collection already has that name."; return; }
        if (folder != "" && folder != collection.Folder && !(Path.IsPathFullyQualified(folder) && Directory.Exists(folder))) { Wrong.Text = "That folder was not found."; return; }
        string? before = collection.Background, kept = before;
        try { if (background != before) kept = background == null ? null : Settings.KeepPicture(background); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Wrong.Text = "The picture was not kept: " + x.Message; return; }
        (collection.Name, collection.Color, collection.Background) = (name, (string?)ColorList.SelectedItem ?? collection.Color, kept);
        (collection.Bugs, collection.Saves, collection.Folder) = (BugsBox.IsChecked == true, SavesBox.IsChecked == true, folder == "" ? null : folder);
        if (before != null && before != kept)
            try { File.Delete(Path.Combine(App.Data, before)); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        DialogResult = true;
    }

    void RemoveCollection(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Remove {collection.Name} from the launcher?\n\nThe games added to it leave the launcher, with your notes and artwork for them. The games themselves stay on your PC.",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Remove = true;
        DialogResult = true;
    }
}
