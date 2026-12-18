using AlbumManager.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace AlbumManager.App.Views;

/// <summary>The open project: analysis progress, problem files and the review grid (REQ-CROP-09).</summary>
public sealed partial class ProjectPage : Page
{
    public ProjectPage()
    {
        ViewModel = App.Current.Services.Shell.Project
            ?? throw new InvalidOperationException("No project is open.");
        InitializeComponent();
    }

    public ProjectViewModel ViewModel { get; }

    // Thumbnails load only for tiles that are realized, so 1500 images do not mean 1500 decodes.
    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not ImageTileViewModel tile)
        {
            return;
        }
        AutomationProperties.SetName(args.ItemContainer, tile.AccessibleName);
        _ = tile.LoadThumbnailAsync();
    }

    // Enter or a double click opens the crop editor on the focused image (REQ-CROP-09).
    private void OnGridDoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ImageTileViewModel tile)
        {
            OpenEditor(tile);
        }
    }

    private void OnGridKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter && (e.OriginalSource as FrameworkElement)?.DataContext is ImageTileViewModel tile)
        {
            OpenEditor(tile);
            e.Handled = true;
        }
    }

    private void OpenEditor(ImageTileViewModel tile) =>
        Frame.Navigate(typeof(CropEditorPage), new CropEditorArgs(ViewModel.Tiles.Select(t => t.File).ToList(), tile.File));

    private void OnToggleExcluded(object sender, RoutedEventArgs e) =>
        ViewModel.ToggleExcluded(Grid.SelectedItems.OfType<ImageTileViewModel>().ToList());
}
