using SkiaSharp;

namespace FirmaPdf.Core.Drawing;

/// <summary>A line of text and how it looks. <paramref name="Size"/> is in points.</summary>
public sealed record TextSpec(string Text, string Family, double Size, bool Bold, bool Italic, InkColor Ink);

/// <summary>Turns text into outlines, so the PDF never depends on the font being installed.</summary>
public static class TextOutliner
{
    /// <summary>Font size used for the outline, in artwork units.</summary>
    public const float FontSize = 100;

    /// <summary>Outlines the text. Returns null when no character leaves ink.</summary>
    public static VectorArtwork? Create(string text, SKTypeface typeface, InkColor ink)
    {
        using var font = new SKFont(typeface, FontSize);
        return VectorArtwork.FromPath(Outline(text, font), ink);
    }

    /// <summary>
    /// Outlines a line of text. Unlike <see cref="Create"/>, the box goes from the top of the font to
    /// its bottom, so the text stays on its line while it is being edited.
    /// </summary>
    /// <returns>The artwork, or null when no character leaves ink.</returns>
    public static VectorArtwork? CreateLine(TextSpec spec)
    {
        using var typeface = SKTypeface.FromFamilyName(
            spec.Family,
            spec.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
            SKFontStyleWidth.Normal,
            spec.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
        using var font = new SKFont(typeface ?? SKTypeface.Default, FontSize);
        // Families without their own bold or italic get a drawn one, as Word does.
        font.Embolden = spec.Bold && !font.Typeface.IsBold;
        font.SkewX = spec.Italic && !font.Typeface.IsItalic ? -0.25f : 0;

        var path = Outline(spec.Text, font);
        if (path.Commands.Count == 0) return null;
        var top = -font.Metrics.Ascent;
        return new(
            path.Map(p => new(p.X, p.Y + top)).ToSvg(), spec.Ink.ToHex(),
            font.MeasureText(spec.Text), top + font.Metrics.Descent);
    }

    private static VectorPath Outline(string text, SKFont font)
    {
        var path = new VectorPath();
        using var outline = font.GetTextPath(text, new SKPoint(0, 0));
        if (outline is null) return path;
        using var iterator = outline.CreateRawIterator();
        var points = new SKPoint[4];
        SKPathVerb verb;
        while ((verb = iterator.Next(points)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move: path.MoveTo(P(points[0])); break;
                case SKPathVerb.Line: path.LineTo(P(points[1])); break;
                case SKPathVerb.Quad: AddConic(path, points, 1); break;
                case SKPathVerb.Conic: AddConic(path, points, iterator.ConicWeight()); break;
                case SKPathVerb.Cubic: path.CubicTo(P(points[1]), P(points[2]), P(points[3])); break;
                case SKPathVerb.Close: path.Close(); break;
            }
        }
        return path;
    }

    // With a weight of 1 a conic is a quadratic curve and the conversion is exact.
    private static void AddConic(VectorPath path, SKPoint[] p, double weight)
    {
        var k = 4.0 / 3 * weight / (1 + weight);
        path.CubicTo(
            new(p[0].X + k * (p[1].X - p[0].X), p[0].Y + k * (p[1].Y - p[0].Y)),
            new(p[2].X + k * (p[1].X - p[2].X), p[2].Y + k * (p[1].Y - p[2].Y)),
            P(p[2]));
    }

    private static PointD P(SKPoint p) => new(p.X, p.Y);
}
