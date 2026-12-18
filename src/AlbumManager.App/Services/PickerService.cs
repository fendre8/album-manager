using AlbumManager.Core.Persistence;
using Microsoft.UI;
using Microsoft.Windows.Storage.Pickers;

namespace AlbumManager.App.Services;

/// <summary>The Windows App SDK pickers, which work unpackaged with the owner window's id.</summary>
public sealed class PickerService
{
    public WindowId Owner { get; set; }

    /// <summary>A folder the user picks, or null when cancelled.</summary>
    public async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker(Owner) { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        var result = await picker.PickSingleFolderAsync();
        return result?.Path;
    }

    /// <summary>A project file the user picks, or null when cancelled.</summary>
    public async Task<string?> PickProjectFileAsync()
    {
        var picker = new FileOpenPicker(Owner) { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        picker.FileTypeFilter.Add(ProjectFile.Extension);
        var result = await picker.PickSingleFileAsync();
        return result?.Path;
    }
}
