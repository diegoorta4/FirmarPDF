using FirmaPdf.Core.Drawing;
using FirmaPdf.Core.Pdf;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;

namespace FirmaPdf.Tests;

public class PdfTests
{
    private static readonly RectD Target = new(60, 40, 50, 30);

    [Theory]
    [InlineData(0, false)]
    [InlineData(90, false)]
    [InlineData(180, false)]
    [InlineData(270, false)]
    [InlineData(0, true)]
    [InlineData(90, true)]
    [InlineData(180, true)]
    [InlineData(270, true)]
    public void Artwork_lands_where_it_was_placed(int rotation, bool cropped)
    {
        var source = CreatePdf(rotation, cropped);
        var size = PdfPageRenderer.GetPageSizes(source)[0];

        var stamped = PdfStamper.Stamp(source, [new(0, Target, SolidBlue())]);

        Assert.Equal(size, PdfPageRenderer.GetPageSizes(stamped)[0]);
        var page = PdfPageRenderer.Render(stamped, 0, (int)size.Width);
        Assert.True(IsBlue(page, Target.X + 3, Target.Y + 3));
        Assert.True(IsBlue(page, Target.Right - 3, Target.Bottom - 3));
        Assert.False(IsBlue(page, Target.X - 3, Target.Y - 3));
        Assert.False(IsBlue(page, Target.Right + 3, Target.Bottom + 3));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Pictures_stay_upright_and_transparent(int rotation)
    {
        // Blue on the top half, transparent on the bottom half.
        using var bitmap = new SKBitmap(new SKImageInfo(50, 30, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        bitmap.Pixels = [.. Enumerable.Range(0, 50 * 30).Select(i => i / 50 < 15 ? new SKColor(0, 0, 255) : SKColors.Transparent)];
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);

        var stamped = PdfStamper.Stamp(
            CreatePdf(rotation, cropped: false), [new(0, Target, new RasterArtwork(png.ToArray(), 50, 30))]);

        var page = PdfPageRenderer.Render(stamped, 0, (int)PdfPageRenderer.GetPageSizes(stamped)[0].Width);
        Assert.True(IsBlue(page, Target.Center.X, Target.Y + 6));
        Assert.True(IsYellow(page, Target.Center.X, Target.Bottom - 6));
    }

    [Fact]
    public void Only_the_chosen_page_changes()
    {
        var stamped = PdfStamper.Stamp(CreatePdf(0, false, pages: 2), [new(1, Target, SolidBlue())]);

        Assert.False(IsBlue(PdfPageRenderer.Render(stamped, 0, 400), Target.Center.X, Target.Center.Y));
        Assert.True(IsBlue(PdfPageRenderer.Render(stamped, 1, 400), Target.Center.X, Target.Center.Y));
    }

    [Fact]
    public void Certificate_signatures_are_detected()
    {
        Assert.False(PdfStamper.HasDigitalSignature(CreatePdf(0, false)));
        Assert.True(PdfStamper.HasDigitalSignature("<< /Type /Sig /ByteRange [0 1 2 3] >>"u8));
    }

    [Fact]
    public void Snap_picks_the_nearest_page_and_stays_inside_it()
    {
        var layout = new PageLayout([new(400, 300), new(200, 300)], gap: 10);

        Assert.Equal((0, new RectD(0, 0, 50, 20)), layout.Snap(new(-40, -40, 50, 20)));
        Assert.Equal((1, new RectD(150, 280, 50, 20)), layout.Snap(new(900, 900, 50, 20)));
    }

    private static VectorArtwork SolidBlue() => new("M0 0 L50 0 L50 30 L0 30 Z", "#0000FF", 50, 30);

    private static byte[] CreatePdf(int rotation, bool cropped, int pages = 1)
    {
        using var document = new PdfDocument();
        for (var i = 0; i < pages; i++)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(400);
            page.Height = XUnit.FromPoint(500);
            using (var graphics = XGraphics.FromPdfPage(page))
                graphics.DrawRectangle(XBrushes.Yellow, 0, 0, 400, 500);
            if (cropped) page.CropBox = new PdfRectangle(new XPoint(30, 50), new XPoint(330, 450));
            page.Rotate = rotation;
        }
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }

    private static bool IsBlue(RenderedPage page, double x, double y)
    {
        var (b, g, r) = Pixel(page, x, y);
        return b > 200 && g < 60 && r < 60;
    }

    private static bool IsYellow(RenderedPage page, double x, double y)
    {
        var (b, g, r) = Pixel(page, x, y);
        return b < 60 && g > 200 && r > 200;
    }

    private static (byte B, byte G, byte R) Pixel(RenderedPage page, double x, double y)
    {
        var i = (int)y * page.Stride + (int)x * 4;
        return (page.Pixels[i], page.Pixels[i + 1], page.Pixels[i + 2]);
    }
}
