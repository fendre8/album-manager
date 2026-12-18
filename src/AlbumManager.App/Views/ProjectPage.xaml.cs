using AlbumManager.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace AlbumManager.App.Views;

/// <summary>The open project: analysis progress, problem files and the review grid (REQ-CROP-09).</summary>
public sealed partial class ProjectPage : Page
{
    public ProjectPage()
    {
        ViewModel = CurrentProject();
        InitializeComponent();
        // The GridView handles Enter itself (and marks it handled), so a plain KeyDown never sees it.
        Grid.AddHandler(KeyDownEvent, new KeyEventHandler(OnGridKeyDown), handledEventsToo: true);
    }

    public ProjectViewModel ViewModel { get; private set; }

    private static ProjectViewModel CurrentProject() =>
        App.Current.Services.Shell.Project ?? throw new InvalidOperationException("No project is open.");

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        // The page is cached (NavigationCacheMode=Required) so the grid keeps its scroll and
        // selection across the editor; when another project was opened meanwhile, show that one.
        var current = CurrentProject();
        if (!ReferenceEquals(current, ViewModel))
        {
            ViewModel = current;
            Bindings.Update();
            // Swapping the combo boxes' items writes null back through the TwoWay selection.
            ViewModel.SelectedFilter ??= ViewModel.Filters[0];
            ViewModel.SelectedCategory ??= ViewModel.Categories[0];
        }
        else if (e.NavigationMode == NavigationMode.Back)
        {
            FocusSelectedTile();
        }
    }

    // Back from the editor: select the image it showed last (Page Up/Down may have moved on),
    // and give it focus so X, Enter and the arrows act on the grid again.
    private void FocusSelectedTile()
    {
        var last = ViewModel.Tiles.FirstOrDefault(t => t.File == ViewModel.LastEditedFile);
        if (last is not null && !Grid.SelectedItems.Contains(last))
        {
            Grid.SelectedItem = last;
            Grid.ScrollIntoView(last);
        }
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if ((last ?? Grid.SelectedItem) is { } item && Grid.ContainerFromItem(item) is GridViewItem container)
            {
                container.Focus(FocusState.Programmatic);
            }
            else
            {
                Grid.Focus(FocusState.Programmatic);
            }
        });
    }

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
        if (e.Key == Windows.System.VirtualKey.Enter
            && ((e.OriginalSource as FrameworkElement)?.DataContext as ImageTileViewModel ?? Grid.SelectedItem as ImageTileViewModel) is { } tile)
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
