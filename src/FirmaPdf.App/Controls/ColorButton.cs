using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FirmaPdf.Core.Drawing;

namespace FirmaPdf.App.Controls;

/// <summary>Shows the current colour and opens a palette laid out like Word's.</summary>
public sealed class ColorButton : Button
{
    // Office theme colours, and how much each row below mixes in white (+) or black (-).
    private static readonly (string Name, string Hex, double[] Tints)[] ThemeColors =
    [
        ("White", "#FFFFFF", [-0.05, -0.15, -0.25, -0.35, -0.5]),
        ("Black", "#000000", [0.5, 0.35, 0.25, 0.15, 0.05]),
        ("LightGray", "#E7E6E6", [-0.1, -0.25, -0.5, -0.75, -0.9]),
        ("SlateGray", "#44546A", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Blue", "#4472C4", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Orange", "#ED7D31", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Gray", "#A5A5A5", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Gold", "#FFC000", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("LightBlue", "#5B9BD5", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Green", "#70AD47", [0.8, 0.6, 0.4, -0.25, -0.5]),
    ];

    private static readonly (string Name, string Hex)[] Standard =
    [
        ("DarkRed", "#C00000"), ("Red", "#FF0000"), ("Orange", "#FFC000"), ("Yellow", "#FFFF00"),
        ("LightGreen", "#92D050"), ("Green", "#00B050"), ("LightBlue", "#00B0F0"), ("Blue", "#0070C0"),
        ("DarkBlue", "#002060"), ("Purple", "#7030A0"),
    ];

    private readonly Border _sample = new()
    {
        Width = 20,
        Height = 20,
        CornerRadius = new CornerRadius(3),
        BorderBrush = Brushes.Gray,
        BorderThickness = new Thickness(1),
    };

    private readonly ColorView _custom = new()
    {
        IsVisible = false,
        IsAlphaEnabled = false,
        IsAlphaVisible = false,
        IsColorPaletteVisible = false,
        Width = 268,
        Height = 300,
    };

    private bool _updating;

    public ColorButton()
    {
        Padding = new Thickness(7, 6);
        Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { _sample, new TextBlock { Text = "▾", FontSize = 11, VerticalAlignment = VerticalAlignment.Center } },
        };
        Localizer.Bind(this, ToolTip.TipProperty, "Color");
        Flyout = new Flyout { Content = BuildPalette(), Placement = PlacementMode.BottomEdgeAlignedLeft };
        _custom.ColorChanged += (_, e) =>
        {
            if (!_updating) Choose(new InkColor(e.NewColor.R, e.NewColor.G, e.NewColor.B));
        };
        Ink = InkColor.Blue;
    }

    /// <summary>Raised when the person picks a colour, not when the code sets <see cref="Ink"/>.</summary>
    public event Action<InkColor>? InkPicked;

    public InkColor Ink
    {
        get;
        set
        {
            field = value;
            var color = Color.FromRgb(value.R, value.G, value.B);
            _sample.Background = new SolidColorBrush(color);
            _updating = true;
            if (_custom.Color != color) _custom.Color = color;
            _updating = false;
        }
    }

    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>Mixes a colour with white (above 0) or black (below 0).</summary>
    internal static InkColor Tint(InkColor ink, double amount)
    {
        return new(Mix(ink.R), Mix(ink.G), Mix(ink.B));

        byte Mix(byte channel) => (byte)Math.Round(amount >= 0
            ? channel + (255 - channel) * amount
            : channel * (1 + amount));
    }

    private void Choose(InkColor ink)
    {
        if (ink == Ink) return;
        Ink = ink;
        InkPicked?.Invoke(ink);
    }

    private StackPanel BuildPalette()
    {
        var theme = new UniformGrid { Columns = ThemeColors.Length };
        foreach (var (name, hex, _) in ThemeColors) theme.Children.Add(Swatch(name, InkColor.FromHex(hex)));
        for (var row = 0; row < 5; row++)
        {
            foreach (var (name, hex, tints) in ThemeColors)
            {
                var percent = (int)Math.Round(Math.Abs(tints[row]) * 100);
                theme.Children.Add(Swatch(
                    tints[row] > 0 ? "LighterTint" : "DarkerTint", Tint(InkColor.FromHex(hex), tints[row]), new Term(name), percent));
            }
        }

        var standard = new UniformGrid { Columns = Standard.Length };
        foreach (var (name, hex) in Standard) standard.Children.Add(Swatch(name, InkColor.FromHex(hex)));

        var ink = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { Swatch("InkBlue", InkColor.Blue), Swatch("InkBlack", InkColor.Black) },
        };

        var more = new Button { HorizontalAlignment = HorizontalAlignment.Stretch };
        Localizer.Bind(more, ContentProperty, "MoreColors");
        more.Click += (_, _) => _custom.IsVisible = !_custom.IsVisible;

        return new StackPanel
        {
            Spacing = 6,
            Children = { Title("InkTitle"), ink, Title("ThemeColors"), theme, Title("StandardColors"), standard, more, _custom },
        };
    }

    private static TextBlock Title(string key)
    {
        var title = new TextBlock { FontSize = 12, FontWeight = FontWeight.SemiBold };
        Localizer.Bind(title, TextBlock.TextProperty, key);
        return title;
    }

    private Border Swatch(string key, InkColor ink, params object[] args)
    {
        var swatch = new Border
        {
            Width = 22,
            Height = 22,
            Margin = new Thickness(2),
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.FromRgb(ink.R, ink.G, ink.B)),
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = ink,
        };
        Localizer.Bind(swatch, ToolTip.TipProperty, key, args);
        swatch.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            // Before closing, because closing is what saves the new colour.
            Choose(ink);
            Flyout?.Hide();
        };
        return swatch;
    }
}
