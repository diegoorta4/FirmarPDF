using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace FirmaPdf.App;

// Sending the signed copy to another app, such as the mail or a chat.
public sealed partial class MainView
{
    /// <summary>Offers the other apps a saved file. Set where the system can do it; without it, the button just saves.</summary>
    public static Action<Uri>? Share { get; set; }

    /// <summary>Asks where to save the copy. The tests answer by themselves.</summary>
    internal Func<FilePickerSaveOptions, Task<IStorageFile?>> PickCopy { get; set; } = null!;

    /// <summary>What can be done with the signed copy.</summary>
    internal MenuFlyout SaveMenu { get; } = new() { Placement = PlacementMode.BottomEdgeAlignedRight };

    private void SetUpSaving()
    {
        PickCopy = options => _topLevel!.StorageProvider.SaveFilePickerAsync(options);
        AddOption("SaveCopy", share: false);
        AddOption("SaveAndShare", share: true);
        SaveButton.Click += async (_, _) =>
        {
            if (Share is null) await SaveAsync();
            else SaveMenu.ShowAt(SaveButton);
        };

        void AddOption(string key, bool share)
        {
            var item = new MenuItem { Padding = new Thickness(16, 12) };
            Localizer.Bind(item, MenuItem.HeaderProperty, key);
            item.Click += async (_, _) => await SaveAsync(share: share);
            SaveMenu.Items.Add(item);
        }
    }

    private void ShareCopy(IStorageFile file)
    {
        try
        {
            Share?.Invoke(file.Path);
        }
        catch (Exception e)
        {
            ShowStatus("ShareFailed", e.Message);
        }
    }
}
