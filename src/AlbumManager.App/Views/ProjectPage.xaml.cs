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

    private void OnToggleExcluded(object sender, RoutedEventArgs e) =>
        ViewModel.ToggleExcluded(Grid.SelectedItems.OfType<ImageTileViewModel>().ToList());
}
