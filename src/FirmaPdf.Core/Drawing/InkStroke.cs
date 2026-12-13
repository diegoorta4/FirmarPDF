namespace FirmaPdf.Core.Drawing;

/// <summary>One pointer reading. <paramref name="Pressure"/> goes from 0 to 1.</summary>
public readonly record struct InkSample(double X, double Y, double Pressure, double TimeMs);

/// <summary>
/// A freehand stroke. A pen sets the width with its pressure; a mouse has none, so faster
/// movements draw thinner lines, as a real pen would.
/// </summary>
public sealed class InkStroke(bool usesPressure)
{
    private const double MinWidth = 1.6;
    private const double MaxWidth = 4.6;
    private const double MinDistance = 1.5;
    private const double SpeedInfluence = 0.9;
    private const double WidthInertia = 0.7;

    private readonly List<(PointD Point, double Radius)> _points = [];
    private double _lastTime;

    /// <summary>Adds a reading. Readings too close to the last one are ignored.</summary>
    public void Add(InkSample sample)
    {
        var point = new PointD(sample.X, sample.Y);
        if (_points.Count == 0)
        {
            var first = usesPressure ? PressureWidth(sample.Pressure) : (MinWidth + MaxWidth) / 2;
            _points.Add((point, first / 2));
            _lastTime = sample.TimeMs;
            return;
        }

        var (last, lastRadius) = _points[^1];
        var distance = Distance(last, point);
        if (distance < MinDistance) return;

        var elapsed = Math.Max(1, sample.TimeMs - _lastTime);
        var target = usesPressure
            ? PressureWidth(sample.Pressure)
            : Math.Max(MinWidth, MaxWidth / (1 + distance / elapsed * SpeedInfluence));
        var width = lastRadius * 2 * WidthInertia + target * (1 - WidthInertia);
        _points.Add((point, width / 2));
        _lastTime = sample.TimeMs;
    }

    /// <summary>Appends the smoothed outline of the stroke to <paramref name="path"/>.</summary>
    public void AppendTo(VectorPath path)
    {
        if (_points.Count == 0) return;
        var (previous, previousRadius) = _points[0];
        path.AddCircle(previous, previousRadius);

        for (var i = 0; i < _points.Count - 1; i++)
        {
            var p0 = _points[Math.Max(0, i - 1)].Point;
            var (p1, r1) = _points[i];
            var (p2, r2) = _points[i + 1];
            var p3 = _points[Math.Min(_points.Count - 1, i + 2)].Point;
            var steps = Math.Clamp((int)Math.Ceiling(Distance(p1, p2) / 4), 1, 16);
            for (var s = 1; s <= steps; s++)
            {
                var t = (double)s / steps;
                var point = new PointD(CatmullRom(p0.X, p1.X, p2.X, p3.X, t), CatmullRom(p0.Y, p1.Y, p2.Y, p3.Y, t));
                var radius = r1 + (r2 - r1) * t;
                path.AddSegment(previous, previousRadius, point, radius);
                path.AddCircle(point, radius);
                (previous, previousRadius) = (point, radius);
            }
        }
    }

    /// <summary>Joins strokes into one artwork. Returns null when there is nothing drawn.</summary>
    public static VectorArtwork? ToArtwork(IEnumerable<InkStroke> strokes, InkColor ink)
    {
        var path = new VectorPath();
        foreach (var stroke in strokes) stroke.AppendTo(path);
        return VectorArtwork.FromPath(path, ink);
    }

    private static double Distance(PointD a, PointD b) =>
        Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    private static double PressureWidth(double pressure) =>
        MinWidth + (MaxWidth - MinWidth) * Math.Clamp(pressure, 0, 1);

    private static double CatmullRom(double a, double b, double c, double d, double t) =>
        0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
}
