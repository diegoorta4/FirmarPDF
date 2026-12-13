using FirmaPdf.Core.Drawing;
using SkiaSharp;

namespace FirmaPdf.Tests;

public class DrawingTests
{
    [Fact]
    public void Path_survives_a_round_trip_through_text()
    {
        var path = new VectorPath();
        path.AddPolyline(4, new PointD(-3.5, 2), new PointD(10, 20.25));

        Assert.Equal(path.ToSvg(), VectorPath.Parse(path.ToSvg()).ToSvg());
    }

    [Fact]
    public void Broken_path_is_rejected() => Assert.Throws<FormatException>(() => VectorPath.Parse("M 1 2 X"));

    [Fact]
    public void Nothing_drawn_gives_no_artwork() => Assert.Null(InkStroke.ToArtwork([], InkColor.Blue));

    [Fact]
    public void A_single_click_draws_a_dot()
    {
        var stroke = new InkStroke(usesPressure: false);
        stroke.Add(new(50, 50, 0.5, 0));

        Assert.NotNull(InkStroke.ToArtwork([stroke], InkColor.Blue));
    }

    [Fact]
    public void Drawn_artwork_starts_at_the_origin_and_keeps_its_ink()
    {
        var art = InkStroke.ToArtwork([HorizontalStroke(false, 0.5)], InkColor.Blue)!;

        var bounds = VectorPath.Parse(art.PathData).Bounds();
        Assert.Equal(0, bounds.X, 2);
        Assert.Equal(0, bounds.Y, 2);
        Assert.InRange(art.Width, 100, 106);
        Assert.Equal(InkColor.Blue.ToHex(), art.Ink);
    }

    [Fact]
    public void Pressing_the_pen_harder_draws_a_thicker_line()
    {
        var soft = InkStroke.ToArtwork([HorizontalStroke(true, 0.1)], InkColor.Blue)!;
        var hard = InkStroke.ToArtwork([HorizontalStroke(true, 0.9)], InkColor.Blue)!;

        Assert.True(hard.Height > soft.Height * 1.5);
    }

