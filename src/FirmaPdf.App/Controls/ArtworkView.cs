using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using FirmaPdf.Core.Drawing;

namespace FirmaPdf.App.Controls;

/// <summary>Shows an artwork as large as fits, centred and without distortion.</summary>
public sealed class ArtworkView : Control
{
    private Artwork? _artwork;
    private Geometry? _geometry;
    private Bitmap? _bitmap;

    /// <summary>Replaces the ink of vector artwork on screen only, e.g. for toolbar icons.</summary>
    public IBrush? BrushOverride { get; init; }

    public Artwork? Artwork
    {
        get => _artwork;
        set
        {
            _artwork = value;
            _bitmap?.Dispose();
            _bitmap = value is RasterArtwork raster ? new Bitmap(new MemoryStream(raster.Png)) : null;
            _geometry = value is VectorArtwork vector ? ToGeometry(VectorPath.Parse(vector.PathData)) : null;
            InvalidateVisual();
        }
    }

    public static Geometry ToGeometry(VectorPath path)
    {
        var geometry = new StreamGeometry();
        using var context = geometry.Open();
        context.SetFillRule(FillRule.NonZero);
        var open = false;
        foreach (var c in path.Commands)
        {
            switch (c.Verb)
            {
                case PathVerb.Move:
                    if (open) context.EndFigure(true);
                    context.BeginFigure(P(c.End), true);
                    open = true;
                    break;
                case PathVerb.Line: context.LineTo(P(c.End)); break;
                case PathVerb.Cubic: context.CubicBezierTo(P(c.Control1), P(c.Control2), P(c.End)); break;
                case PathVerb.Close:
                    if (open) context.EndFigure(true);
                    open = false;
                    break;
            }
        }
        if (open) context.EndFigure(true);
        return geometry;

        static Point P(PointD p) => new(p.X, p.Y);
    }

    public override void Render(DrawingContext context)
    {
        if (_artwork is null || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var scale = Math.Min(Bounds.Width / _artwork.Width, Bounds.Height / _artwork.Height);
        double w = _artwork.Width * scale, h = _artwork.Height * scale;
        double x = (Bounds.Width - w) / 2, y = (Bounds.Height - h) / 2;

        if (_bitmap is not null)
        {
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                context.DrawImage(_bitmap, new Rect(x, y, w, h));
        }
        else if (_geometry is not null && _artwork is VectorArtwork vector)
        {
            var brush = BrushOverride ?? new SolidColorBrush(Color.Parse(vector.Ink));
            using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
                context.DrawGeometry(brush, null, _geometry);
        }
    }
}
