using SkiaSharp;

namespace FirmaPdf.Core.Drawing;

/// <summary>Takes the ink of a signature out of a photo or scan and leaves the paper transparent.</summary>
public static class PhotoSignature
{
    private const int MaxSide = 1400;

    /// <summary>
    /// Extracts the signature and crops it. Each pixel is compared with the paper around it, so
    /// shadows and uneven light don't end up as ink.
    /// </summary>
    /// <param name="image">A picture file (PNG, JPG, WEBP, BMP…).</param>
    /// <param name="ink">Colour given to the signature.</param>
    /// <param name="sensitivity">From 0 (only dark ink) to 1 (faint ink too).</param>
    /// <returns>The signature, or null if the file isn't a picture or no ink was found.</returns>
    public static RasterArtwork? Extract(byte[] image, InkColor ink, double sensitivity = 0.5)
    {
        using var bitmap = Load(image);
        if (bitmap is null) return null;
        int w = bitmap.Width, h = bitmap.Height;
        var pixels = bitmap.Pixels;

        // A picture that already has a transparent background needs no separation.
        var alpha = pixels.Count(p => p.Alpha < 128) > pixels.Length / 20
            ? Array.ConvertAll(pixels, p => p.Alpha)
            : SeparateInk(pixels, w, h, sensitivity);

        if (FindInk(alpha, w, h) is not { } crop) return null;

        using var result = new SKBitmap(new SKImageInfo(crop.Width, crop.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        var output = new SKColor[crop.Width * crop.Height];
        for (var y = 0; y < crop.Height; y++)
        for (var x = 0; x < crop.Width; x++)
            output[y * crop.Width + x] = new SKColor(ink.R, ink.G, ink.B, alpha[(y + crop.Top) * w + x + crop.Left]);
        result.Pixels = output;

        using var png = result.Encode(SKEncodedImageFormat.Png, 100);
        return new(png.ToArray(), crop.Width, crop.Height, ink.ToHex());
    }

    /// <summary>Paints every pixel of a PNG with one colour and keeps its transparency.</summary>
    public static byte[] Recolor(byte[] png, InkColor ink)
    {
        using var source = SKBitmap.Decode(png, new SKImageInfo(0, 0, SKColorType.Rgba8888, SKAlphaType.Unpremul) with
        {
            Width = SKBitmap.DecodeBounds(png).Width,
            Height = SKBitmap.DecodeBounds(png).Height,
        });
        source.Pixels = Array.ConvertAll(source.Pixels, p => new SKColor(ink.R, ink.G, ink.B, p.Alpha));
        using var result = source.Encode(SKEncodedImageFormat.Png, 100);
        return result.ToArray();
    }

    private static byte[] SeparateInk(SKColor[] pixels, int w, int h, double sensitivity)
    {
        var gray = Array.ConvertAll(pixels, p => 0.299 * p.Red + 0.587 * p.Green + 0.114 * p.Blue);

        // Summed-area table: gives the average of any rectangle in constant time.
        var integral = new double[(w + 1) * (h + 1)];
        for (var y = 0; y < h; y++)
        {
            double row = 0;
            for (var x = 0; x < w; x++)
            {
                row += gray[y * w + x];
                integral[(y + 1) * (w + 1) + x + 1] = integral[y * (w + 1) + x + 1] + row;
            }
        }

        const double softness = 0.14;
        var radius = Math.Max(8, Math.Max(w, h) / 12);
        var low = 0.34 - 0.28 * Math.Clamp(sensitivity, 0, 1);
        var alpha = new byte[w * h];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            int x0 = Math.Max(0, x - radius), x1 = Math.Min(w, x + radius + 1);
            int y0 = Math.Max(0, y - radius), y1 = Math.Min(h, y + radius + 1);
            var sum = integral[y1 * (w + 1) + x1] - integral[y0 * (w + 1) + x1]
                - integral[y1 * (w + 1) + x0] + integral[y0 * (w + 1) + x0];
            var paper = sum / ((x1 - x0) * (y1 - y0));
            var t = Math.Clamp(((paper - gray[y * w + x]) / Math.Max(1, paper) - low) / softness, 0, 1);
            alpha[y * w + x] = (byte)Math.Round(255 * t * t * (3 - 2 * t));
        }
        return alpha;
    }

    // Rows and columns with a single dark pixel are dust, not ink.
    private static SKRectI? FindInk(byte[] alpha, int w, int h)
    {
        var rows = new int[h];
        var columns = new int[w];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            if (alpha[y * w + x] < 64) continue;
            rows[y]++;
            columns[x]++;
        }
        int left = Array.FindIndex(columns, n => n > 1), right = Array.FindLastIndex(columns, n => n > 1);
        int top = Array.FindIndex(rows, n => n > 1), bottom = Array.FindLastIndex(rows, n => n > 1);
        if (left < 0 || top < 0) return null;
        return new SKRectI(Math.Max(0, left - 2), Math.Max(0, top - 2), Math.Min(w, right + 3), Math.Min(h, bottom + 3));
    }

    private static SKBitmap? Load(byte[] image)
    {
        using var data = SKData.CreateCopy(image);
        using var codec = SKCodec.Create(data);
        if (codec is null) return null;
        using var decoded = SKBitmap.Decode(
            codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        if (decoded is null) return null;

        var scale = Math.Min(1, (double)MaxSide / Math.Max(decoded.Width, decoded.Height));
        int w = Math.Max(1, (int)(decoded.Width * scale)), h = Math.Max(1, (int)(decoded.Height * scale));
        using var resized = decoded.Resize(
            new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return resized is null ? null : Upright(resized, codec.EncodedOrigin);
    }

    // Phones save the sensor picture and a tag that says how to turn it.
    private static SKBitmap Upright(SKBitmap source, SKEncodedOrigin origin)
    {
        int w = source.Width, h = source.Height;
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int outW = swap ? h : w, outH = swap ? w : h;
        var from = source.Pixels;
        var to = new SKColor[from.Length];
        for (var y = 0; y < outH; y++)
        for (var x = 0; x < outW; x++)
        {
            var (sx, sy) = origin switch
            {
                SKEncodedOrigin.TopRight => (w - 1 - x, y),
                SKEncodedOrigin.BottomRight => (w - 1 - x, h - 1 - y),
                SKEncodedOrigin.BottomLeft => (x, h - 1 - y),
                SKEncodedOrigin.LeftTop => (y, x),
                SKEncodedOrigin.RightTop => (y, h - 1 - x),
                SKEncodedOrigin.RightBottom => (w - 1 - y, h - 1 - x),
                SKEncodedOrigin.LeftBottom => (w - 1 - y, x),
                _ => (x, y),
            };
            to[y * outW + x] = from[sy * w + sx];
        }
        return new SKBitmap(new SKImageInfo(outW, outH, SKColorType.Rgba8888, SKAlphaType.Unpremul)) { Pixels = to };
    }
}
