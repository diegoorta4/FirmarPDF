using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FirmaPdf.App;
using FirmaPdf.App.Controls;
using FirmaPdf.Core.Drawing;
using FirmaPdf.Core.Pdf;
using FirmaPdf.Core.Storage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;

[assembly: AvaloniaTestApplication(typeof(FirmaPdf.Tests.TestApp))]

namespace FirmaPdf.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<FirmaPdf.App.App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Drives the real interface with a simulated mouse.</summary>
public sealed class InterfaceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "FirmaPdfTests", Guid.NewGuid().ToString("N"));

    public InterfaceTests() => new SettingsStore(_folder).Save(new("es"));

    [AvaloniaFact]
    public async Task Draw_place_drag_to_next_page_and_export()
    {
        var (window, view) = await OpenAsync();

        await DrawSignatureAsync(window, view);
        Assert.NotNull(new SignatureStore(_folder).Load().Signature);
        Assert.True(view.Document.IsPlacing);

        var start = view.Scroller.TranslatePoint(new Point(400, 300), window)!.Value;
        Click(window, start);
        var placed = Assert.Single(view.Document.GetPlacedItems());
        Assert.Equal(0, placed.PageIndex);
        Assert.True(view.HasUnsavedChanges);
        Capture(window, "3-colocada");

        // Holding the item at the bottom edge scrolls until the second page arrives.
        var edge = view.Scroller.TranslatePoint(new Point(380, view.Scroller.Viewport.Height - 4), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(edge);
        for (var i = 0; i < 400 && view.Scroller.Offset.Y < view.Scroller.Extent.Height - view.Scroller.Viewport.Height - 1; i++)
            await PumpAsync(5);
        window.MouseUp(edge, MouseButton.Left);
        await PumpAsync(400);
        placed = Assert.Single(view.Document.GetPlacedItems());
        Assert.Equal(1, placed.PageIndex);
        Capture(window, "4-segunda-pagina");

        var signed = PdfStamper.Stamp(SamplePdf(), view.Document.GetPlacedItems());
        var page = PdfPageRenderer.Render(signed, 1, 595);
        Assert.True(CountBlue(page, placed.Bounds) > 100);
        if (Screenshots is { } folder) File.WriteAllBytes(Path.Combine(folder, "firmado.pdf"), signed);

        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Assert.Empty(view.Document.GetPlacedItems());
        Assert.False(view.HasUnsavedChanges);
    }

    [AvaloniaFact]
    public async Task Marks_repeat_until_escape_and_resizing_keeps_proportions()
    {
        var (window, view) = await OpenAsync();
        Click(window, Center(view.Tools.Children[3], window));
        var first = view.Scroller.TranslatePoint(new Point(250, 200), window)!.Value;
        Click(window, first);
        Click(window, first + new Point(120, 0));
        Assert.Equal(2, view.Document.GetPlacedItems().Count);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(view.Document.IsPlacing);
        Click(window, first);
        await PumpAsync(50);
        var item = view.Document.Children.OfType<PlacedItemView>().Single(i => i.IsSelected);
        var before = item.Area;
        var handle = Center(item.ResizeHandle, window);
        window.MouseDown(handle, MouseButton.Left);
        window.MouseMove(handle + new Point(60, 60));
        window.MouseUp(handle + new Point(60, 60), MouseButton.Left);

        Assert.True(item.Area.Width > before.Width * 2);
        Assert.Equal(before.Height / before.Width, item.Area.Height / item.Area.Width, 3);
    }

    [AvaloniaFact]
    public async Task A_shaky_signature_can_be_improved_and_restored()
    {
        var (window, view) = await OpenAsync();
        Click(window, Center(view.Signatures.Children[0], window));
        await PumpAsync(200);
        var dialog = window.GetVisualDescendants().OfType<SignatureDialog>().Single();
        Assert.False(dialog.Smoothing.IsEnabled);

        // Loops and a flourish, drawn with a trembling hand.
        var random = new Random(7);
        double Shake() => (random.NextDouble() - 0.5) * 5;
        var origin = dialog.Pad.TranslatePoint(new Point(110, 120), window)!.Value;
        Draw(Enumerable.Range(0, 130).Select(i => new Point(i * 2.1 + 22 * Math.Sin(i / 6.0) + Shake(), -45 * Math.Cos(i / 6.0) * (1 - i / 180.0) + Shake())));
        Draw(Enumerable.Range(0, 60).Select(i => new Point(-20 + i * 6 + Shake(), 62 + 10 * Math.Sin(i / 14.0) + Shake())));
        Draw([new(330, -50), new(345, 0), new(360, -50), new(375, 0)]);
        await PumpAsync(50);
        Capture(window, "18-trazo-original");
        var raw = dialog.Pad.ToArtwork();

        Click(window, Center(dialog.ImproveButton, window));
        await PumpAsync(50);
        Capture(window, "19-trazo-mejorado");
        var improved = dialog.Pad.ToArtwork();
        Assert.NotEqual(raw, improved);

        dialog.Smoothing.Value = 1;
        await PumpAsync(50);
        Capture(window, "20-trazo-al-maximo");
        Assert.NotEqual(improved, dialog.Pad.ToArtwork());
        dialog.Smoothing.Value = 0.5;

        // New strokes are improved too, and nothing is lost when it is turned off.
        Draw([new(0, 0), new(20, 9), new(40, 0), new(60, 9), new(80, 0)]);
        var drawn = dialog.Pad.ToArtwork();
        Click(window, Center(dialog.ImproveButton, window));
        Assert.NotEqual(drawn, dialog.Pad.ToArtwork());
        Click(window, Center(dialog.UndoButton, window));
        Assert.Equal(raw, dialog.Pad.ToArtwork());

        Click(window, Center(dialog.ImproveButton, window));
        Click(window, Center(dialog.SaveButton, window));
        await PumpAsync(100);
        Assert.Equal(improved, new SignatureStore(_folder).Load().Signature);

        void Draw(IEnumerable<Point> points)
        {
            var all = points.Select(p => origin + p).ToList();
            window.MouseDown(all[0], MouseButton.Left);
            foreach (var point in all) window.MouseMove(point);
            window.MouseUp(all[^1], MouseButton.Left);
        }
    }

    [AvaloniaFact]
    public async Task A_photo_can_be_cropped_to_the_signature()
    {
        var (window, view) = await OpenAsync();
        Click(window, Center(view.Signatures.Children[0], window));
        await PumpAsync(100);
        var dialog = window.GetVisualDescendants().OfType<SignatureDialog>().Single();
        dialog.Tabs.SelectedIndex = 1;
        await PumpAsync(100);
        await dialog.LoadImageAsync(PhotoFromAfar());
        await PumpAsync(100);
        Capture(window, "21-foto-entera");
        Assert.True(dialog.ImagePreview.Artwork!.Width > 900);

        // Draw a frame around the signature, which is in the middle of the paper.
        var cropper = dialog.Cropper;
        Drag(At(0.3, 0.4), At(0.7, 0.6));
        await WaitForResultAsync();
        Capture(window, "22-foto-recortada");
        Assert.Equal(0.3, cropper.Crop.X, 2);
        Assert.Equal(0.2, cropper.Crop.Height, 2);
        var signature = dialog.ImagePreview.Artwork!;
        Assert.InRange(signature.Width, 250, 460);
        Assert.InRange(signature.Height, 60, 240);

        // A click changes nothing, the inside moves the frame and a corner resizes it, always within the photo.
        var before = cropper.Crop;
        Click(window, At(0.1, 0.1));
        Assert.Equal(before, cropper.Crop);
        Drag(At(0.5, 0.5), At(0.5, 0.9));
        Assert.Equal(before.Height, cropper.Crop.Height, 3);
        Assert.Equal(1, cropper.Crop.Bottom, 3);
        Drag(At(0.7, 1), At(1.3, 0.95));
        Assert.Equal(1, cropper.Crop.Right, 3);
        Assert.Equal(0.95, cropper.Crop.Bottom, 2);

        // Moving the slider a lot and then the frame shows the result of the last settings only.
        for (var i = 0; i <= 100; i++) dialog.Sensitivity.Value = i / 100.0;
        Drag(At(0.05, 0.05), At(0.2, 0.1));
        Drag(At(0.3, 0.4), At(0.7, 0.6));
        dialog.Sensitivity.Value = 0.4;
        await WaitForResultAsync();
        using (var photo = PhotoSignature.Open(PhotoFromAfar())!)
            Assert.Equal(photo.Extract(InkColor.Blue, 0.4, cropper.Crop)!.Png, ((RasterArtwork)dialog.ImagePreview.Artwork!).Png);

        // The paper alone has no ink, so there is nothing to save.
        Drag(At(0.05, 0.05), At(0.2, 0.1));
        Drag(At(0.35, 0.32), At(0.65, 0.39));
        await WaitForResultAsync(expected: false);
        Assert.True(dialog.NoInkText.IsVisible);
        Assert.False(dialog.SaveButton.IsEnabled);

        Drag(At(0.3, 0.42), At(0.7, 0.6));
        await WaitForResultAsync();
        Click(window, Center(dialog.SaveButton, window));
        await PumpAsync(100);
        Assert.InRange(new SignatureStore(_folder).Load().Signature!.Width, 250, 460);

        Point At(double x, double y)
        {
            var area = cropper.PhotoArea;
            return cropper.TranslatePoint(new Point(area.X + x * area.Width, area.Y + y * area.Height), window)!.Value;
        }

        void Drag(Point from, Point to)
        {
            window.MouseMove(from);
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(from + (to - from) / 2);
            window.MouseMove(to);
            window.MouseUp(to, MouseButton.Left);
        }

        async Task WaitForResultAsync(bool expected = true)
        {
            for (var i = 0; i < 50; i++)
            {
                await PumpAsync(100);
                if (expected ? dialog.SaveButton.IsEnabled : dialog.NoInkText.IsVisible) return;
            }
            Assert.Fail("The photo was not processed");
        }
    }

    // A small signature on a sheet of paper, over a patterned table.
    internal static byte[] PhotoFromAfar()
    {
        using var bitmap = new SKBitmap(1200, 1600);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(150, 120, 95));
        using var pattern = new SKPaint { Color = new SKColor(80, 55, 40), StrokeWidth = 14 };
        for (var i = -1600; i < 1200; i += 60) canvas.DrawLine(i, 0, i + 1600, 1600, pattern);
        using var paper = new SKPaint { Color = new SKColor(236, 234, 229) };
        canvas.DrawRect(0, 420, 1200, 720, paper);
        using var pen = new SKPaint { Color = new SKColor(25, 25, 45), StrokeWidth = 5, IsStroke = true, IsAntialias = true };
        using var path = new SKPath();
        path.MoveTo(430, 860);
        path.CubicTo(520, 640, 620, 700, 540, 820);
        path.CubicTo(500, 900, 640, 860, 680, 780);
        path.CubicTo(700, 740, 660, 880, 780, 800);
        canvas.DrawPath(path, pen);
        canvas.Flush();
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [AvaloniaFact]
    public async Task Typed_signature_can_be_saved()
    {
        var (window, view) = await OpenAsync();
        Click(window, Center(view.Signatures.Children[0], window));
        await PumpAsync(100);
        var dialog = window.GetVisualDescendants().OfType<SignatureDialog>().Single();
        dialog.Tabs.SelectedIndex = 2;
        await PumpAsync(100);
        dialog.NameBox.Text = "Nombre Apellido";
        await PumpAsync(100);
        Capture(window, "5-texto");
        Click(window, Center(dialog.SaveButton, window));
        await PumpAsync(100);

        Assert.IsType<VectorArtwork>(new SignatureStore(_folder).Load().Signature);
        Assert.False(view.Overlay.IsVisible);
    }

    [AvaloniaFact]
    public async Task Text_starts_like_the_document_and_can_be_restyled_after_placing()
    {
        var (window, view) = await OpenAsync(FontTests.TextPdf(scale: 1));
        Click(window, Center(view.Tools.Children[1], window));
        await PumpAsync(100);
        Assert.Equal("Times New Roman", view.FontList.SelectedItem);
        Assert.Equal(11, view.FontSizeBox.Value);
        Assert.Equal(InkColor.Black, view.TextInk.Ink);
        Assert.Contains("Times New Roman", view.DocumentFontInfo.Text);

        view.FillText.Text = "Madrid, 13 de diciembre";
        await PumpAsync(50);
        Click(window, Center(view.PlaceTextButton, window));
        Click(window, view.Scroller.TranslatePoint(new Point(330, 420), window)!.Value);
        await PumpAsync(50);
        var item = view.Document.SelectedItem!;
        Assert.Equal(new TextSpec("Madrid, 13 de diciembre", "Times New Roman", 11, false, false, InkColor.Black), item.Text);
        Capture(window, "6-texto-documento");

        view.FillText.Text = "Barcelona";
        view.FontList.SelectedItem = "Arial";
        view.FontSizeBox.Value = 20;
        view.BoldButton.IsChecked = true;
        await PickAsync(window, view.TextInk, "#C00000", "7-paleta");
        Assert.Equal(new TextSpec("Barcelona", "Arial", 20, true, false, new InkColor(0xC0, 0, 0)), item.Text);
        Assert.Equal("#C00000", Assert.IsType<VectorArtwork>(item.Artwork).Ink);
        Capture(window, "8-texto-cambiado");

        var handle = Center(item.ResizeHandle, window);
        window.MouseDown(handle, MouseButton.Left);
        window.MouseMove(handle + new Point(80, 40));
        window.MouseUp(handle + new Point(80, 40), MouseButton.Left);
        Assert.True(view.FontSizeBox.Value > 25);
        Assert.Equal((double)view.FontSizeBox.Value!, item.Text!.Size);

        Click(window, Center(view.PlaceTextButton, window));
        Assert.Null(view.Document.SelectedItem);
        Assert.Equal("", view.FillText.Text);
        Assert.Single(view.Document.GetPlacedItems());
    }

    [AvaloniaFact]
    public async Task Palette_colours_marks_and_the_saved_signature()
    {
        new SignatureStore(_folder).Save(new(Marks.Create(MarkKind.Check, InkColor.Blue)));
        var (window, view) = await OpenAsync();

        // While a mark is being placed, the new colour applies to it straight away.
        Click(window, Center(view.Tools.Children[2], window));
        await PickAsync(window, view.MarkInk, "#00B050");
        var spot = view.Scroller.TranslatePoint(new Point(250, 200), window)!.Value;
        Click(window, spot);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal("#00B050", Ink(view));

        // Recolouring a placed mark leaves the colour for new marks alone.
        Click(window, spot);
        await PumpAsync(50);
        await PickAsync(window, view.MarkInk, "#7030A0");
        Assert.Equal("#7030A0", Ink(view));
        view.Document.ClearSelection();
        Assert.Equal("#00B050", view.MarkInk.Ink.ToHex());

        var slot = view.Signatures.GetVisualDescendants().OfType<ColorButton>().First();
        await PickAsync(window, slot, "#FF0000");
        Assert.Equal("#FF0000", Assert.IsType<VectorArtwork>(new SignatureStore(_folder).Load().Signature).Ink);
        Capture(window, "9-colores");

        static string Ink(MainView view) =>
            Assert.IsType<VectorArtwork>(Assert.Single(view.Document.GetPlacedItems()).Artwork).Ink;
    }

    [AvaloniaFact]
    public async Task More_colours_opens_a_free_picker()
    {
        var (window, view) = await OpenAsync();
        Click(window, Center(view.MarkInk, window));
        await PumpAsync(400);
        var content = (Visual)((Flyout)view.MarkInk.Flyout!).Content!;
        Click(window, Center(content.GetVisualDescendants().OfType<Button>().First(b => b.Content is "Más colores…"), window));
        await PumpAsync(300);
        Capture(window, "10-mas-colores");
        var picker = content.GetVisualDescendants().OfType<ColorView>().Single();
        Assert.True(picker.IsEffectivelyVisible);

        picker.Color = Avalonia.Media.Color.Parse("#123456");

        Assert.Equal("#123456", view.MarkInk.Ink.ToHex());
    }

    [AvaloniaFact]
    public async Task Language_changes_at_once_without_losing_the_document()
    {
        new SignatureStore(_folder).Save(new(Marks.Create(MarkKind.Check, InkColor.Blue)));
        var (window, view) = await OpenAsync(FontTests.TextPdf(scale: 1));
        Click(window, Center(view.Tools.Children[1], window));
        view.FillText.Text = "Hola";
        await PumpAsync(50);
        Click(window, Center(view.PlaceTextButton, window));
        Click(window, view.Scroller.TranslatePoint(new Point(330, 420), window)!.Value);
        Capture(window, "11-idioma-es");

        Click(window, Center(view.LanguageButton, window));
        await PumpAsync(400);
        Capture(window, "12-menu-idiomas");
        var menu = (MenuFlyout)view.LanguageButton.Flyout!;
        Click(window, Center(menu.Items.OfType<MenuItem>().Single(i => i.Header is "Deutsch"), window));
        await PumpAsync(400);

        Assert.Equal("PDF öffnen", view.OpenButton.Content);
        Assert.Equal("Ausgewählter Text", view.TextHeading.Text);
        Assert.Equal("Schrift des Dokuments: Times New Roman, 11 Punkt.", view.DocumentFontInfo.Text);
        Assert.StartsWith("Ziehe ein Element", view.Status.Text);
        Assert.Contains("Deutsch", (string)view.LanguageButton.Content!);
        Assert.Equal("Hola", Assert.Single(view.Document.Children.OfType<PlacedItemView>()).Text!.Text);
        Assert.Equal("de", new SettingsStore(_folder).Load().Language);
        Capture(window, "13-idioma-de");

        Click(window, Center(view.Signatures.Children[1], window));
        await PumpAsync(200);
        Capture(window, "14-dialogo-de");
    }

    [AvaloniaFact]
    public void Every_language_has_every_text_with_the_same_placeholders()
    {
        var localizer = Localizer.Instance;
        var reference = localizer.Texts("es");
        foreach (var language in localizer.Languages)
        {
            var texts = localizer.Texts(language.Code);
            Assert.Equal(reference.Keys.Order(), texts.Keys.Order());
            foreach (var (key, text) in texts)
            {
                Assert.False(string.IsNullOrWhiteSpace(text), $"{language.Code}: {key}");
                Assert.True(Placeholders(reference[key]).SequenceEqual(Placeholders(text)), $"{language.Code}: {key}");
            }
        }

        static IEnumerable<string> Placeholders(string text) =>
            System.Text.RegularExpressions.Regex.Matches(text, @"\{[^}]*\}").Select(m => m.Value).Order();
    }

    [AvaloniaFact]
    public async Task Arrow_selects_and_items_can_be_copied_resized_and_deleted()
    {
        var (window, view) = await OpenAsync();
        Assert.Contains("active", view.Tools.Children[0].Classes);
        Assert.All(view.EditBar.Children, button => Assert.False(button.IsEnabled));

        Click(window, Center(view.Tools.Children[3], window));
        Assert.DoesNotContain("active", view.Tools.Children[0].Classes);
        var spot = view.Scroller.TranslatePoint(new Point(250, 200), window)!.Value;
        Click(window, spot);
        Click(window, Center(view.Tools.Children[0], window));
        Assert.False(view.Document.IsPlacing);
        Assert.Contains("active", view.Tools.Children[0].Classes);

        Click(window, spot);
        await PumpAsync(50);
        var original = view.Document.SelectedItem!;
        Click(window, Center(view.EditBar.Children[4], window));
        Click(window, Center(view.EditBar.Children[4], window));
        window.KeyPressQwerty(PhysicalKey.NumPadAdd, RawInputModifiers.None);
        Assert.Equal(13 * Math.Pow(1.1, 3), original.Area.Width, 3);

        // Copied with the keyboard, pasted with the button: next to the original, and selected.
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        Click(window, Center(view.EditBar.Children[2], window));
        await PumpAsync(50);
        var copy = view.Document.SelectedItem!;
        Assert.NotSame(original, copy);
        Assert.Equal(original.Area.X + 14, copy.Area.X, 3);
        Assert.Equal(original.Area.Width, copy.Area.Width, 3);

        var before = copy.Area;
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        Assert.Equal(before.X + 1, copy.Area.X, 3);
        Assert.Equal(before.Y + 10, copy.Area.Y, 3);

        // On another page, the copy appears where the person is looking.
        view.Scroller.Offset = new Vector(0, view.Scroller.Extent.Height);
        await PumpAsync(100);
        window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        Assert.Equal([0, 0, 1], view.Document.GetPlacedItems().Select(i => i.PageIndex));

        window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.Control);
        Assert.Equal(2, view.Document.GetPlacedItems().Count);
        Assert.Equal([false, false, true, false, false, false], view.EditBar.Children.Select(b => b.IsEnabled));

        // The right button pastes where it was clicked.
        var target = view.Scroller.TranslatePoint(new Point(500, 300), window)!.Value;
        window.MouseMove(target);
        window.MouseDown(target, MouseButton.Right);
        window.MouseUp(target, MouseButton.Right);
        await PumpAsync(400);
        Capture(window, "15-menu-contextual");
        var paste = view.ContextItems.Single(i => Equals(i.Header, "Pegar (Ctrl + V)"));
        Click(window, Center(paste, window));
        await PumpAsync(400);
        var pasted = view.Document.SelectedItem!;
        var center = Center(pasted, window);
        Assert.Equal(target.X, center.X, 0);
        Assert.Equal(target.Y, center.Y, 0);
        Capture(window, "16-seleccionado");

        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Assert.Equal(2, view.Document.GetPlacedItems().Count);
    }

    [AvaloniaFact]
    public async Task Copy_and_delete_keys_belong_to_the_text_box_while_typing()
    {
        var (window, view) = await OpenAsync();
        Click(window, Center(view.Tools.Children[1], window));
        view.FillText.Text = "Hola";
        await PumpAsync(50);
        Click(window, Center(view.PlaceTextButton, window));
        Click(window, view.Scroller.TranslatePoint(new Point(330, 420), window)!.Value);
        await PumpAsync(50);

        view.FillText.Focus();
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);

        Assert.Single(view.Document.GetPlacedItems());
        Assert.False(view.Document.CanPaste);
    }

    [AvaloniaFact]
    public async Task Every_change_can_be_undone_and_redone()
    {
        var (window, view) = await OpenAsync();
        var (undo, redo) = (view.HistoryBar.Children[0], view.HistoryBar.Children[1]);
        Assert.False(undo.IsEnabled);
        Assert.False(redo.IsEnabled);

        // Place, move, resize, recolour and delete a mark.
        Click(window, Center(view.Tools.Children[2], window));
        var spot = view.Scroller.TranslatePoint(new Point(300, 300), window)!.Value;
        Click(window, spot);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Click(window, spot);
        await PumpAsync(50);
        var item = view.Document.SelectedItem!;
        var placed = item.Area;
        var blue = item.Artwork.GetInk();
        Assert.True(undo.IsEnabled);

        window.MouseDown(spot, MouseButton.Left);
        window.MouseMove(spot + new Point(80, 60));
        window.MouseUp(spot + new Point(80, 60), MouseButton.Left);
        var moved = item.Area;
        Assert.NotEqual(placed, moved);
        window.KeyPressQwerty(PhysicalKey.NumPadAdd, RawInputModifiers.None);
        var bigger = item.Area;
        await PickAsync(window, view.MarkInk, "#FF0000");
        var red = item.Artwork.GetInk();
        Assert.NotEqual(blue, red);
        view.Document.Focus();
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Assert.False(view.SaveButton.IsEnabled);

        // Back with the keyboard: what reappears or changes is selected, and the panel follows it.
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        await PumpAsync(50);
        Assert.Same(item, view.Document.SelectedItem);
        Assert.Equal(red, view.MarkInk.Ink);
        Assert.True(view.SaveButton.IsEnabled);
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(blue, item.Artwork.GetInk());
        Assert.Equal(blue, view.MarkInk.Ink);
        Assert.Equal(bigger, item.Area);
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(moved, item.Area);
        await PumpAsync(50);
        Capture(window, "17-deshacer");

        // And with the buttons.
        Click(window, Center(undo, window));
        Assert.Equal(placed, item.Area);
        Click(window, Center(undo, window));
        Assert.Empty(view.Document.GetPlacedItems());
        Assert.Null(view.Document.SelectedItem);
        Assert.False(undo.IsEnabled);
        Assert.False(view.HasUnsavedChanges);

        Click(window, Center(redo, window));
        Assert.Equal(placed, view.Document.SelectedItem!.Area);
        window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.Control);
        Assert.Equal(moved, item.Area);
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Equal(bigger, item.Area);

        // The restored item still works, and a new change drops what was left to redo.
        await PumpAsync(50);
        var center = Center(item, window);
        window.MouseDown(center, MouseButton.Left);
        window.MouseMove(center + new Point(0, 50));
        window.MouseUp(center + new Point(0, 50), MouseButton.Left);
        Assert.True(item.Area.Y > bigger.Y);
        Assert.False(redo.IsEnabled);
    }

    [AvaloniaFact]
    public async Task Text_edits_are_undone_and_opening_another_document_forgets_them()
    {
        var (window, view) = await OpenAsync();
        Click(window, Center(view.Tools.Children[1], window));
        view.FillText.Text = "Hola";
        await PumpAsync(50);
        Click(window, Center(view.PlaceTextButton, window));
        Click(window, view.Scroller.TranslatePoint(new Point(330, 420), window)!.Value);
        await PumpAsync(50);
        var item = view.Document.SelectedItem!;
        // Bigger than the size box allows, which must not shrink it when undoing.
        view.Document.ScaleSelected(16);
        var original = item.Text;
        Assert.True(original!.Size > 144);
        await PumpAsync(50);

        // Letters typed in a row are one step.
        view.FillText.Text = "Hola m";
        await PumpAsync(50);
        view.FillText.Text = "Hola mundo";
        await PumpAsync(50);
        Assert.Equal("Hola mundo", item.Text!.Text);
        view.Document.Focus();
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        await PumpAsync(50);
        Assert.Equal(original, item.Text);
        Assert.Equal("Hola", view.FillText.Text);

        // Showing the old text in the panel is not a new change.
        Assert.True(view.HistoryBar.Children[1].IsEnabled);
        window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.Control);
        await PumpAsync(50);
        Assert.Equal("Hola mundo", view.FillText.Text);
        Assert.Single(view.Document.GetPlacedItems());

        for (var i = 0; i < 3; i++) window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Empty(view.Document.GetPlacedItems());
        Assert.True(view.HistoryBar.Children[1].IsEnabled);
        await view.OpenPathAsync(Path.Combine(_folder, "contrato.pdf"));
        Assert.All(view.HistoryBar.Children, b => Assert.False(b.IsEnabled));
    }

    [AvaloniaFact]
    public async Task Blue_buttons_light_up_under_the_pointer()
    {
        var (window, view) = await OpenAsync();
        Click(window, Center(view.Tools.Children[2], window));
        Click(window, view.Scroller.TranslatePoint(new Point(300, 300), window)!.Value);
        await PumpAsync(300);

        foreach (var button in new[] { view.SaveButton, (Button)view.Tools.Children[2] })
        {
            var normal = Background(button);
            window.MouseMove(Center(button, window));
            await PumpAsync(300);
            var lit = Background(button);
            Assert.Equal(255, lit.A);
            Assert.True(lit.B > normal.B && lit.G > normal.G && lit.B > lit.R + 100, $"{normal} -> {lit}");
            Capture(window, "23-boton-" + (button == view.SaveButton ? "guardar" : "herramienta"));
        }

        static Color Background(Button button) =>
            ((ISolidColorBrush)button.GetVisualDescendants().OfType<ContentPresenter>().First().Background!).Color;
    }

    [AvaloniaFact]
    public async Task Support_link_opens_the_links_of_the_developer()
    {
        var view = new MainView(_folder);
        var window = new Window { Width = 1200, Height = 820, Content = view };
        window.Show();
        await PumpAsync(100);
        Assert.True(view.SupportLink.IsVisible);
        Assert.Equal("Apoya el proyecto", view.SupportLink.Content);

        Click(window, Center(view.SupportLink, window));
        await PumpAsync(200);
        var dialog = window.GetVisualDescendants().OfType<SupportDialog>().Single();
        Capture(window, "24-apoyo");
        Assert.Equal(
            [
                "https://www.linkedin.com/in/diego-orta-rodr%C3%ADguez-9a8a061a0/",
                "https://github.com/diegoorta4",
                "https://paypal.me/diegoorta4",
            ],
            dialog.Links.Select(link => ((Uri)link.Tag!).AbsoluteUri));

        Click(window, Center(dialog.CloseButton, window));
        await PumpAsync(100);
        Assert.False(view.Overlay.IsVisible);
    }

    [AvaloniaFact]
    public async Task Damaged_file_shows_a_message()
    {
        var view = new MainView(_folder);
        var window = new Window { Width = 1200, Height = 820, Content = view };
        window.Show();
        var path = Path.Combine(_folder, "roto.pdf");
        File.WriteAllText(path, "not a pdf");

        await view.OpenPathAsync(path);

        Assert.Contains("No se pudo abrir", view.Status.Text);
        Assert.True(view.Welcome.IsVisible);
    }

    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
        Assert.Empty(Localizer.Missing);
    }

    private static string? Screenshots => Environment.GetEnvironmentVariable("FIRMAPDF_SCREENSHOTS");

    private async Task<(Window, MainView)> OpenAsync(byte[]? pdf = null)
    {
        var path = Path.Combine(_folder, "contrato.pdf");
        File.WriteAllBytes(path, pdf ?? SamplePdf());
        var view = new MainView(_folder);
        var window = new Window { Width = 1200, Height = 820, Content = view };
        window.Show();
        await view.OpenPathAsync(path);
        await PumpAsync(500);
        Capture(window, "1-abierto");
        return (window, view);
    }

    private static async Task DrawSignatureAsync(Window window, MainView view)
    {
        Click(window, Center(view.Signatures.Children[0], window));
        await PumpAsync(200);
        var dialog = window.GetVisualDescendants().OfType<SignatureDialog>().Single();
        Assert.False(dialog.SaveButton.IsEnabled);
        var origin = dialog.Pad.TranslatePoint(new Point(120, 100), window)!.Value;
        window.MouseDown(origin, MouseButton.Left);
        for (var i = 1; i <= 90; i++)
            window.MouseMove(origin + new Point(i * 3.4, Math.Sin(i / 5.0) * (55 - i * 0.4)));
        window.MouseUp(origin + new Point(306, 0), MouseButton.Left);
        await PumpAsync(50);
        Capture(window, "2-dibujar");
        Click(window, Center(dialog.SaveButton, window));
        await PumpAsync(100);
    }

    private static async Task PickAsync(Window window, ColorButton button, string hex, string? capture = null)
    {
        Click(window, Center(button, window));
        await PumpAsync(400);
        if (capture is not null) Capture(window, capture);
        var content = (Visual)((Flyout)button.Flyout!).Content!;
        var swatch = content.GetVisualDescendants().OfType<Border>().Last(b => b.Tag is InkColor ink && ink.ToHex() == hex);
        Click(window, Center(swatch, window));
        await PumpAsync(400);
    }

    internal static Point Center(Visual visual, Visual relativeTo) =>
        visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), relativeTo)!.Value;

    internal static void Click(Window window, Point point)
    {
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    internal static async Task PumpAsync(int milliseconds)
    {
        await Task.Delay(milliseconds);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    internal static void Capture(Window window, string name)
    {
        if (Screenshots is { } folder) window.CaptureRenderedFrame()?.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
    }

    private static int CountBlue(RenderedPage page, RectD area)
    {
        var count = 0;
        for (var y = (int)area.Y; y < Math.Min(page.Height, area.Bottom); y++)
        for (var x = (int)area.X; x < Math.Min(page.Width, area.Right); x++)
        {
            var i = y * page.Stride + x * 4;
            if (page.Pixels[i] > page.Pixels[i + 2] + 40) count++;
        }
        return count;
    }

    internal static byte[] SamplePdf()
    {
        using var document = new PdfDocument();
        for (var p = 0; p < 2; p++)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(595);
            page.Height = XUnit.FromPoint(842);
            using var graphics = XGraphics.FromPdfPage(page);
            for (var line = 0; line < 22; line++)
                graphics.DrawRectangle(XBrushes.LightGray, 60, 80 + line * 24, line % 5 == 4 ? 260 : 475, 7);
            graphics.DrawLine(XPens.Black, 330, 720, 530, 720);
        }
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }
}