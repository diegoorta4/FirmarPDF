using System.Globalization;
using System.Text.Json.Serialization;

namespace FirmaPdf.Core.Drawing;

/// <summary>An opaque ink colour.</summary>
public readonly record struct InkColor(byte R, byte G, byte B)
{
    public static readonly InkColor Blue = new(0x1B, 0x3F, 0xB5);
    public static readonly InkColor Black = new(0, 0, 0);

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    /// <exception cref="FormatException">The text is not <c>#RRGGBB</c>.</exception>
    public static InkColor FromHex(string hex)
    {
        if (hex.Length != 7 || hex[0] != '#') throw new FormatException("Expected #RRGGBB.");
        var value = int.Parse(hex.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        return new((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }
}

/// <summary>Something that can be placed on a page. Sizes are its own units; only the ratio matters.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(VectorArtwork), "vector")]
[JsonDerivedType(typeof(RasterArtwork), "raster")]
public abstract record Artwork(double Width, double Height)
{
    /// <summary>Returns the same drawing in another colour.</summary>
    public abstract Artwork WithInk(InkColor ink);

    /// <summary>The colour it is drawn in. A method, so it is not saved twice.</summary>
    public abstract InkColor GetInk();
}

/// <summary>A filled outline in one colour, with its top left corner at (0, 0).</summary>
public sealed record VectorArtwork(string PathData, string Ink, double Width, double Height) : Artwork(Width, Height)
{
    public override Artwork WithInk(InkColor ink) => this with { Ink = ink.ToHex() };
    public override InkColor GetInk() => InkColor.FromHex(Ink);

    /// <summary>Moves the path to the origin and measures it. Returns null for an empty path.</summary>
    public static VectorArtwork? FromPath(VectorPath path, InkColor ink)
    {
        var bounds = path.Bounds();
        if (bounds.Width <= 0 || bounds.Height <= 0) return null;
        var moved = path.Map(p => new(p.X - bounds.X, p.Y - bounds.Y));
        return new(moved.ToSvg(), ink.ToHex(), bounds.Width, bounds.Height);
    }
}

/// <summary>A PNG picture, usually with a transparent background.</summary>
public sealed record RasterArtwork(byte[] Png, double Width, double Height, string? Ink = null) : Artwork(Width, Height)
{
    public override Artwork WithInk(InkColor ink) => this with { Png = PhotoSignature.Recolor(Png, ink), Ink = ink.ToHex() };
    public override InkColor GetInk() => Ink is null ? InkColor.Blue : InkColor.FromHex(Ink);
}

/// <summary>An artwork placed on a page, in points from the top left of the page as it is displayed.</summary>
public sealed record PlacedArtwork(int PageIndex, RectD Bounds, Artwork Artwork);
