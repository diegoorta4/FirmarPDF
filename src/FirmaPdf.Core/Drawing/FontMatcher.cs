using System.Globalization;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace FirmaPdf.Core.Drawing;

/// <summary>An installed font that stands for one named in a PDF.</summary>
/// <param name="Family">Installed family to use.</param>
/// <param name="Bold">Whether the PDF uses its bold style.</param>
/// <param name="Italic">Whether the PDF uses its italic style.</param>
/// <param name="IsExact">False when the original isn't installed and a similar one was chosen.</param>
public sealed record FontMatch(string Family, bool Bold, bool Italic, bool IsExact);

/// <summary>Finds the installed font that matches a PDF font name such as <c>ABCDEF+Calibri-Bold</c>.</summary>
public static partial class FontMatcher
{
    private const string Sans = "Arial";
    private const string Serif = "Times New Roman";
    private const string Mono = "Courier New";

    private static readonly Lazy<IReadOnlyList<string>> Installed = new(FindInstalledFamilies);

    // Same letter widths or the same design under another name.
    private static readonly Dictionary<string, string> Equivalents = new()
    {
        ["helvetica"] = Sans,
        ["helveticaneue"] = Sans,
        ["liberationsans"] = Sans,
        ["arimo"] = Sans,
        ["nimbussans"] = Sans,
        ["times"] = Serif,
        ["timesroman"] = Serif,
        ["liberationserif"] = Serif,
        ["tinos"] = Serif,
        ["nimbusroman"] = Serif,
        ["courier"] = Mono,
        ["liberationmono"] = Mono,
        ["cousine"] = Mono,
        ["carlito"] = "Calibri",
        ["caladea"] = "Cambria",
    };

    /// <summary>Installed families that can write Latin text, in alphabetical order.</summary>
    public static IReadOnlyList<string> InstalledFamilies => Installed.Value;

    /// <summary>Picks the installed family for a font name taken from a PDF.</summary>
    public static FontMatch Match(string pdfFontName, IReadOnlyList<string> installed)
    {
        var name = SubsetPrefix().Replace(pdfFontName, "");
        var bold = BoldWords().IsMatch(name);
        var italic = ItalicWords().IsMatch(name);

        // "Arial Black" is a family and "Calibri-Black" a style, so the full name goes first.
        var full = Normalize(name);
        var bare = Normalize(FoundrySuffix().Replace(StyleWords().Replace(name, ""), ""));
        var family = Find(full) ?? Find(bare);
        if (family is not null) return new(family, bold && Normalize(family) != full, italic, true);

        if (Equivalents.TryGetValue(bare, out var equivalent) && Find(Normalize(equivalent)) is { } same)
            return new(same, bold, italic, true);

        var similar = MonoWords().IsMatch(name) ? Mono : SerifWords().IsMatch(name) ? Serif : Sans;
        return new(Find(Normalize(similar)) ?? installed.FirstOrDefault() ?? similar, bold, italic, false);

        string? Find(string normalized) => installed.FirstOrDefault(f => Normalize(f) == normalized);
    }

    private static string Normalize(string name) =>
        string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static List<string> FindInstalledFamilies()
    {
        using var manager = SKFontManager.CreateDefault();
        var families = new List<string>();
        foreach (var family in manager.FontFamilies.Distinct())
        {
            // Names with @ are for vertical writing; symbol fonts have no letters. Android calls them all in lower case.
            if (family.StartsWith('@')) continue;
            using var typeface = SKTypeface.FromFamilyName(family);
            if (typeface is not null && typeface.ContainsGlyphs("Aa1"))
                families.Add(OperatingSystem.IsAndroid() ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(family) : family);
        }
        families.Sort(StringComparer.CurrentCultureIgnoreCase);
        return families;
    }

    [GeneratedRegex(@"^[A-Z]{6}\+")]
    private static partial Regex SubsetPrefix();

    [GeneratedRegex("bold|black|heavy|negrita", RegexOptions.IgnoreCase)]
    private static partial Regex BoldWords();

    [GeneratedRegex("italic|oblique|cursiva", RegexOptions.IgnoreCase)]
    private static partial Regex ItalicWords();

    [GeneratedRegex("semibold|demibold|bold|black|heavy|negrita|italic|oblique|cursiva|regular", RegexOptions.IgnoreCase)]
    private static partial Regex StyleWords();

    [GeneratedRegex(@"(PSMT|PS|MT)?[-,\s]*(PSMT|PS|MT)?[-,\s]*$")]
    private static partial Regex FoundrySuffix();

    [GeneratedRegex("courier|mono|consol|typewriter", RegexOptions.IgnoreCase)]
    private static partial Regex MonoWords();

    [GeneratedRegex("(?<!sans.?)serif|times|roman|garamond|georgia|cambria|minion|palatino|baskerville|bookman|^cm[rbt]", RegexOptions.IgnoreCase)]
    private static partial Regex SerifWords();
}
