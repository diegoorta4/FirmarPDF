using System.Globalization;
using System.Text;
using FirmaPdf.Core.Drawing;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace FirmaPdf.Core.Pdf;

/// <summary>Draws the placed artwork into the pages of a PDF.</summary>
public static class PdfStamper
{
    /// <summary>
    /// Whether the PDF carries a certificate signature, which any change to the file invalidates.
    /// </summary>
    public static bool HasDigitalSignature(ReadOnlySpan<byte> pdf) => pdf.IndexOf("/ByteRange"u8) >= 0;

    /// <summary>Returns a copy of <paramref name="pdf"/> with the items drawn on top.</summary>
    /// <exception cref="PdfReaderException">The file is damaged or protected against changes.</exception>
    public static byte[] Stamp(byte[] pdf, IReadOnlyCollection<PlacedArtwork> items)
    {
        using var input = new MemoryStream(pdf, writable: false);
        using var document = PdfReader.Open(input, PdfDocumentOpenMode.Modify);
        var images = new Dictionary<RasterArtwork, PdfImage>(ReferenceEqualityComparer.Instance);

        foreach (var group in items.GroupBy(i => i.PageIndex))
        {
            var page = document.Pages[group.Key];
            var toPage = PageMatrix(page);
            // Undoes whatever transform the page leaves behind, so it can't move or hide the artwork.
            var content = new StringBuilder("\nQ\n");
            foreach (var item in group)
            {
                if (item.Artwork is VectorArtwork vector) DrawVector(content, vector, item.Bounds, toPage);
                else if (item.Artwork is RasterArtwork raster) DrawRaster(content, raster, item.Bounds, toPage, page, document, images);
            }
            page.Contents.PrependContent().CreateStream("q\n"u8.ToArray());
            page.Contents.AppendContent().CreateStream(Encoding.ASCII.GetBytes(content.ToString()));
        }

        using var output = new MemoryStream();
        document.Save(output, closeStream: false);
        return output.ToArray();
    }

    /// <summary>Maps displayed coordinates (top left, Y down) to the page's own (Y up, before rotation).</summary>
    private static Func<PointD, PointD> PageMatrix(PdfPage page)
    {
        var box = Box(page.MediaBox);
        if (page.Elements.ContainsKey("/CropBox"))
        {
            var crop = Box(page.CropBox);
            var left = Math.Max(box.Left, crop.Left);
            var bottom = Math.Max(box.Bottom, crop.Bottom);
            var right = Math.Min(box.Right, crop.Right);
            var top = Math.Min(box.Top, crop.Top);
            if (right > left && top > bottom) box = (left, bottom, right, top);
        }
        return (((page.Rotate % 360) + 360) % 360) switch
        {
            90 => p => new(box.Left + p.Y, box.Bottom + p.X),
            180 => p => new(box.Right - p.X, box.Bottom + p.Y),
            270 => p => new(box.Right - p.Y, box.Top - p.X),
            _ => p => new(box.Left + p.X, box.Top - p.Y),
        };
    }

    private static (double Left, double Bottom, double Right, double Top) Box(PdfRectangle r) =>
        (Math.Min(r.X1, r.X2), Math.Min(r.Y1, r.Y2), Math.Max(r.X1, r.X2), Math.Max(r.Y1, r.Y2));

    private static void DrawVector(StringBuilder content, VectorArtwork art, RectD bounds, Func<PointD, PointD> toPage)
    {
        double scaleX = bounds.Width / art.Width, scaleY = bounds.Height / art.Height;
        var path = VectorPath.Parse(art.PathData)
            .Map(p => toPage(new(bounds.X + p.X * scaleX, bounds.Y + p.Y * scaleY)));
        var ink = InkColor.FromHex(art.Ink);

        content.Append("q\n").Append(CultureInfo.InvariantCulture,
            $"{ink.R / 255.0:0.####} {ink.G / 255.0:0.####} {ink.B / 255.0:0.####} rg\n");
        foreach (var c in path.Commands)
        {
            switch (c.Verb)
            {
                case PathVerb.Move: Write(content, c.End).Append("m\n"); break;
                case PathVerb.Line: Write(content, c.End).Append("l\n"); break;
                case PathVerb.Cubic:
                    Write(Write(Write(content, c.Control1), c.Control2), c.End).Append("c\n");
                    break;
                case PathVerb.Close: content.Append("h\n"); break;
            }
        }
        content.Append("f\nQ\n");
    }

    private static void DrawRaster(
        StringBuilder content, RasterArtwork art, RectD bounds, Func<PointD, PointD> toPage,
        PdfPage page, PdfDocument document, Dictionary<RasterArtwork, PdfImage> images)
    {
        if (!images.TryGetValue(art, out var image))
        {
            image = new PdfImage(document, XImage.FromStream(new MemoryStream(art.Png)));
            document.Internals.AddObject(image);
            images[art] = image;
        }

        var resources = page.Resources;
        var xObjects = resources.Elements.GetDictionary("/XObject");
        if (xObjects is null)
        {
            xObjects = new PdfDictionary(document);
            resources.Elements["/XObject"] = xObjects;
        }
        var name = $"/FirmaPdf{Guid.NewGuid():N}";
        xObjects.Elements[name] = image.Reference!;

        // The unit square of a PDF image has its origin at the bottom left of the picture.
        var origin = toPage(new(bounds.X, bounds.Bottom));
        var right = toPage(new(bounds.Right, bounds.Bottom));
        var up = toPage(new(bounds.X, bounds.Y));
        content.Append("q\n");
        Write(content, new(right.X - origin.X, right.Y - origin.Y));
        Write(content, new(up.X - origin.X, up.Y - origin.Y));
        Write(content, origin).Append("cm\n").Append(name).Append(" Do\nQ\n");
    }

    private static StringBuilder Write(StringBuilder content, PointD p) =>
        content.Append(CultureInfo.InvariantCulture, $"{p.X:0.####} {p.Y:0.####} ");
}
