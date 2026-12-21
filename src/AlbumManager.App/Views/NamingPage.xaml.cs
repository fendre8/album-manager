using AlbumManager.App.ViewModels;
using AlbumManager.Core.Import;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace AlbumManager.App.Views;

/// <summary>Dates and output names of the exported images (#19, REQ-NAME-02..05).</summary>
public sealed partial class NamingPage : Page
{
    public NamingPage()
    {
        var project = App.Current.Services.Shell.Project ?? throw new InvalidOperationException("No project is open.");
        // Not cached: each visit plans the names from the project as it is now.
        ViewModel = new NamingViewModel(project, App.Current.Services.Localizer, App.Current.Services.Thumbnails);
        InitializeComponent();
        Unloaded += (_, _) => ViewModel.Detach();
        Loaded += (_, _) => SelectFromGrid();
    }

    public NamingViewModel ViewModel { get; }

    // Opened from the review grid's selection (#61): the same images are selected here, in
    // ranges, so a large selection does not reload the editor once per row.
    private void SelectFromGrid()
    {
        var project = ViewModel.Project;
        if (project.NamingSelection is not { } files)
        {
            return;
        }
        project.NamingSelection = null;
        var wanted = new HashSet<string>(files, SourcePath.Comparer);
        var indices = ViewModel.Rows.Select((row, index) => (row, index)).Where(x => wanted.Contains(x.row.File)).Select(x => x.index).ToList();
        int start = 0;
        for (int k = 1; k <= indices.Count; k++)
        {
            if (k == indices.Count || indices[k] != indices[k - 1] + 1)
            {
                List.SelectRange(new ItemIndexRange(indices[start], (uint)(k - start)));
                start = k;
            }
        }
        if (indices.Count > 0)
        {
            List.ScrollIntoView(ViewModel.Rows[indices[0]]);
            List.Focus(FocusState.Programmatic);
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.Select(List.SelectedItems.OfType<NameRowViewModel>().ToList());

    // Thumbnails are loaded only for the rows that are shown, as in the review grid.
    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (!args.InRecycleQueue && args.Item is NameRowViewModel row)
        {
            _ = row.LoadThumbnailAsync();
        }
    }

    // ---- The large view (#46) ----

    // Space opens the focused (or first selected) image large; Space alone, so Ctrl+Space still selects.
    private void OnListPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Space && !IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Shift)
            && ((FocusManager.GetFocusedElement(XamlRoot) as ListViewItem)?.Content as NameRowViewModel ?? List.SelectedItem as NameRowViewModel) is { } row)
        {
            OpenViewer(row);
            e.Handled = true;
        }
    }

    private void OnListDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is NameRowViewModel row)
        {
            OpenViewer(row);
            e.Handled = true;
        }
    }

    private void OnPreviewClick(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItems.OfType<NameRowViewModel>().FirstOrDefault() is { } row)
        {
            OpenViewer(row);
        }
    }

    private void OpenViewer(NameRowViewModel row)
    {
        // One row selected, so the editor panel matches the image shown.
        if (List.SelectedItems.Count != 1 || List.SelectedItem != row)
        {
            List.SelectedItem = row;
        }
        ViewModel.OpenViewer(row);
        // After the layout, so the button is visible and can take the focus.
        DispatcherQueue.TryEnqueue(() => ViewerCloseButton.Focus(FocusState.Programmatic));
    }

    private void CloseViewer()
    {
        var row = ViewModel.ViewerRow;
        ViewModel.CloseViewer();
        if (row is not null)
        {
            List.ScrollIntoView(row);
            DispatcherQueue.TryEnqueue(() => (List.ContainerFromItem(row) as ListViewItem)?.Focus(FocusState.Keyboard));
        }
    }

    private void StepViewer(int delta)
    {
        if (ViewModel.StepViewer(delta) is { } row)
        {
            List.SelectedItem = row;
            List.ScrollIntoView(row);
        }
    }

    // Before the buttons see them, so the arrows step and Space closes wherever the focus is.
    private void OnViewerPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Escape:
            case VirtualKey.Space:
                CloseViewer();
                break;
            case VirtualKey.Left:
            case VirtualKey.Up:
            case VirtualKey.PageUp:
                StepViewer(-1);
                break;
            case VirtualKey.Right:
            case VirtualKey.Down:
            case VirtualKey.PageDown:
                StepViewer(1);
                break;
            case VirtualKey.Home:
                StepViewer(-ViewModel.Rows.Count);
                break;
            case VirtualKey.End:
                StepViewer(ViewModel.Rows.Count);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    // A click on the background (not on the image or a button) closes the view.
    private void OnViewerTapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Viewer))
        {
            CloseViewer();
        }
    }

    private void OnViewerCloseClick(object sender, RoutedEventArgs e) => CloseViewer();

    private void OnViewerPreviousClick(object sender, RoutedEventArgs e) => StepViewer(-1);

    private void OnViewerNextClick(object sender, RoutedEventArgs e) => StepViewer(1);

    private static bool IsDown(VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private void OnTimeKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            ViewModel.SetDateCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnNameKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            ViewModel.SetNameCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnOffsetKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && sender is TextBox { Tag: CameraClockViewModel camera } box)
        {
            // The TwoWay binding writes on LostFocus; take the text as it is now.
            camera.OffsetText = box.Text;
            camera.Commit();
            e.Handled = true;
        }
    }

    private void OnOffsetLostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { Tag: CameraClockViewModel camera } box)
        {
            camera.OffsetText = box.Text;
            camera.Commit();
        }
    }
}
