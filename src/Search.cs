using System.Globalization;
using System.Text;

namespace UniversalLauncher;

// Finds games by what people type: "fear" for F.E.A.R., "hexen 2" for Hexen II, "nolf" for No One Lives Forever, or a year.
public class Search
{
    readonly string[] words;
    public Search(string text) => words = Tokens(text);
    public bool Empty => words.Length == 0;

    // Every word has to fit somewhere.
    public bool Fits(Game g) => Fits(g.Title, g.Series, g.System, g.Year, g.Kinds);

    // kinds: genres and makers
    public bool Fits(string title, string series, string system, int year, string kinds = "")
    {
        if (Empty) return true;
        string[] name = Tokens(title), group = series == title ? [] : Tokens(series), kind = Tokens(system), more = Tokens(kinds);
        return words.All(w => In(w, name) || In(w, group) || kind.Contains(w) || w == year.ToString() || IsKind(w, more));
    }

    // the start of a word is enough: "sport", "lucas"
    static bool IsKind(string word, string[] kinds)
    {
        if (word.Length < 3) return kinds.Contains(word);
        word = word switch { "rpg" or "rpgs" => "role", "fps" => "shooter", _ when word.Length > 4 && word.EndsWith('s') && !word.EndsWith("ss") => word[..^1], _ => word };
        return kinds.Any(k => k.StartsWith(word));
    }

    static bool In(string word, string[] name)
    {
        if (word.All(char.IsDigit)) return name.Any(n => n.StartsWith(word) || Number(n) == word);
        if (name.Any(n => n.Contains(word))) return true;
        for (int i = 0; i < name.Length; i++) if (string.Concat(name[i..]).StartsWith(word)) return true;   // written apart there
        return word.Length > 2 && string.Concat(name.Select(n => n[0])).Contains(word);                     // the first letters
    }

    static string? Number(string token) => token switch
    {
        "ii" => "2", "iii" => "3", "iv" => "4", "v" => "5", "vi" => "6", "vii" => "7", "viii" => "8", "ix" => "9", "x" => "10",
        "xi" => "11", "xii" => "12", "xiii" => "13", _ => null,
    };

    // one word for a whole title, the same however it is written: "The Hexen II" and "hexen 2"
    public static string Plain(string title)
    {
        string[] words = Tokens(title);
        return string.Concat((words.Length > 1 && words[0] == "the" ? words[1..] : words).Select(w => Number(w) ?? w));
    }

    // lower case, without accents; an apostrophe does not part a word
    static string[] Tokens(string text)
    {
        var plain = new StringBuilder();
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c)) plain.Append(char.ToLowerInvariant(c));
            else if (c is not ('\'' or '\u2019') && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(' ');
        }
        return plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
