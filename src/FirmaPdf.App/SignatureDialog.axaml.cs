using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using FirmaPdf.App.Controls;
using FirmaPdf.Core.Drawing;
using SkiaSharp;

namespace FirmaPdf.App;

/// <summary>Creates a signature by drawing it, from a photo or by typing it.</summary>
public sealed partial class SignatureDialog : UserControl
{
    private static readonly string[] FontNames = ["GreatVibes", "Sacramento", "Allura", "MrDafoe"];

    private static readonly Lazy<SKTypeface[]> Typefaces = new(() =>
        [.. FontNames.Select(name =>
        {
            using var stream = AssetLoader.Open(new Uri($"avares://FirmaPDF/Assets/Fonts/{name}-Regular.ttf"));
            return SKTypeface.FromStream(stream);
        })]);

    private readonly TaskCompletionSource<Artwork?> _result = new();
    private readonly ArtworkView[] _styles;
    private byte[]? _image;
    private int _extraction;

    public SignatureDialog() : this("CreateSignature") { }

    public SignatureDialog(string heading)
    {
        InitializeComponent();
        Localizer.Bind(Heading, TextBlock.TextProperty, heading);
        _styles = [.. FontNames.Select(_ => new ArtworkView { Height = 62, Width = 220 })];
        StyleList.ItemsSource = _styles;
        StyleList.SelectedIndex = 0;

        Pad.Changed += Refresh;
        UndoButton.Click += (_, _) => Pad.UndoStroke();
        ClearButton.Click += (_, _) => Pad.Clear();
        ImproveButton.IsCheckedChanged += (_, _) => UpdateSmoothing();
        Smoothing.ValueChanged += (_, _) => UpdateSmoothing();
        ChooseImageButton.Click += async (_, _) => await ChooseImageAsync();
        Sensitivity.ValueChanged += async (_, _) => await ExtractImageAsync();
        NameBox.TextChanged += (_, _) => UpdateStyles();
        StyleList.SelectionChanged += (_, _) => Refresh();
        Tabs.SelectionChanged += (_, _) => Refresh();
        InkButton.InkPicked += async ink =>
        {
            Pad.Ink = ink;
            UpdateStyles();
            await ExtractImageAsync();
        };
        CancelButton.Click += (_, _) => Cancel();
        SaveButton.Click += (_, _) => _result.TrySetResult(Current());
    }

    /// <summary>Finishes with the new artwork, or null if it was cancelled.</summary>
    public Task<Artwork?> Result => _result.Task;

    private InkColor Ink => InkButton.Ink;

    public void Cancel() => _result.TrySetResult(null);

    private Artwork? Current() => Tabs.SelectedIndex switch
    {
        0 => Pad.ToArtwork(),
        1 => ImagePreview.Artwork,
        _ => StyleList.SelectedItem is ArtworkView style ? style.Artwork : null,
    };

    private void UpdateSmoothing()
    {
        Smoothing.IsEnabled = ImproveButton.IsChecked == true;
        Pad.Smoothing = Smoothing.IsEnabled ? Smoothing.Value : null;
    }

    private void Refresh()
    {
        PadHint.IsVisible = Pad.IsBlank;
        SaveButton.IsEnabled = Tabs.SelectedIndex == 0 ? !Pad.IsBlank : Current() is not null;
    }

    private void UpdateStyles()
    {
        var text = (NameBox.Text ?? "").Trim();
        for (var i = 0; i < _styles.Length; i++)
            _styles[i].Artwork = text.Length == 0 ? null : TextOutliner.Create(text, Typefaces.Value[i], Ink);
        Refresh();
    }

    private async Task ChooseImageAsync()
    {
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localizer.T("ChoosePhoto"),
            FileTypeFilter =
            [
                new FilePickerFileType(Localizer.T("Images"))
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp"],
                    MimeTypes = ["image/*"],
                },
            ],
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            _image = buffer.ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Localizer.Bind(ImageHint, TextBlock.TextProperty, "ImageReadFailed", e.Message);
            return;
        }
        await ExtractImageAsync();
    }

    private async Task ExtractImageAsync()
    {
        if (_image is not { } image) return;
        // Moving the slider starts several extractions; only the last one counts.
        var id = ++_extraction;
        var (ink, sensitivity) = (Ink, Sensitivity.Value);
        var art = await Task.Run(() => PhotoSignature.Extract(image, ink, sensitivity));
        if (id != _extraction) return;
        ImagePreview.Artwork = art;
        ImageHint.IsVisible = art is null;
        if (art is null) Localizer.Bind(ImageHint, TextBlock.TextProperty, "NoSignatureFound");
        Refresh();
    }
}
