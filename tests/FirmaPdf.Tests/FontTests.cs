using System.Text;
using FirmaPdf.Core.Drawing;
using FirmaPdf.Core.Pdf;
using SkiaSharp;

namespace FirmaPdf.Tests;

public class FontTests
{
    private static readonly string[] Installed =
        ["Arial", "Arial Black", "Calibri", "Calibri Light", "Courier New", "Times New Roman"];

    [Theory]
    [InlineData("ABCDEF+Calibri", "Calibri", false, false, true)]
    [InlineData("ABCDEF+Calibri-BoldItalic", "Calibri", true, true, true)]
    [InlineData("Calibri,Bold", "Calibri", true, false, true)]
    [InlineData("ABCDEF+Calibri-Light", "Calibri Light", false, false, true)]
    [InlineData("ArialMT", "Arial", false, false, true)]
    [InlineData("Arial-BoldMT", "Arial", true, false, true)]
    [InlineData("Arial-Black", "Arial Black", false, false, true)]
    [InlineData("TimesNewRomanPSMT", "Times New Roman", false, false, true)]
    [InlineData("TimesNewRomanPS-BoldItalicMT", "Times New Roman", true, true, true)]
    [InlineData("Helvetica-Oblique", "Arial", false, true, true)]
    [InlineData("Times-Roman", "Times New Roman", false, false, true)]
    [InlineData("AGaramondPro-Regular", "Times New Roman", false, false, false)]
    [InlineData("DejaVuSansMono", "Courier New", false, false, false)]
    [InlineData("OpenSans-Bold", "Arial", true, false, false)]
    public void Pdf_font_names_find_their_installed_family(string name, string family, bool bold, bool italic, bool exact) =>
        Assert.Equal(new FontMatch(family, bold, italic, exact), FontMatcher.Match(name, Installed));

    [Fact]
    public void Installed_fonts_include_arial() => Assert.Contains("Arial", FontMatcher.InstalledFamilies);

    [Fact]
    public void The_body_font_wins_over_the_title() =>
        Assert.Equal(new DocumentFont("Times-Roman", 11), DocumentFontDetector.Detect(TextPdf(scale: 1)));

    [Fact]
    public void Size_is_the_one_seen_on_the_page() =>
        Assert.Equal(new DocumentFont("Times-Roman", 5.5), DocumentFontDetector.Detect(TextPdf(scale: 0.5)));

    [Fact]
    public void Files_without_text_have_no_font() => Assert.Null(DocumentFontDetector.Detect([1, 2, 3]));

    [Fact]
    public void Text_line_keeps_its_height_whatever_the_letters()
    {
        var spec = new TextSpec("a", "Arial", 12, false, false, InkColor.Black);

        Assert.Equal(TextOutliner.CreateLine(spec)!.Height, TextOutliner.CreateLine(spec with { Text = "Ágil" })!.Height);
        Assert.Null(TextOutliner.CreateLine(spec with { Text = "  " }));
    }

    [Fact]
    public void Bold_italic_and_family_change_the_outline()
    {
        var spec = new TextSpec("Firma", "Arial", 12, false, false, InkColor.Black);
        var paths = new[] { spec, spec with { Bold = true }, spec with { Italic = true }, spec with { Family = "Times New Roman" } }
            .Select(s => TextOutliner.CreateLine(s)!.PathData);

        Assert.Equal(4, paths.Distinct().Count());
    }

    [Fact]
    public void Any_artwork_changes_colour_without_changing_shape()
    {
        var red = new InkColor(255, 0, 0);
        var mark = Marks.Create(MarkKind.Check, InkColor.Blue);
        Assert.Equal(mark with { Ink = "#FF0000" }, mark.WithInk(red));

        using var bitmap = new SKBitmap(new SKImageInfo(2, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        bitmap.Pixels = [new SKColor(0, 0, 255, 128), SKColors.Transparent];
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var changed = Assert.IsType<RasterArtwork>(new RasterArtwork(png.ToArray(), 2, 1).WithInk(red));
        using var result = SKBitmap.Decode(changed.Png, new SKImageInfo(2, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        Assert.Equal(new SKColor(255, 0, 0, 128), result.GetPixel(0, 0));
        Assert.Equal(0, result.GetPixel(1, 0).Alpha);
    }

    /// <summary>A page with a bold 20 point title and a longer body in Times at 11 points.</summary>
    internal static byte[] TextPdf(double scale)
    {
        var content = FormattableString.Invariant($"{scale} 0 0 {scale} 0 0 cm BT /F1 20 Tf 60 760 Td (Contrato) Tj ET ")
            + string.Concat(Enumerable.Range(0, 12).Select(i =>
                $"BT /F2 11 Tf 60 {710 - i * 20} Td (Texto de ejemplo del documento que se va a firmar, linea {i + 1}.) Tj ET "));
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R /F2 6 0 R >> >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Times-Roman /Encoding /WinAnsiEncoding >>",
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
