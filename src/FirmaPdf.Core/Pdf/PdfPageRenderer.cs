using System.Runtime.InteropServices;
using FirmaPdf.Core.Drawing;
using PDFtoImage;
using SkiaSharp;

// PDFium runs on every platform this app targets (Windows, and Android 12 or later).
#pragma warning disable CA1416

namespace FirmaPdf.Core.Pdf;

/// <summary>A rendered page as premultiplied BGRA pixels.</summary>
public sealed record RenderedPage(byte[] Pixels, int Width, int Height, int Stride);

/// <summary>Draws PDF pages with PDFium.</summary>
public static class PdfPageRenderer
{
    /// <summary>Page sizes in points, as displayed (rotation already applied).</summary>
    public static IReadOnlyList<SizeD> GetPageSizes(byte[] pdf) =>
        [.. Conversion.GetPageSizes(pdf).Select(s => new SizeD(s.Width, s.Height))];

    /// <summary>Renders one page, as wide as asked and as high as its proportions need.</summary>
    public static RenderedPage Render(byte[] pdf, int pageIndex, int pixelWidth)
    {
        var options = new RenderOptions(Width: pixelWidth, WithAspectRatio: true, WithAnnotations: true, WithFormFill: true);
        using var page = Conversion.ToImage(pdf, new Index(pageIndex), options: options);
        using var bgra = new SKBitmap(new SKImageInfo(page.Width, page.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bgra))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawBitmap(page, 0, 0);
        }
        var pixels = new byte[bgra.RowBytes * bgra.Height];
        Marshal.Copy(bgra.GetPixels(), pixels, 0, pixels.Length);
        return new(pixels, bgra.Width, bgra.Height, bgra.RowBytes);
    }
}
