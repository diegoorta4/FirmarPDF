using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using FirmaPdf.App;
using FirmaPdf.App.Controls;
using FirmaPdf.Core.Drawing;
using FirmaPdf.Core.Storage;
using static FirmaPdf.Tests.InterfaceTests;

namespace FirmaPdf.Tests;

/// <summary>Uses the interface with the fingers on screens of several sizes.</summary>
public sealed class MobileTests : IDisposable
{
    private static readonly Artwork Signature = Marks.Create(MarkKind.Check, InkColor.Blue);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "FirmaPdfTests", Guid.NewGuid().ToString("N"));

    public MobileTests()
    {
        Device.IsTouch = true;
        new SettingsStore(_folder).Save(new("es"));
    }

    [AvaloniaTheory]
    [InlineData(320, 520)]
    [InlineData(360, 640)]
    [InlineData(411, 860)]
    [InlineData(860, 360)]
    [InlineData(1280, 800)]
    public async Task Everything_fits_and_a_signature_can_be_drawn_and_placed(int width, int height)
    {
        var (window, view) = await OpenAsync(width, height);
        Assert.Equal(width < 700, view.IsCompact);
        AssertVisible(view.OpenButton, window);
        AssertVisible(view.SaveButton, window);
        Assert.True(view.Document.Width <= view.Scroller.Viewport.Width + 1);

        if (view.IsCompact) Tap(window, Center(view.SignaturesButton, window));
        await PumpAsync(50);
        Capture(window, $"m-{width}x{height}-1-firmas");
        Tap(window, Center(view.Signatures.Children[0], window));
        await PumpAsync(200);
        var dialog = window.GetVisualDescendants().OfType<SignatureDialog>().Single();
        AssertVisible(dialog.CancelButton, window);
        AssertVisible(dialog.SaveButton, window);
        AssertVisible(dialog.UndoButton, window);
        AssertVisible(dialog.ImproveButton, window);
        AssertVisible(dialog.Pad, window);
        Assert.True(dialog.Pad.Bounds.Height >= 120, $"The pad is only {dialog.Pad.Bounds.Height} high.");

        var pad = Center(dialog.Pad, window);
        var pointer = window.TouchBegin(pad - new Point(90, 0));
        for (var i = 1; i <= 60; i++) window.TouchMove(pointer, pad + new Point(i * 3 - 90, Math.Sin(i / 5.0) * 35));
        window.TouchEnd(pointer, pad + new Point(90, 0));
        await PumpAsync(50);
        Capture(window, $"m-{width}x{height}-2-dibujar");
        Tap(window, Center(dialog.SaveButton, window));
        await PumpAsync(100);

        Assert.True(view.Document.IsPlacing);
        Assert.False(view.Sheet.IsVisible);
        Tap(window, Center(view.Scroller, window));
        await PumpAsync(50);
        Assert.Single(view.Document.GetPlacedItems());
        Assert.NotNull(view.Document.SelectedItem);
        Assert.True(view.SaveButton.IsEnabled);
        Assert.StartsWith("Arrastra el elemento", view.Status.Text);
        Capture(window, $"m-{width}x{height}-3-colocada");
    }

    [AvaloniaTheory]
    [InlineData(320, 520)]
    [InlineData(700, 360)]
    [InlineData(860, 400)]
    public async Task The_buttons_fit_in_every_language(int width, int height)
    {
        var (window, view) = await OpenAsync(width, height);
        if (view.IsCompact) Tap(window, Center(view.SignaturesButton, window));
        await PumpAsync(50);
        Tap(window, Center(view.Signatures.Children[0], window));
        await PumpAsync(100);
        var dialog = window.GetVisualDescendants().OfType<SignatureDialog>().Single();
        foreach (var language in Localizer.Instance.Languages)
        {
            Localizer.Instance.Use(language.Code);
            for (var tab = 0; tab < 3; tab++)
            {
                dialog.Tabs.SelectedIndex = tab;
                await PumpAsync(20);
                Capture(window, $"i-{width}-{language.Code}-{tab}");
                AssertVisible(view.SaveButton, window);
                AssertVisible(dialog.CancelButton, window);
                AssertVisible(dialog.SaveButton, window);
                if (tab == 0) AssertVisible(dialog.ImproveButton, window);
                if (tab == 1) AssertVisible(dialog.Sensitivity, window);
            }
        }
    }

    [AvaloniaTheory]
    [InlineData(360, 640)]
    [InlineData(860, 360)]
    public async Task The_photo_and_text_tabs_fit_too(int width, int height)
    {
        var (window, view) = await OpenAsync(width, height);
        if (view.IsCompact) Tap(window, Center(view.SignaturesButton, window));
        await PumpAsync(50);
        Tap(window, Center(view.Signatures.Children[0], window));
        await PumpAsync(100);
        var dialog = window.GetVisualDescendants().OfType<SignatureDialog>().Single();

        dialog.Tabs.SelectedIndex = 1;
        await dialog.LoadImageAsync(PhotoFromAfar());
        await PumpAsync(100);
        Capture(window, $"m-{width}x{height}-4-foto");
        AssertVisible(dialog.ChooseImageButton, window);
        AssertVisible(dialog.Sensitivity, window);
        AssertVisible(dialog.SaveButton, window);
        Assert.True(dialog.Cropper.Bounds is { Width: > 150, Height: > 60 }, $"{dialog.Cropper.Bounds}");
        Assert.True(dialog.ImagePreview.Bounds is { Width: > 100, Height: > 30 }, $"{dialog.ImagePreview.Bounds}");

        dialog.Tabs.SelectedIndex = 2;
        dialog.NameBox.Text = "Nombre Apellido";
        await PumpAsync(100);
        Capture(window, $"m-{width}x{height}-5-texto");
        AssertVisible(dialog.NameBox, window);
        AssertVisible(dialog.SaveButton, window);
    }

    [AvaloniaFact]
    public async Task A_finger_scrolls_over_items_and_only_moves_the_selected_one()
    {
        var (window, view) = await OpenAsync(411, 700);
        var item = await PlaceAsync(window, view, Center(view.Scroller, window));
        var area = item.Area;

        // Selected: it follows the finger and the document stays still.
        var start = Center(item, window);
        Drag(window, start, start + new Point(40, -60));
        await PumpAsync(50);
        Assert.Equal(default, view.Scroller.Offset);
        Assert.Equal(area.X + 40 / Scale(view), item.Area.X, 1);
        Assert.Equal(area.Y - 60 / Scale(view), item.Area.Y, 1);

        // A tap outside deselects, and then the same movement scrolls.
        Tap(window, Center(view.Scroller, window) + new Point(0, 150));
        Assert.Null(view.Document.SelectedItem);
        area = item.Area;
        start = Center(item, window);
        Drag(window, start, start - new Point(0, 120));
        await PumpAsync(50);
        Assert.True(view.Scroller.Offset.Y > 50);
        Assert.Equal(area, item.Area);
        Assert.Null(view.Document.SelectedItem);

        // The delete button does not leave something that no longer exists selected.
        await PumpAsync(600);
        Tap(window, Center(item, window));
        Assert.Same(item, view.Document.SelectedItem);
        await PumpAsync(50);
        Tap(window, Center(item.DeleteButton, window));
        Assert.False(view.Document.HasItems);
        Assert.Null(view.Document.SelectedItem);
    }

    [AvaloniaFact]
    public async Task Scrolling_while_placing_does_not_place_anything()
    {
        var (window, view) = await OpenAsync(411, 700);
        view.Document.BeginPlacement(Signature, 100, repeat: false);
        var middle = Center(view.Scroller, window);
        Drag(window, middle, middle - new Point(0, 150));
        await PumpAsync(50);
        Assert.True(view.Scroller.Offset.Y > 50);
        Assert.True(view.Document.IsPlacing);
        Assert.False(view.Document.HasItems);
    }

    [AvaloniaFact]
    public async Task A_small_item_can_be_grabbed_and_resized_at_the_edge_of_the_page()
    {
        var (window, view) = await OpenAsync(360, 640);
        view.Document.BeginPlacement(Marks.Create(MarkKind.Cross, InkColor.Blue), 11, repeat: false);
        Tap(window, Center(view.Scroller, window) + new Point(160, 0));
        await PumpAsync(50);
        var item = view.Document.SelectedItem!;
        AssertVisible(item.ResizeHandle, window);
        AssertVisible(item.DeleteButton, window);

        // Away from the edge, where there is room to grow.
        var near = item.TranslatePoint(new Point(-8, item.Height / 2), window)!.Value;
        Drag(window, near, near - new Point(150, 0));
        await PumpAsync(50);
        var width = item.Area.Width;
        var handle = Center(item.ResizeHandle, window);
        Drag(window, handle, handle + new Point(50, 50));
        await PumpAsync(50);
        Assert.True(item.Area.Width > width * 3);
    }

    [AvaloniaFact]
    public async Task Two_fingers_zoom_around_the_point_between_them()
    {
        var (window, view) = await OpenAsync(411, 700);
        var middle = view.Scroller.TranslatePoint(new Point(200, 250), window)!.Value;
        var zoom = view.Document.Zoom;
        var still = window.TranslatePoint(middle, view.Document)!.Value / zoom;

        var first = window.TouchBegin(middle - new Point(40, 0));
        var second = window.TouchBegin(middle + new Point(40, 0));
        for (var i = 1; i <= 20; i++)
        {
            window.TouchMove(first, middle - new Point(40 + i * 4, 0));
            window.TouchMove(second, middle + new Point(40 + i * 4, 0));
        }
        await PumpAsync(50);
        Assert.Equal(zoom * 3, view.Document.Zoom, 1);
        var after = window.TranslatePoint(middle, view.Document)!.Value / view.Document.Zoom;
        Assert.Equal(still.X, after.X, 8.0);
        Assert.Equal(still.Y, after.Y, 8.0);

        window.TouchEnd(first, middle - new Point(120, 0));
        window.TouchEnd(second, middle + new Point(120, 0));
        await PumpAsync(400);
        Assert.Equal(zoom * 3, view.Document.Zoom, 1);
        Assert.False(view.Document.HasItems);
        Capture(window, "m-zoom");
    }

    [AvaloniaFact]
    public async Task Text_is_written_in_a_sheet_that_leaves_to_place_it()
    {
        var (window, view) = await OpenAsync(411, 860);
        Tap(window, Center(view.Tools.Children[1], window));
        await PumpAsync(50);
        Assert.True(view.Sheet.IsVisible);
        Assert.True(view.FillText.IsFocused);
        view.FillText.Text = "Hola";
        await PumpAsync(50);
        AssertVisible(view.PlaceTextButton, window);
        Capture(window, "m-texto-1");
        Tap(window, Center(view.PlaceTextButton, window));
        await PumpAsync(50);
        Assert.False(view.Sheet.IsVisible);
        Tap(window, Center(view.Scroller, window));
        await PumpAsync(50);
        Assert.Equal("Hola", view.Document.SelectedItem!.Text!.Text);
        Assert.False(view.Sheet.IsVisible);
        Capture(window, "m-texto-2");

        // The same button now edits it, with the document in view.
        Tap(window, Center(view.Tools.Children[1], window));
        await PumpAsync(50);
        Assert.True(view.Sheet.IsVisible);
        view.FillText.Text = "Adiós";
        await PumpAsync(50);
        Assert.Equal("Adiós", view.Document.SelectedItem!.Text!.Text);
    }

    [AvaloniaFact]
    public async Task A_document_opened_before_the_first_layout_starts_at_the_top()
    {
        // As when the app is started by opening a PDF from another one.
        var path = Path.Combine(_folder, "contrato.pdf");
        File.WriteAllBytes(path, SamplePdf());
        var view = new MainView(_folder);
        var opening = view.OpenPathAsync(path);
        await PumpAsync(300);
        await opening;
        var window = new Window { Width = 411, Height = 700, Content = view };
        window.Show();
        await PumpAsync(300);
        Assert.Equal(default, view.Scroller.Offset);
        Assert.True(view.Document.Width <= view.Scroller.Viewport.Width + 1, $"{view.Document.Width} in {view.Scroller.Viewport}");
    }

    [AvaloniaFact]
    public async Task Another_document_also_starts_at_the_top()
    {
        var (_, view) = await OpenAsync(411, 700);
        view.Document.SetZoom(0.2);
        await PumpAsync(50);
        view.Scroller.Offset = default;
        await view.OpenPathAsync(Path.Combine(_folder, "contrato.pdf"));
        await PumpAsync(50);
        Assert.Equal(default, view.Scroller.Offset);
    }

    [AvaloniaTheory]
    [InlineData(320, 520)]
    [InlineData(860, 360)]
    [InlineData(1200, 820)]
    public async Task The_privacy_policy_and_the_licences_can_be_read(int width, int height)
    {
        var (window, view) = await OpenAsync(width, height);
        Tap(window, Center(view.LanguageButton, window));
        await PumpAsync(400);
        var menu = (MenuFlyout)view.LanguageButton.Flyout!;
        Tap(window, Center(menu.Items.OfType<MenuItem>().Last(), window));
        await PumpAsync(400);
        var dialog = window.GetVisualDescendants().OfType<AboutDialog>().Single();
        Assert.Contains("no recoge", dialog.PrivacyText.Text);
        Assert.Matches(@"^Versión \d+\.\d+\.\d+$", dialog.VersionText.Text);
        AssertVisible(dialog.CloseButton, window);
        Capture(window, $"m-{width}-acerca");

        Tap(window, Center(dialog.LicensesButton, window));
        await PumpAsync(200);
        Capture(window, $"m-{width}-licencias");
        AssertVisible(dialog.CloseButton, window);
        Assert.Contains(dialog.LicenseLines.Items, line => line is string text && text.StartsWith("AndroidX, Kotlin"));
        Assert.True(dialog.LicenseLines.GetRealizedContainers().Count() < 100);

        Tap(window, Center(dialog.CloseButton, window));
        await PumpAsync(50);
        Assert.False(view.Overlay.IsVisible);
    }

    [AvaloniaFact]
    public async Task Back_closes_one_thing_at_a_time_and_leaves_at_the_end()
    {
        var left = 0;
        MainView.Leave = () => left++;
        var (window, view) = await OpenAsync(411, 860);
        var menu = view.LanguageButton.Flyout!;
        Tap(window, Center(view.LanguageButton, window));
        await PumpAsync(400);
        Assert.True(menu.IsOpen);
        await BackAsync();
        Assert.False(menu.IsOpen);

        // The finger that slides in from the edge closes the menu before the system asks to go back.
        Tap(window, Center(view.LanguageButton, window));
        await PumpAsync(400);
        window.TouchBegin(new Point(2, 600));
        await PumpAsync(400);
        Assert.False(menu.IsOpen);
        await BackAsync();
        Assert.Equal(0, left);

        Tap(window, Center(view.SignaturesButton, window));
        await PumpAsync(50);
        Tap(window, Center(view.Signatures.Children[0], window));
        await PumpAsync(200);
        var dialog = window.GetVisualDescendants().OfType<SignatureDialog>().Single();
        var palette = dialog.GetVisualDescendants().OfType<ColorButton>().First(b => b.IsEffectivelyVisible);
        Tap(window, Center(palette, window));
        await PumpAsync(400);
        Assert.True(palette.Flyout!.IsOpen);
        await BackAsync();
        Assert.False(palette.Flyout.IsOpen);
        Assert.True(view.Overlay.IsVisible);

        await BackAsync();
        Assert.False(view.Overlay.IsVisible);
        Assert.True(view.Sheet.IsVisible);
        await BackAsync();
        Assert.False(view.Sheet.IsVisible);
        Assert.Equal(0, left);
        await BackAsync();
        Assert.Equal(1, left);

        async Task BackAsync()
        {
            window.RaiseEvent(new RoutedEventArgs(TopLevel.BackRequestedEvent));
            await PumpAsync(400);
        }
    }

    [AvaloniaTheory]
    [InlineData(320, 520)]
    [InlineData(411, 860)]
    [InlineData(860, 360)]
    public async Task The_signed_copy_can_be_saved_or_saved_and_shared(int width, int height)
    {
        var shared = new List<Uri>();
        MainView.Share = shared.Add;
        var (window, view) = await OpenAsync(width, height);
        await PlaceAsync(window, view, Center(view.Scroller, window));
        var copy = Path.Combine(_folder, "copia.pdf");
        view.PickCopy = _ => Task.FromResult<IStorageFile?>(null);

        await ChooseAsync(1);
        Assert.Empty(shared);
        Assert.True(view.HasUnsavedChanges);

        File.WriteAllBytes(copy, []);
        var file = await window.StorageProvider.TryGetFileFromPathAsync(copy);
        Assert.NotNull(file);
        view.PickCopy = _ => Task.FromResult<IStorageFile?>(file);
        await ChooseAsync(0);
        Assert.Empty(shared);
        Assert.False(view.HasUnsavedChanges);
        Assert.True(new FileInfo(copy).Length > 0);

        MainView.Share = path =>
        {
            Assert.True(new FileInfo(copy).Length > 0);
            shared.Add(path);
        };
        File.WriteAllBytes(copy, []);
        await ChooseAsync(1);
        Assert.Equal(file.Path, Assert.Single(shared));

        MainView.Share = _ => throw new InvalidOperationException("sin aplicaciones");
        await ChooseAsync(1);
        Assert.Equal(Localizer.T("ShareFailed", "sin aplicaciones"), view.Status.Text);

        async Task ChooseAsync(int option)
        {
            Tap(window, Center(view.SaveButton, window));
            await PumpAsync(400);
            Capture(window, $"m-{width}-guardar");
            var item = (MenuItem)view.SaveMenu.Items[option]!;
            AssertVisible(item, window);
            Tap(window, Center(item, window));
            for (var i = 0; i < 20; i++) await PumpAsync(50);
            Assert.False(view.SaveMenu.IsOpen);
        }
    }

    [AvaloniaFact]
    public async Task Without_anything_to_share_with_the_button_saves_directly()
    {
        var (window, view) = await OpenAsync(411, 860);
        await PlaceAsync(window, view, Center(view.Scroller, window));
        var asked = 0;
        view.PickCopy = _ =>
        {
            asked++;
            return Task.FromResult<IStorageFile?>(null);
        };
        Tap(window, Center(view.SaveButton, window));
        await PumpAsync(100);
        Assert.Equal(1, asked);
        Assert.False(view.SaveMenu.IsOpen);
    }

    [AvaloniaFact]
    public async Task Turning_the_screen_keeps_the_work()
    {
        var (window, view) = await OpenAsync(411, 860);
        var item = await PlaceAsync(window, view, Center(view.Scroller, window));
        var area = item.Area;

        (window.Width, window.Height) = (860, 411);
        await PumpAsync(300);
        Assert.False(view.IsCompact);
        Assert.True(view.SidePanel.IsVisible);
        Assert.Equal(area, Assert.Single(view.Document.Children.OfType<PlacedItemView>()).Area);

        (window.Width, window.Height) = (411, 860);
        await PumpAsync(300);
        Assert.True(view.IsCompact);
        Assert.True(view.Document.Width <= view.Scroller.Viewport.Width + 1);
        AssertVisible(view.SignaturesButton, window);
    }

    public void Dispose()
    {
        Device.IsTouch = false;
        MainView.Leave = null;
        MainView.Share = null;
        Directory.Delete(_folder, recursive: true);
        Assert.Empty(Localizer.Missing);
    }

    private async Task<(Window, MainView)> OpenAsync(int width, int height)
    {
        var path = Path.Combine(_folder, "contrato.pdf");
        File.WriteAllBytes(path, SamplePdf());
        var view = new MainView(_folder);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Capture(window, $"m-{width}x{height}-0-inicio");
        await view.OpenPathAsync(path);
        await PumpAsync(300);
        return (window, view);
    }

    private static async Task<PlacedItemView> PlaceAsync(Window window, MainView view, Point point)
    {
        view.Document.BeginPlacement(Signature, 120, repeat: false);
        Tap(window, point);
        await PumpAsync(50);
        return view.Document.SelectedItem!;
    }

    private static double Scale(MainView view) => view.Document.Zoom * 96 / 72;

    internal static void Tap(Window window, Point point) => window.TouchEnd(window.TouchBegin(point), point);

    private static void Drag(Window window, Point from, Point to)
    {
        var pointer = window.TouchBegin(from);
        for (var i = 1; i <= 10; i++) window.TouchMove(pointer, from + (to - from) * (i / 10.0));
        window.TouchEnd(pointer, to);
    }

    private static void AssertVisible(Control control, Window window)
    {
        var area = new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);
        Assert.True(control.IsEffectivelyVisible, $"{control.Name} is hidden");
        Assert.True(area.Width > 0 && new Rect(window.ClientSize).Inflate(1).Contains(area), $"{control.Name} is at {area}");
    }
}
