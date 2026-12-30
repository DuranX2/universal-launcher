using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace UniversalLauncher;

// Adds or changes a game that has no port.json.
public partial class GameWindow : Window
{
    readonly Func<string?> launchBox;
    string? workIn;
    public Info Result { get; private set; }
    public string? Cover { get; private set; }

    public GameWindow(Info info, string? cover, bool history, bool isNew, Func<string?> launchBox)
    {
        InitializeComponent();
        (Result, this.launchBox, workIn) = (info, launchBox, info.WorkIn);
        Title = isNew ? "Add a game" : info.Title;
        SaveButton.Content = isNew ? "Add" : "Save";
        (TitleBox.Text, SystemBox.Text, YearBox.Text, SeriesBox.Text) = (info.Title, info.System ?? "", info.Year?.ToString() ?? "", info.Series ?? "");
        (ProgramBox.Text, ArgsBox.Text, SavesBox.Text) = (info.Start, info.Args ?? "", info.Saves ?? "");
        SavesHint.Text = history ? "Everything in this folder counts as saves for the save history, so pick one that holds nothing else." : "For the Open saves button.";
        ShowCover(cover);
        Loaded += (_, _) => { TitleBox.Focus(); TitleBox.SelectAll(); };
    }

    void ShowCover(string? file)
    {
        if (PictureConverter.Read(file, 480) is not { } image) { if (file != null) Wrong.Text = "That file could not be read as a picture."; return; }
        (Cover, CoverImage.Source, NoCover.Visibility) = (file, image, Visibility.Collapsed);
    }

    void FromLaunchBox(object sender, RoutedEventArgs e)
    {
        if (launchBox() is not string folder) return;
        var window = new ArtWindow(folder, TitleBox.Text) { Owner = this };
        if (window.ShowDialog() == true) ShowCover(window.Chosen);
    }

    void OwnPicture(object sender, RoutedEventArgs e)
    {
        var pick = new OpenFileDialog { Title = "Box art", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff|All files|*.*" };
        if (pick.ShowDialog(this) == true) ShowCover(pick.FileName);
    }

    void PickProgram(object sender, RoutedEventArgs e)
    {
        var pick = new OpenFileDialog { Title = "The program of the game, or a shortcut to it", Filter = "Programs and shortcuts|*.exe;*.lnk;*.bat;*.cmd|All files|*.*", DereferenceLinks = false };
        if (pick.ShowDialog(this) != true) return;
        var to = Programs.Resolve(pick.FileName);
        (ProgramBox.Text, ArgsBox.Text, workIn) = (to.Start, to.Args, to.WorkIn);
    }

    void PickSaves(object sender, RoutedEventArgs e)
    {
        var pick = new OpenFolderDialog { Title = "Where the game keeps its saves" };
        if (pick.ShowDialog(this) == true) SavesBox.Text = pick.FolderName;
    }

    void Save(object sender, RoutedEventArgs e)
    {
        static string? Or(string s) => s.Trim() is var t && t == "" ? null : t;
        string? start = Or(ProgramBox.Text.Trim().Trim('"')), saves = Or(SavesBox.Text.Trim().Trim('"'));
        int year = 0;
        if (Or(TitleBox.Text) is not string title) Wrong.Text = "It needs a title.";
        else if (Or(YearBox.Text) != null && !(int.TryParse(YearBox.Text.Trim(), out year) && year is > 1950 and < 2200)) Wrong.Text = "The year is not a year.";
        // a drive that is not connected now is no reason to refuse what was there before
        else if (start == null || start != Result.Start && !(Path.IsPathFullyQualified(start) && File.Exists(start))) Wrong.Text = "That program was not found.";
        else if (saves != null && saves != Result.Saves && !(Path.IsPathFullyQualified(Environment.ExpandEnvironmentVariables(saves)) && Directory.Exists(Environment.ExpandEnvironmentVariables(saves)))) Wrong.Text = "That saves folder was not found.";
        else
        {
            if (start != Result.Start && workIn == Result.WorkIn) workIn = null;   // typed in: its own folder
            Result = Result with { Title = title, System = Or(SystemBox.Text), Year = year == 0 ? null : year, Series = Or(SeriesBox.Text), Start = start, Args = Or(ArgsBox.Text), WorkIn = workIn,
                Saves = saves, SaveFiles = saves == null ? null : ["*"] };
            DialogResult = true;
        }
    }
}
