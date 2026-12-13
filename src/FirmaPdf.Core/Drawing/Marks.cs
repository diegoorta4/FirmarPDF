namespace FirmaPdf.Core.Drawing;

public enum MarkKind { Cross, Check, Dot, Box, Line }

/// <summary>The simple marks used to fill in forms.</summary>
public static class Marks
{
    public static VectorArtwork Create(MarkKind kind, InkColor ink)
    {
        var path = new VectorPath();
        switch (kind)
        {
            case MarkKind.Cross:
                path.AddPolyline(10, new PointD(0, 0), new PointD(80, 80));
                path.AddPolyline(10, new PointD(80, 0), new PointD(0, 80));
                break;
            case MarkKind.Check:
                path.AddPolyline(11, new PointD(0, 45), new PointD(30, 75), new PointD(90, 0));
                break;
            case MarkKind.Dot:
                path.AddCircle(new(50, 50), 50);
                break;
            case MarkKind.Box:
                path.AddPolyline(6, new PointD(0, 0), new PointD(130, 0), new PointD(130, 80), new PointD(0, 80), new PointD(0, 0));
                break;
            case MarkKind.Line:
                path.AddPolyline(4, new PointD(0, 0), new PointD(240, 0));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
        return VectorArtwork.FromPath(path, ink)!;
    }
}
