using Avalonia;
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
    private const double TabsHeight = 300;
    private const double NarrowTabsHeight = 380;
    private const double PhotoTabsHeight = 600;
    private const double MinTabsHeight = 150;
    /// <summary>Below this width the buttons take two rows and the result goes under the photo.</summary>
    private const double NarrowWidth = 560;
    /// <summary>Below this height, as in a phone on its side, only what is needed to sign is left.</summary>
    private const double LowHeight = 480;

    private static readonly string[] FontNames = ["GreatVibes", "Sacramento", "Allura", "MrDafoe"];

    private static readonly Lazy<SKTypeface[]> Typefaces = new(() =>
        [.. FontNames.Select(name =>
        {
            using var stream = AssetLoader.Open(new Uri($"avares://FirmaPdf.App/Assets/Fonts/{name}-Regular.ttf"));
            return SKTypeface.FromStream(stream);
        })]);

    private readonly TaskCompletionSource<Artwork?> _result = new();
    private readonly ArtworkView[] _styles;
    private PhotoSignature? _photo;
    private bool _extracting;
    private bool _extractAgain;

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
        Cropper.CropChanged += async () => await ExtractImageAsync();
        Sensitivity.ValueChanged += async (_, _) => await ExtractImageAsync();
        NameBox.TextChanged += (_, _) => UpdateStyles();
        StyleList.SelectionChanged += (_, _) => Refresh();
        Tabs.SelectionChanged += (_, _) =>
        {
            InvalidateMeasure();
            Refresh();
        };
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

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _photo?.Dispose();
        _photo = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Adapt(availableSize);
        return base.MeasureOverride(availableSize);
    }

    // Fits the dialog in the room there is, which changes when the phone is turned or its keyboard opens.
    private void Adapt(Size room)
    {
        var (narrow, low) = (room.Width < NarrowWidth, room.Height < LowHeight);
        Heading.IsVisible = !low;
        Frame.Padding = new Thickness(narrow || low ? 14 : 24);
        foreach (var style in _styles) style.Width = narrow ? 125 : 220;
        Sensitivity.Width = narrow ? 110 : 200;

        ImageEditor.ColumnDefinitions[1].Width = new GridLength(narrow ? 0 : 200);
        ImageEditor.ColumnSpacing = narrow ? 0 : 12;
        ColorLabel.IsVisible = SensitivityLabel.IsVisible = ResultTitle.IsVisible = SensitivityHint.IsVisible = !narrow;
        Grid.SetRowSpan(CropperFrame, narrow ? 1 : 2);
        Grid.SetRow(ResultFrame, narrow ? 2 : 1);
        Grid.SetColumn(ResultFrame, narrow ? 0 : 1);
        ResultFrame.Height = narrow ? 80 : double.NaN;

        // A photo gets all the room there is, because the signature may be a small part of it.
        var wanted = Tabs.SelectedIndex == 1 && _photo is not null ? PhotoTabsHeight : narrow ? NarrowTabsHeight : TabsHeight;
        var around = Frame.Padding.Top * 2 + (low ? 50 : 92);
        Tabs.Height = Math.Clamp(room.Height - around, MinTabsHeight, wanted);
    }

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
            await LoadImageAsync(buffer.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Localizer.Bind(ImageHint, TextBlock.TextProperty, "ImageReadFailed", e.Message);
            ShowImage(null);
        }
    }

    /// <summary>Starts working with a photo, all of it selected.</summary>
    internal async Task LoadImageAsync(byte[] image)
    {
        var (photo, preview) = await Task.Run(() =>
        {
            var opened = PhotoSignature.Open(image);
            return (opened, opened?.Preview());
        });
        if (photo is null || preview is null)
        {
            Localizer.Bind(ImageHint, TextBlock.TextProperty, "NoSignatureFound");
            ShowImage(null);
            return;
        }
        Cropper.Show(preview);
        ShowImage(photo);
        await ExtractImageAsync();
    }

    private void ShowImage(PhotoSignature? photo)
    {
        _photo?.Dispose();
        _photo = photo;
        ImagePreview.Artwork = null;
        ImageEditor.IsVisible = photo is not null;
        ImageEmpty.IsVisible = photo is null;
        InvalidateMeasure();
        Refresh();
    }

    private async Task ExtractImageAsync()
    {
        if (_photo is null) return;
        // Until it finishes, the result on screen is not what would be saved.
        if (Tabs.SelectedIndex == 1) SaveButton.IsEnabled = false;
        // Moving the slider asks for dozens of results: one is worked out at a time, and then the latest.
        _extractAgain = true;
        if (_extracting) return;
        _extracting = true;
        while (_extractAgain && _photo is { } photo)
        {
            _extractAgain = false;
            var (ink, sensitivity, crop) = (Ink, Sensitivity.Value, Cropper.Crop);
            var art = await Task.Run(() => photo.Extract(ink, sensitivity, crop));
            if (photo != _photo) continue;
            ImagePreview.Artwork = art;
            NoInkText.IsVisible = art is null;
        }
        _extracting = false;
        Refresh();
    }
}
