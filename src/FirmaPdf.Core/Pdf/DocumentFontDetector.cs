using PigDocument = UglyToad.PdfPig.PdfDocument;

namespace FirmaPdf.Core.Pdf;

/// <summary>A font as the PDF names it, and its size in points.</summary>
public sealed record DocumentFont(string Name, double Size);

/// <summary>Finds the font most of the text in a PDF is written with.</summary>
public static class DocumentFontDetector
{
    private const int MaxPages = 5;

    /// <summary>
    /// Looks at the first pages and counts letters per font and size, so titles and footnotes don't
    /// win over the body. Returns null for scans and other files without readable text.
    /// </summary>
    public static DocumentFont? Detect(byte[] pdf)
    {
        try
        {
            using var document = PigDocument.Open(pdf);
            var counts = new Dictionary<DocumentFont, int>();
            for (var i = 1; i <= Math.Min(MaxPages, document.NumberOfPages); i++)
            {
                foreach (var letter in document.GetPage(i).Letters)
                {
                    if (string.IsNullOrWhiteSpace(letter.Value) || string.IsNullOrEmpty(letter.FontName)) continue;
                    var size = Math.Round(letter.PointSize * 2, MidpointRounding.AwayFromZero) / 2;
                    if (size is < 4 or > 144) continue;
                    var font = new DocumentFont(letter.FontName, size);
                    counts[font] = counts.GetValueOrDefault(font) + 1;
                }
            }
            return counts.Count == 0 ? null : counts.MaxBy(c => c.Value).Key;
        }
        catch (Exception)
        {
            // Only a convenience: a PDF this reader can't understand still opens, with the default font.
            return null;
        }
    }
}
