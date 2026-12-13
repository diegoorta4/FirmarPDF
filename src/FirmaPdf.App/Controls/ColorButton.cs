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
        ("Blanco", "#FFFFFF", [-0.05, -0.15, -0.25, -0.35, -0.5]),
        ("Negro", "#000000", [0.5, 0.35, 0.25, 0.15, 0.05]),
        ("Gris claro", "#E7E6E6", [-0.1, -0.25, -0.5, -0.75, -0.9]),
        ("Gris azulado", "#44546A", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Azul", "#4472C4", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Naranja", "#ED7D31", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Gris", "#A5A5A5", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Oro", "#FFC000", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Azul claro", "#5B9BD5", [0.8, 0.6, 0.4, -0.25, -0.5]),
        ("Verde", "#70AD47", [0.8, 0.6, 0.4, -0.25, -0.5]),
    ];

    private static readonly (string Name, string Hex)[] Standard =
    [
        ("Rojo oscuro", "#C00000"), ("Rojo", "#FF0000"), ("Naranja", "#FFC000"), ("Amarillo", "#FFFF00"),
        ("Verde claro", "#92D050"), ("Verde", "#00B050"), ("Azul claro", "#00B0F0"), ("Azul", "#0070C0"),
        ("Azul oscuro", "#002060"), ("Púrpura", "#7030A0"),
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
        ToolTip.SetTip(this, "Color");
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
                var label = $"{name}, {Math.Abs(tints[row]) * 100:0} % más {(tints[row] > 0 ? "claro" : "oscuro")}";
                theme.Children.Add(Swatch(label, Tint(InkColor.FromHex(hex), tints[row])));
            }
        }

        var standard = new UniformGrid { Columns = Standard.Length };
        foreach (var (name, hex) in Standard) standard.Children.Add(Swatch(name, InkColor.FromHex(hex)));

        var ink = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { Swatch("Azul tinta", InkColor.Blue), Swatch("Negro tinta", InkColor.Black) },
        };

        var more = new Button { Content = "Más colores…", HorizontalAlignment = HorizontalAlignment.Stretch };
        more.Click += (_, _) => _custom.IsVisible = !_custom.IsVisible;

        return new StackPanel
        {
            Spacing = 6,
            Children = { Title("Tinta"), ink, Title("Colores del tema"), theme, Title("Colores estándar"), standard, more, _custom },
        };
    }

    private static TextBlock Title(string text) => new() { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold };

    private Border Swatch(string name, InkColor ink)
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
        ToolTip.SetTip(swatch, name);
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
