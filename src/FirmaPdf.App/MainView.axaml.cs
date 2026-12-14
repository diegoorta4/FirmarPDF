using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using FirmaPdf.App.Controls;
using FirmaPdf.Core.Drawing;
using FirmaPdf.Core.Pdf;
using FirmaPdf.Core.Signing;
using FirmaPdf.Core.Storage;
using PdfSharp.Pdf.IO;

namespace FirmaPdf.App;

/// <summary>The whole interface: signing panel, document and dialogs.</summary>
public sealed partial class MainView : UserControl
{
    private const double SignatureWidth = 150;
    private const double InitialsWidth = 55;

    private static FilePickerFileType PdfFiles => new(Localizer.T("PdfDocuments"))
    {
        Patterns = ["*.pdf"],
        MimeTypes = ["application/pdf"],
    };

    private readonly SignatureStore _store;
    private readonly SettingsStore _settings;
    private SavedSignatures _saved;
    private byte[]? _pdf;
    private string? _path;
    private string _name = "";
    private Button _textTool = null!;
    private Action? _cancelDialog;
    private TopLevel? _topLevel;

    public MainView() : this(AppFolder.Default) { }

    /// <param name="folder">Where the signatures and the settings are kept.</param>
    /// <param name="protector">What encrypts the signatures. Windows, if it is not given.</param>
    public MainView(string folder, ISecretProtector? protector = null)
    {
        _settings = new SettingsStore(folder);
        Localizer.Instance.Use(_settings.Load().Language);
        InitializeComponent();
        _store = new SignatureStore(folder, protector);
        _saved = _store.Load();
        Document.Scroller = Scroller;

        OpenButton.Click += async (_, _) => await ChoosePdfAsync();
        WelcomeOpenButton.Click += async (_, _) => await ChoosePdfAsync();
        SetUpSaving();
        CertificateButton.Click += async (_, _) => await SignWithCertificateAsync();
        ZoomInButton.Click += (_, _) => SetZoom(Document.Zoom * 1.2);
        ZoomOutButton.Click += (_, _) => SetZoom(Document.Zoom / 1.2);
        FitButton.Click += (_, _) => FitWidth();
        Document.ItemsChanged += () =>
        {
            HasUnsavedChanges = Document.HasItems;
            SaveButton.IsEnabled = Document.HasItems;
        };
        Document.PlacementEnded += () =>
        {
            Activate(_selectTool);
            _placeAgain = null;
            ShowStatus("MoveHint");
        };
        Document.RenderFailed += (page, error) => ShowStatus("PageFailed", page, error);
        Scroller.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = DroppedPdf(e) is null ? DragDropEffects.None : DragDropEffects.Copy);
        AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            if (DroppedPdf(e) is { } file) await OpenFileAsync(file);
        });

        ShowLanguages();
        SetUpTextPanel();
        BuildTools();
        SetUpEditing();
        BuildSignatures();
        SetUpCompact();
    }

    /// <summary>Whether something was placed and not saved yet.</summary>
    public bool HasUnsavedChanges { get; private set; }

    public Task OpenPathAsync(string path) =>
        OpenAsync(Path.GetFileName(path), Path.GetFullPath(path), () => File.ReadAllBytesAsync(path));

    /// <summary>Asks before losing placed items that were not saved.</summary>
    public async Task<bool> ConfirmDiscardAsync() =>
        !HasUnsavedChanges || await AskAsync(
            "UnsavedTitle", "UnsavedText", "Discard");

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is null) return;
        _topLevel.AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Bubble);
        _topLevel.BackRequested += OnBackRequested;
        _topLevel.AddHandler(PointerPressedEvent, OnTouchStarted, RoutingStrategies.Tunnel, handledEventsToo: true);
        _topLevel.AddHandler(PointerReleasedEvent, OnTouchEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        if (_topLevel.InputPane is { } keyboard) keyboard.StateChanged += OnKeyboardChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_topLevel is not null)
        {
            _topLevel.RemoveHandler(KeyDownEvent, OnShortcut);
            _topLevel.BackRequested -= OnBackRequested;
            _topLevel.RemoveHandler(PointerPressedEvent, OnTouchStarted);
            _topLevel.RemoveHandler(PointerReleasedEvent, OnTouchEnded);
            if (_topLevel.InputPane is { } keyboard) keyboard.StateChanged -= OnKeyboardChanged;
        }
        base.OnDetachedFromVisualTree(e);
    }

    private static IStorageFile? DroppedPdf(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>()
            .FirstOrDefault(f => f.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));

    private async void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (Overlay.IsVisible)
        {
            if (e.Key == Key.Escape) _cancelDialog?.Invoke();
            return;
        }
        if (e.Source is TextBox && e.Key != Key.Escape && e.KeyModifiers == KeyModifiers.None) return;
        if (e.Source is not TextBox && EditWithKey(e.Key, e.KeyModifiers))
        {
            e.Handled = true;
            return;
        }
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.Escape:
                Document.CancelPlacement();
                Document.ClearSelection();
                break;
            case Key.O when ctrl: await ChoosePdfAsync(); break;
            case Key.S when ctrl && SaveButton.IsEnabled: await SaveAsync(); break;
            case Key.OemPlus or Key.Add when ctrl: SetZoom(Document.Zoom * 1.2); break;
            case Key.OemMinus or Key.Subtract when ctrl: SetZoom(Document.Zoom / 1.2); break;
        }
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        e.Handled = true;
        SetZoom(Document.Zoom * (e.Delta.Y > 0 ? 1.1 : 1 / 1.1));
    }

    private void SetZoom(double zoom)
    {
        Document.SetZoom(zoom);
        ZoomText.Text = $"{Document.Zoom * 100:0} %";
    }

    private void FitWidth()
    {
        Document.FitWidth();
        ZoomText.Text = $"{Document.Zoom * 100:0} %";
    }

    private void ShowLanguages()
    {
        var localizer = Localizer.Instance;
        var name = localizer.Languages.First(l => l.Code == localizer.Current).Name;
        LanguageButton.Content = _shortBar ? "🌐" : "🌐 " + name;
        var menu = new MenuFlyout();
        foreach (var language in localizer.Languages)
        {
            var item = new MenuItem
            {
                Header = language.Name,
                Icon = language.Code == localizer.Current ? new TextBlock { Text = "✓" } : null,
            };
            item.Click += (_, _) => ChooseLanguage(language.Code);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var about = new MenuItem();
        Localizer.Bind(about, MenuItem.HeaderProperty, "About");
        about.Click += async (_, _) =>
        {
            var dialog = new AboutDialog();
            await ShowOverlayAsync(dialog, dialog.Result, dialog.Close);
        };
        menu.Items.Add(about);
        LanguageButton.Flyout = menu;
    }

    private void ChooseLanguage(string code)
    {
        Localizer.Instance.Use(code);
        ShowLanguages();
        try
        {
            _settings.Save(_settings.Load() with { Language = code });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowStatus("SaveFailed", e.Message);
        }
    }

    // Opening and saving ------------------------------------------------------------------------

    private async Task ChoosePdfAsync()
    {
        if (_topLevel is null) return;
        var files = await _topLevel.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions { Title = Localizer.T("OpenPdf"), FileTypeFilter = [PdfFiles] });
        if (files.Count > 0) await OpenFileAsync(files[0]);
    }

    private Task OpenFileAsync(IStorageFile file) => OpenAsync(file.Name, file.TryGetLocalPath(), async () =>
    {
        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    });

    private async Task OpenAsync(string name, string? path, Func<Task<byte[]>> read)
    {
        if (Overlay.IsVisible || !await ConfirmDiscardAsync()) return;
        try
        {
            var pdf = await read();
            var sizes = await Task.Run(() => PdfPageRenderer.GetPageSizes(pdf));
            if (sizes.Count == 0) throw new InvalidDataException(Localizer.T("NoPages"));
            (_pdf, _path, _name) = (pdf, path, name);
            HasUnsavedChanges = false;
            SaveButton.IsEnabled = false;
            Welcome.IsVisible = false;
            ZoomBar.IsEnabled = true;
            FileName.Text = name;
            Document.Load(pdf, sizes);
            CloseSheet();
            Scroller.UpdateLayout();
            FitWidth();
            ShowStatus(sizes.Count == 1 ? "OnePage" : "Pages", sizes.Count);
            _ = DetectFontAsync(pdf);
        }
        catch (Exception e)
        {
            ShowStatus("OpenFailed", name, e.Message);
            return;
        }
        if (PdfStamper.HasDigitalSignature(_pdf))
            ShowStatus("AlreadySigned");
    }

    private async Task SaveAsync(X509Certificate2? certificate = null, bool share = false)
    {
        if (_topLevel is null) return;
        var file = await PickCopy(new FilePickerSaveOptions
        {
            Title = Localizer.T("SaveCopy"),
            // Android adds the extension by itself, even if the name already has it.
            SuggestedFileName = Path.GetFileNameWithoutExtension(_name) + Localizer.T("SignedSuffix") + (Device.IsAndroid ? "" : ".pdf"),
            SuggestedStartLocation = _path is null
                ? null
                : await _topLevel.StorageProvider.TryGetFolderFromPathAsync(Path.GetDirectoryName(_path)!),
            DefaultExtension = "pdf",
            FileTypeChoices = [PdfFiles],
            ShowOverwritePrompt = true,
        });
        if (file is null) return;

        var target = file.TryGetLocalPath();
        if (target is not null && string.Equals(target, _path, StringComparison.OrdinalIgnoreCase))
        {
            ShowStatus("PickOtherName");
            return;
        }

        var isSaved = await WriteCopyAsync(target ?? file.Name, async signed =>
        {
            if (target is not null)
            {
                await File.WriteAllBytesAsync(target, signed);
            }
            else
            {
                await using var stream = await file.OpenWriteAsync();
                await stream.WriteAsync(signed);
            }
        }, certificate);
        if (isSaved && share) ShareCopy(file);
    }

    /// <summary>Draws what was placed into a copy, signs it if there is a certificate and writes it.</summary>
    /// <returns>Whether it was written.</returns>
    internal async Task<bool> WriteCopyAsync(string name, Func<byte[], Task> write, X509Certificate2? certificate = null)
    {
        if (_pdf is not { } pdf) return false;
        // The PIN dialog may stay open for a while: nothing can be changed or signed twice meanwhile.
        IsEnabled = certificate is null;
        try
        {
            var items = Document.GetPlacedItems();
            var window = certificate is null ? 0 : _topLevel?.TryGetPlatformHandle()?.Handle ?? 0;
            if (certificate is not null) ShowStatus("Signing");
            var signed = await Task.Run(() =>
            {
                var copy = items.Count == 0 ? pdf : PdfStamper.Stamp(pdf, items);
                return certificate is null ? copy : PdfCertificateSigner.Sign(copy, certificate, window);
            });
            await write(signed);
            HasUnsavedChanges = false;
            ShowStatus(certificate is null ? "CopySaved" : "SignedCopySaved", name);
            return true;
        }
        catch (OperationCanceledException)
        {
            ShowStatus("SigningCancelled");
        }
        catch (CryptographicException e)
        {
            ShowStatus("SigningFailed", e.Message);
        }
        catch (PdfReaderException e)
        {
            ShowStatus("Protected", e.Message);
        }
        catch (Exception e)
        {
            ShowStatus("SaveFailed", e.Message);
        }
        finally
        {
            IsEnabled = true;
        }
        return false;
    }

    // Signing panel -----------------------------------------------------------------------------

    private void BuildTools()
    {
        _selectTool = new Button { Content = Icon(ArrowIcon) };
        AddTool(_selectTool, "SelectTool", UseSelectTool);
        _textTool = new Button { Content = "A", FontWeight = FontWeight.Bold, Padding = default };
        AddTool(_textTool, "Text", ToggleTextPanel);
        AddMark(MarkKind.Cross, "Cross", 11);
        AddMark(MarkKind.Check, "Check", 13);
        AddMark(MarkKind.Dot, "Dot", 7);
        AddMark(MarkKind.Box, "Box", 60);
        AddMark(MarkKind.Line, "Line", 110);
        Activate(_selectTool);

        void AddMark(MarkKind kind, string tip, double width)
        {
            var icon = new ArtworkView
            {
                Artwork = Marks.Create(kind, InkColor.Black),
                BrushOverride = Brushes.White,
                Width = 18,
                Height = kind == MarkKind.Dot ? 9 : 16,
            };
            var button = new Button { Content = icon };
            AddTool(button, tip, () =>
            {
                if (button.Classes.Contains("active")) Document.CancelPlacement();
                else PlaceMark();
            });

            void PlaceMark()
            {
                Document.ClearSelection();
                TextPanel.IsVisible = false;
                UpdateInkPanel();
                Place(button, Marks.Create(kind, _markInk), width, repeat: true);
                if (Document.IsPlacing) _placeAgain = PlaceMark;
            }
        }

        void AddTool(Button button, string tip, Action action)
        {
            button.Classes.Add("tool");
            Localizer.Bind(button, ToolTip.TipProperty, tip);
            button.Click += (_, _) => action();
            Tools.Children.Add(button);
        }
    }

    private void BuildSignatures()
    {
        Signatures.Children.Clear();
        AddSlot(_saved.Signature, "AddSignature", "CreateSignature", SignatureWidth, 64, art => _saved with { Signature = art });
        AddSlot(_saved.Initials, "AddInitials", "CreateInitials", InitialsWidth, 48, art => _saved with { Initials = art });

        void AddSlot(Artwork? art, string emptyText, string heading, double width, double height, Func<Artwork?, SavedSignatures> update)
        {
            if (art is null)
            {
                var add = new Button
                {
                    Height = 44,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                };
                Localizer.Bind(add, ContentProperty, emptyText);
                add.Click += async (_, _) => await CreateAsync();
                Signatures.Children.Add(add);
                return;
            }

            var saved = art;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), ColumnSpacing = 4 };
            var preview = new ArtworkView { Artwork = art, Height = height - 16 };
            var use = new Button
            {
                Content = preview,
                Height = height,
                Padding = new Thickness(8),
                Background = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            // Fluent darkens buttons under the pointer; the signature needs its white paper.
            use.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Color.Parse("#E4EDFB"));
            use.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Color.Parse("#C9DCF7"));
            Localizer.Bind(use, ToolTip.TipProperty, "PlaceInDocument");
            use.Click += (_, _) => Place(null, art, width, repeat: false);
            var color = new ColorButton { Ink = art.GetInk(), Height = height };
            color.InkPicked += ink => preview.Artwork = art = art.WithInk(ink);
            // Saved once the palette closes: the custom picker reports every step of the mouse.
            color.Flyout!.Closed += (_, _) =>
            {
                if (!ReferenceEquals(saved, art)) SaveSignatures(update(art));
            };
            var edit = new Button { Content = "✎", Height = height };
            Localizer.Bind(edit, ToolTip.TipProperty, "CreateAnother");
            edit.Click += async (_, _) => await CreateAsync();
            var remove = new Button { Content = "✕", Height = height };
            Localizer.Bind(remove, ToolTip.TipProperty, "Delete");
            remove.Click += (_, _) => SaveSignatures(update(null));
            Grid.SetColumn(color, 1);
            Grid.SetColumn(edit, 2);
            Grid.SetColumn(remove, 3);
            row.Children.AddRange([use, color, edit, remove]);
            Signatures.Children.Add(row);

            async Task CreateAsync()
            {
                var dialog = new SignatureDialog(heading);
                var created = await ShowOverlayAsync(dialog, dialog.Result, dialog.Cancel);
                if (created is null) return;
                SaveSignatures(update(created));
                if (_pdf is not null) Place(null, created, width, repeat: false);
            }
        }
    }

    private void SaveSignatures(SavedSignatures signatures)
    {
        _saved = signatures;
        BuildSignatures();
        try
        {
            _store.Save(signatures);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            ShowStatus("SignatureNotSaved", e.Message);
        }
    }

    private void Place(Button? tool, Artwork art, double width, bool repeat, TextSpec? text = null)
    {
        if (_pdf is null)
        {
            ShowStatus("OpenFirst");
            return;
        }
        Document.BeginPlacement(art, width, repeat, text);
        CloseSheet();
        Activate(tool);
        ShowStatus(repeat
            ? "ClickMany"
            : "ClickOnce");
    }

    private void Activate(Button? tool)
    {
        foreach (var child in Tools.Children) child.Classes.Set("active", ReferenceEquals(child, tool));
    }

    // Dialogs -----------------------------------------------------------------------------------

    private async Task<bool> AskAsync(string title, string message, string accept)
    {
        var answer = new TaskCompletionSource<bool>();
        var yes = new Button { Content = Localizer.T(accept), Classes = { "primary" } };
        var no = new Button { Content = Localizer.T("Cancel"), Padding = new Thickness(18, 8) };
        yes.Click += (_, _) => answer.TrySetResult(true);
        no.Click += (_, _) => answer.TrySetResult(false);
        return await ShowOverlayAsync(new Border
        {
            Width = 420,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.Parse("#2B2B2B")),
            Child = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = Localizer.T(title), FontSize = 18, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = Localizer.T(message), TextWrapping = TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { no, yes },
                    },
                },
            },
        }, answer.Task, () => answer.TrySetResult(false));
    }

    private async Task<T> ShowOverlayAsync<T>(Control content, Task<T> result, Action cancel)
    {
        _cancelDialog = cancel;
        // As wide as it asks for, or less if it doesn't fit.
        content.MaxWidth = content.Width;
        content.Width = double.NaN;
        content.Margin = new Thickness(12);
        content.VerticalAlignment = VerticalAlignment.Center;
        Overlay.Children.Add(content);
        Overlay.IsVisible = true;
        try
        {
            return await result;
        }
        finally
        {
            Overlay.IsVisible = false;
            Overlay.Children.Clear();
        }
    }

    private void ShowStatus(string key, params object[] args) =>
        Localizer.Bind(Status, TextBlock.TextProperty, key, args);
}