    [Fact]
    public void Smoothing_removes_the_shake_but_keeps_the_ends()
    {
        var shaky = Stroke(Enumerable.Range(0, 101).Select(i => (i * 3.0, 40 + 3 * Math.Sin(i * 3 * Math.Tau / 18))));

        var raw = InkStroke.ToArtwork([shaky], InkColor.Blue)!;
        var smooth = InkStroke.ToArtwork([shaky.Smoothed(0.5)], InkColor.Blue)!;

        Assert.True(raw.Height > 8);
        Assert.True(smooth.Height < 5.5, $"{smooth.Height}");
        Assert.Equal(raw.Width, smooth.Width, 3.0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(1)]
    public void Smoothing_keeps_the_size_of_loops(double strength)
    {
        var loop = Stroke(Enumerable.Range(0, 81).Select(i => (100 + 25 * Math.Cos(i * Math.Tau / 80), 100 + 25 * Math.Sin(i * Math.Tau / 80))));

        var raw = InkStroke.ToArtwork([loop], InkColor.Blue)!;
        var smooth = InkStroke.ToArtwork([loop.Smoothed(strength)], InkColor.Blue)!;

        Assert.InRange(smooth.Width / raw.Width, 0.88, 1.05);
        Assert.InRange(smooth.Height / raw.Height, 0.88, 1.05);
    }

    [Fact]
    public void Smoothing_keeps_dots_and_empty_strokes()
    {
        Assert.Null(InkStroke.ToArtwork([new InkStroke(false).Smoothed(1)], InkColor.Blue));
        var dot = Stroke([(50, 50)]);
        Assert.Equal(InkStroke.ToArtwork([dot], InkColor.Blue), InkStroke.ToArtwork([dot.Smoothed(1)], InkColor.Blue));
    }

    [Theory]
    [InlineData(MarkKind.Cross)]
    [InlineData(MarkKind.Check)]
    [InlineData(MarkKind.Dot)]
    [InlineData(MarkKind.Box)]
    [InlineData(MarkKind.Line)]
    public void Every_mark_has_a_size(MarkKind kind)
    {
        var mark = Marks.Create(kind, InkColor.Black);
        Assert.True(mark is { Width: > 0, Height: > 0 });
    }

    [Fact]
    public void Text_becomes_an_outline_and_blank_text_does_not()
    {
        Assert.NotNull(TextOutliner.Create("Firma", SKTypeface.Default, InkColor.Blue));
        Assert.Null(TextOutliner.Create("   ", SKTypeface.Default, InkColor.Blue));
    }

    [Fact]
    public void Photo_keeps_the_ink_in_blue_and_drops_shaded_paper()
    {
        var art = Open(ShadedPhoto(withInk: true)).Extract(InkColor.Blue)!;

        Assert.InRange(art.Width, 195, 225);
        Assert.InRange(art.Height, 8, 24);
        using var result = SKBitmap.Decode(art.Png);
        var middle = result.GetPixel(result.Width / 2, result.Height / 2);
        Assert.True(middle.Alpha > 200);
        Assert.True(middle.Blue > middle.Red + 60);
    }

    [Fact]
    public void Blank_paper_and_files_that_are_not_pictures_give_nothing()
    {
        Assert.Null(Open(ShadedPhoto(withInk: false)).Extract(InkColor.Blue));
        Assert.Null(PhotoSignature.Open([1, 2, 3]));
    }

    [Fact]
    public void Cropping_a_photo_leaves_out_everything_else()
    {
        var photo = Photo(1600, 1200, canvas =>
        {
            using var table = new SKPaint { Color = new SKColor(60, 45, 35) };
            canvas.DrawRect(0, 0, 1600, 300, table);
            using var pen = new SKPaint { Color = new SKColor(20, 20, 40), StrokeWidth = 5 };
            canvas.DrawLine(700, 600, 900, 620, pen);
        });

        var all = Open(photo).Extract(InkColor.Blue)!;
        var cropped = Open(photo).Extract(InkColor.Blue, 0.5, new(0.375, 0.4, 0.25, 0.2))!;

        Assert.True(all.Width > 1000);
        // At the size of the original photo, not of the one made smaller to fit the limit.
        Assert.InRange(cropped.Width, 195, 215);
        Assert.InRange(cropped.Height, 20, 40);
        Assert.Null(Open(photo).Extract(InkColor.Blue, 0.5, new(0, 0.6, 1, 0.4)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void The_crop_matches_what_is_seen_however_the_phone_was_held(byte orientation)
    {
        var photo = Turned(Photo(600, 400, canvas =>
        {
            using var pen = new SKPaint { Color = new SKColor(20, 20, 40), StrokeWidth = 8 };
            canvas.DrawLine(420, 90, 520, 90, pen);
        }, SKEncodedImageFormat.Jpeg), orientation);

        using var seen = SKBitmap.Decode(Open(photo).Preview());
        Assert.Equal(orientation > 4, seen.Height > seen.Width);
        var ink = Enumerable.Range(0, seen.Width * seen.Height)
            .First(i => seen.GetPixel(i % seen.Width, i / seen.Width).Red < 90);
        var quadrant = new RectD(ink % seen.Width * 2 / seen.Width * 0.5, ink / seen.Width * 2 / seen.Height * 0.5, 0.5, 0.5);

        Assert.NotNull(Open(photo).Extract(InkColor.Blue, 0.5, quadrant));
        Assert.Null(Open(photo).Extract(InkColor.Blue, 0.5, quadrant with { X = 0.5 - quadrant.X }));
        Assert.Null(Open(photo).Extract(InkColor.Blue, 0.5, quadrant with { Y = 0.5 - quadrant.Y }));
    }

    [Fact]
    public void A_closed_photo_gives_nothing_to_a_late_calculation()
    {
        var photo = Open(ShadedPhoto(withInk: true));
        photo.Dispose();

        Assert.Null(photo.Extract(InkColor.Blue));
    }

    private static PhotoSignature Open(byte[] image) => PhotoSignature.Open(image)!;

    private static byte[] Photo(int width, int height, Action<SKCanvas> draw, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(235, 233, 228));
        draw(canvas);
        canvas.Flush();
        using var data = bitmap.Encode(format, 95);
        return data.ToArray();
    }

    // Adds the EXIF tag that phones use to say how the picture must be turned.
    private static byte[] Turned(byte[] jpeg, byte orientation) =>
    [
        .. jpeg[..2],
        0xFF, 0xE1, 0, 34, .. "Exif"u8, 0, 0, .. "MM"u8, 0, 42, 0, 0, 0, 8,
        0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, 0, 0, 0, 0,
        .. jpeg[2..],
    ];

    private static InkStroke Stroke(IEnumerable<(double X, double Y)> points)
    {
        var stroke = new InkStroke(usesPressure: false);
        var time = 0;
        foreach (var (x, y) in points) stroke.Add(new(x, y, 0.5, time += 8));
        return stroke;
    }

    private static InkStroke HorizontalStroke(bool pen, double pressure)
    {
        var stroke = new InkStroke(pen);
        for (var i = 0; i <= 20; i++) stroke.Add(new(i * 5, 40, pressure, i * 10));
        return stroke;
    }

    private static byte[] ShadedPhoto(bool withInk)
    {
        using var bitmap = new SKBitmap(400, 200);
        using var canvas = new SKCanvas(bitmap);
        using var shader = SKShader.CreateLinearGradient(
            new(0, 0), new(400, 0), [new SKColor(240, 238, 230), new SKColor(130, 128, 120)], SKShaderTileMode.Clamp);
        using var paper = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, 400, 200, paper);
        if (withInk)
        {
            using var pen = new SKPaint { Color = new SKColor(30, 30, 30), StrokeWidth = 8 };
            canvas.DrawLine(100, 100, 300, 100, pen);
        }
        canvas.Flush();
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
