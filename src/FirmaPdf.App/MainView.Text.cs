using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using FirmaPdf.Core.Drawing;
using FirmaPdf.Core.Pdf;

namespace FirmaPdf.App;

// Text options and colours: what applies to the next item and what edits the selected one.
public sealed partial class MainView
{
    private const string DefaultFont = "Arial";
    private const double DefaultFontSize = 12;

    private InkColor _markInk = InkColor.Blue;
    private Action? _placeAgain;
    private (FontMatch Font, double Size)? _documentFont;
    private bool _editingText;
    private bool _loadingPanel;

    private void SetUpTextPanel()
    {
        FontList.ItemTemplate = new FuncDataTemplate<string>((name, _) => new TextBlock
        {
            Text = name,
            FontFamily = name is null ? FontFamily.Default : new FontFamily(name),
        });
        TextInk.Ink = InkColor.Black;
        MarkInk.Ink = _markInk;
        _ = LoadFontListAsync();

        // It arrives late, also for the text that selecting an item has just written in the box.
        FillText.TextChanged += (_, _) =>
        {
            if (CurrentText().Text != Document.SelectedItem?.Text?.Text) ApplyText();
        };
        FontList.SelectionChanged += (_, _) => ApplyText();
        FontSizeBox.ValueChanged += (_, _) => ApplyText();
        BoldButton.IsCheckedChanged += (_, _) => ApplyText();
        ItalicButton.IsCheckedChanged += (_, _) => ApplyText();
        TextInk.InkPicked += _ => ApplyText();
        MarkInk.InkPicked += OnMarkInkPicked;
        FillText.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            if (_editingText) Document.Focus();
            else PlaceText();
        };
        PlaceTextButton.Click += (_, _) =>
        {
            if (_editingText) StartNewText();
            else PlaceText();
        };
        DocumentFontButton.Click += (_, _) =>
        {
            UseDocumentFont();
            ApplyText();
        };
        Document.SelectionChanged += ShowSelection;
    }

    private async Task LoadFontListAsync()
    {
        var families = await Task.Run(() => FontMatcher.InstalledFamilies);
        _loadingPanel = true;
        var current = FontList.SelectedItem as string;
        FontList.ItemsSource = families;
        FontList.SelectedItem = current ?? (families.Contains(DefaultFont) ? DefaultFont : families.FirstOrDefault());
        _loadingPanel = false;
    }

    /// <summary>Makes the font of the document the one used for new text.</summary>
    private async Task DetectFontAsync(byte[] pdf)
    {
        _documentFont = null;
        Localizer.Bind(DocumentFontInfo, TextBlock.TextProperty, "SearchingFont");
        DocumentFontButton.IsVisible = false;
        var (found, match) = await Task.Run(() =>
        {
            var font = DocumentFontDetector.Detect(pdf);
            return (font, font is null ? null : FontMatcher.Match(font.Name, FontMatcher.InstalledFamilies));
        });
        if (pdf != _pdf) return;

        if (found is null || match is null)
        {
            _documentFont = (new FontMatch(DefaultFont, false, false, false), DefaultFontSize);
            Localizer.Bind(DocumentFontInfo, TextBlock.TextProperty, "NoTextFound");
        }
        else
        {
            _documentFont = (match, found.Size);
            var original = found.Name[(found.Name.IndexOf('+') + 1)..];
            if (match.IsExact) Localizer.Bind(DocumentFontInfo, TextBlock.TextProperty, "DocumentFont", match.Family, found.Size);
            else Localizer.Bind(DocumentFontInfo, TextBlock.TextProperty, "SimilarFont", original, match.Family, found.Size);
            DocumentFontButton.IsVisible = true;
        }
        if (!_editingText) UseDocumentFont();
    }

    private void UseDocumentFont()
    {
        if (_documentFont is not { } font) return;
        _loadingPanel = true;
        FontList.ItemsSource ??= FontMatcher.InstalledFamilies;
        FontList.SelectedItem = font.Font.Family;
        FontSizeBox.Value = (decimal)font.Size;
        BoldButton.IsChecked = font.Font.Bold;
        ItalicButton.IsChecked = font.Font.Italic;
        _loadingPanel = false;
    }

    private TextSpec CurrentText() => new(
        (FillText.Text ?? "").Trim(),
        FontList.SelectedItem as string ?? DefaultFont,
        (double)(FontSizeBox.Value ?? (decimal)DefaultFontSize),
        BoldButton.IsChecked == true,
        ItalicButton.IsChecked == true,
        TextInk.Ink);

    // Any change in the panel goes to the selected text or to the one about to be placed.
    private void ApplyText()
    {
        if (_loadingPanel) return;
        if (_editingText) Document.UpdateSelectedText(CurrentText());
        else if (TextPanel.IsVisible) _placeAgain?.Invoke();
    }

    private void OnMarkInkPicked(InkColor ink)
    {
        if (Document.SelectedItem is not null)
        {
            Document.RecolorSelected(ink);
            return;
        }
        _markInk = ink;
        _placeAgain?.Invoke();
    }

    private void ToggleTextPanel()
    {
        Document.CancelPlacement();
        if (IsCompact && _textOpen)
        {
            CloseSheet();
            return;
        }
        // At the bottom, the text just placed or tapped can be changed by opening its panel.
        if (IsCompact && _editingText) OpenTextSheet();
        else if (_editingText || !TextPanel.IsVisible || IsCompact) StartNewText();
        else TextPanel.IsVisible = false;
        UpdateInkPanel();
    }

    private void StartNewText()
    {
        Document.ClearSelection();
        TextPanel.IsVisible = true;
        UpdateInkPanel();
        if (IsCompact) OpenTextSheet();
        FillText.Focus();
        // With a finger, the button takes the focus after its click.
        if (Device.IsTouch) Dispatcher.UIThread.Post(() => FillText.Focus());
    }

    private void PlaceText()
    {
        var text = CurrentText();
        if (TextOutliner.CreateLine(text) is not { } art) return;
        Place(_textTool, art, art.Width * text.Size / TextOutliner.FontSize, repeat: false, text);
        if (Document.IsPlacing) _placeAgain = PlaceText;
    }

    private void ShowSelection()
    {
        var text = Document.SelectedItem?.Text;
        _loadingPanel = true;
        if (text is not null)
        {
            TextPanel.IsVisible = true;
            // Rewriting the box while typing would move the cursor and drop trailing spaces.
            if ((FillText.Text ?? "").Trim() != text.Text) FillText.Text = text.Text;
            FontList.ItemsSource ??= FontMatcher.InstalledFamilies;
            FontList.SelectedItem = text.Family;
            FontSizeBox.Value = (decimal)text.Size;
            BoldButton.IsChecked = text.Bold;
            ItalicButton.IsChecked = text.Italic;
            TextInk.Ink = text.Ink;
        }
        else if (_editingText)
        {
            FillText.Text = "";
        }
        _loadingPanel = false;
        _editingText = text is not null;
        Localizer.Bind(TextHeading, TextBlock.TextProperty, _editingText ? "SelectedText" : "NewText");
        Localizer.Bind(PlaceTextButton, ContentProperty, _editingText ? "AddAnotherText" : "PlaceText");
        UpdateInkPanel();
    }

    private void UpdateInkPanel()
    {
        var item = Document.SelectedItem;
        var editing = item is not null && item.Text is null;
        if (editing) TextPanel.IsVisible = false;
        InkPanel.IsVisible = !TextPanel.IsVisible;
        Localizer.Bind(InkLabel, TextBlock.TextProperty, editing ? "ItemColor" : "MarksColor");
        MarkInk.Ink = editing ? item!.Artwork.GetInk() : _markInk;
    }
}
