using FirmaPdf.Core.Drawing;

namespace FirmaPdf.Core.Pdf;

/// <summary>Stacks the pages in one centred column, in points.</summary>
public sealed class PageLayout
{
    private readonly RectD[] _pages;

    public PageLayout(IReadOnlyList<SizeD> sizes, double gap)
    {
        var widest = sizes.Count == 0 ? 0 : sizes.Max(s => s.Width);
        _pages = new RectD[sizes.Count];
        var y = gap;
        for (var i = 0; i < sizes.Count; i++)
        {
            _pages[i] = new(gap + (widest - sizes[i].Width) / 2, y, sizes[i].Width, sizes[i].Height);
            y += sizes[i].Height + gap;
        }
        Size = new(widest + 2 * gap, y);
    }

    /// <summary>Size of the whole column, gaps included.</summary>
    public SizeD Size { get; }

    public IReadOnlyList<RectD> Pages => _pages;

    /// <summary>
    /// Finds the page nearest to the centre of <paramref name="bounds"/> and moves the rectangle
    /// fully inside it, so nothing is ever cut by a page edge.
    /// </summary>
    /// <returns>The page and the rectangle measured from its top left corner.</returns>
    public (int PageIndex, RectD Bounds) Snap(RectD bounds)
    {
        if (_pages.Length == 0) throw new InvalidOperationException("The document has no pages.");
        var center = bounds.Center.Y;
        var index = 0;
        var best = double.MaxValue;
        for (var i = 0; i < _pages.Length; i++)
        {
            var distance = Math.Max(0, Math.Max(_pages[i].Y - center, center - _pages[i].Bottom));
            if (distance >= best) continue;
            (index, best) = (i, distance);
        }

        var page = _pages[index];
        var scale = Math.Min(1, Math.Min(page.Width / bounds.Width, page.Height / bounds.Height));
        double w = bounds.Width * scale, h = bounds.Height * scale;
        return (index, new(
            Math.Clamp(bounds.X - page.X, 0, Math.Max(0, page.Width - w)),
            Math.Clamp(bounds.Y - page.Y, 0, Math.Max(0, page.Height - h)),
            w, h));
    }
}
