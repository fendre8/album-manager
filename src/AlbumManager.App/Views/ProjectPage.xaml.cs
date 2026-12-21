using AlbumManager.App.ViewModels;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace AlbumManager.App.Views;

/// <summary>
/// The open project: analysis progress, problem files and the review grid (REQ-CROP-09), with
/// batch actions on the grid's selection (#61).
/// </summary>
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
        // A held key does not repeat an action (or open a dialog twice).
        else if (!e.KeyStatus.WasKeyDown && BatchKey(e.Key) is { } action)
        {
            action();
            e.Handled = true;
        }
    }

    // The keys of the batch actions, while the grid has the focus, so typing in the filters is
    // never taken. X (exclude / include) is the button's accelerator and works on the whole page.
    private Action? BatchKey(VirtualKey key)
    {
        if (IsDown(VirtualKey.Menu))
        {
            return null;
        }
        bool ctrl = IsDown(VirtualKey.Control);
        bool shift = IsDown(VirtualKey.Shift);
        return (key, ctrl, shift) switch
        {
            (VirtualKey.C, false, false) => () => ViewModel.SetFit(Selected(), FitMode.Crop),
            (VirtualKey.P, false, false) => () => ViewModel.SetFit(Selected(), FitMode.Pad),
            (VirtualKey.Number0, true, false) => () => ViewModel.ResetCrop(Selected()),
            (VirtualKey.L, true, false) => () => ViewModel.Rotate(Selected(), -90),
            (VirtualKey.R, true, false) => () => ViewModel.Rotate(Selected(), 90),
            (VirtualKey.D, false, false) => () => _ = SetDateAsync(),
            (VirtualKey.D, false, true) => () => _ = ShiftDatesAsync(),
            (VirtualKey.N, false, false) => OpenNaming,
            (VirtualKey.U, false, false) => CompareDuplicates,
            _ => null,
        };
    }

    private static bool IsDown(VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private void OpenEditor(ImageTileViewModel tile) =>
        Frame.Navigate(typeof(CropEditorPage), new CropEditorArgs(ViewModel.Tiles.Select(t => t.File).ToList(), tile.File));

    private void OnToggleExcluded(object sender, RoutedEventArgs e) => ViewModel.ToggleExcluded(Selected());

    // ---- Batch actions on the selection (#61) ----

    private List<ImageTileViewModel> Selected() => Grid.SelectedItems.OfType<ImageTileViewModel>().ToList();

    private void OnGridSelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.SetSelection(Grid.SelectedItems.Count);

    // A right click (or the menu key) on an image that is not selected selects it alone, as in
    // File Explorer, so the menu acts on what was clicked.
    private void OnGridContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if ((args.OriginalSource as FrameworkElement)?.DataContext is ImageTileViewModel tile && !Grid.SelectedItems.Contains(tile))
        {
            Grid.SelectedItem = tile;
        }
    }

    private void OnBatchMenuOpening(object sender, object e)
    {
        bool any = Grid.SelectedItems.Count > 0;
        foreach (var item in ((MenuFlyout)sender).Items.OfType<MenuFlyoutItem>())
        {
            item.IsEnabled = any;
        }
        CompareDuplicatesItem.IsEnabled = DuplicateTarget() is not null;
    }

    private void OnBatchCrop(object sender, RoutedEventArgs e) => ViewModel.SetFit(Selected(), FitMode.Crop);

    private void OnBatchPad(object sender, RoutedEventArgs e) => ViewModel.SetFit(Selected(), FitMode.Pad);

    private void OnBatchReset(object sender, RoutedEventArgs e) => ViewModel.ResetCrop(Selected());

    private void OnBatchRotateLeft(object sender, RoutedEventArgs e) => ViewModel.Rotate(Selected(), -90);

    private void OnBatchRotateRight(object sender, RoutedEventArgs e) => ViewModel.Rotate(Selected(), 90);

    private void OnBatchSetDate(object sender, RoutedEventArgs e) => _ = SetDateAsync();

    private void OnBatchShiftDates(object sender, RoutedEventArgs e) => _ = ShiftDatesAsync();

    private void OnBatchOpenNaming(object sender, RoutedEventArgs e) => OpenNaming();

    // The naming view's date editor (REQ-NAME-04) in a dialog: a day, and optionally a time.
    private async Task SetDateAsync()
    {
        var tiles = Selected();
        if (tiles.Count == 0)
        {
            return;
        }
        var l = App.Current.Services.Localizer;
        var common = ViewModel.CommonDate(tiles);
        var day = new CalendarDatePicker
        {
            Header = l.Get("BatchDate_Day"),
            PlaceholderText = l.Get("BatchDate_Day"),
            Width = 200,
            // Midnight in the local zone, so the picker shows the same day wherever the user is.
            Date = common is null ? null : new DateTimeOffset(common.Local.Date, TimeZoneInfo.Local.GetUtcOffset(common.Local.Date)),
        };
        var time = new TextBox
        {
            Header = l.Get("BatchDate_Time"),
            PlaceholderText = l.Get("BatchDate_TimePlaceholder"),
            Width = 200,
            Text = common is null ? "" : ManualDate.TimeText(common),
        };
        var error = ErrorText();
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = l.Format("BatchDate_Title", tiles.Count),
            Content = new StackPanel
            {
                Spacing = 12,
                Children = { day, time, new TextBlock { Text = l.Get("BatchDate_Hint"), TextWrapping = TextWrapping.Wrap }, error },
            },
            PrimaryButtonText = l.Get("BatchDate_Set"),
            CloseButtonText = l.Get("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        CaptureDate? date = null;
        dialog.PrimaryButtonClick += (_, args) =>
        {
            string? problem = day.Date is not { } d ? l.Get("Naming_DateMissing")
                : !ManualDate.TryCreate(DateOnly.FromDateTime(d.Date), time.Text, out date) ? l.Get("Naming_TimeInvalid")
                : null;
            ShowError(error, problem);
            args.Cancel = problem is not null;
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && date is not null)
        {
            ViewModel.SetDate(tiles, date);
        }
    }

    // The camera clock editor's offset (REQ-NAME-03), for the selected images instead of a camera.
    private async Task ShiftDatesAsync()
    {
        var tiles = Selected();
        if (tiles.Count == 0)
        {
            return;
        }
        var l = App.Current.Services.Localizer;
        var box = new TextBox { Header = l.Get("BatchShift_Header"), PlaceholderText = "+1:00", Width = 200 };
        var error = ErrorText();
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = l.Format("BatchShift_Title", tiles.Count),
            Content = new StackPanel
            {
                Spacing = 12,
                Children = { new TextBlock { Text = l.Get("BatchShift_Text"), TextWrapping = TextWrapping.Wrap }, box, error },
            },
            PrimaryButtonText = l.Get("BatchShift_Apply"),
            CloseButtonText = l.Get("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        TimeSpan offset = TimeSpan.Zero;
        dialog.PrimaryButtonClick += (_, args) =>
        {
            string? problem = !ClockOffsetText.TryParse(box.Text, out offset) ? l.Get("Naming_OffsetInvalid")
                : offset == TimeSpan.Zero ? l.Get("BatchShift_Missing")
                : null;
            ShowError(error, problem);
            args.Cancel = problem is not null;
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && offset != TimeSpan.Zero)
        {
            ViewModel.ShiftDates(tiles, offset);
        }
    }

    private static TextBlock ErrorText() => new()
    {
        TextWrapping = TextWrapping.Wrap,
        Visibility = Visibility.Collapsed,
        Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
    };

    private static void ShowError(TextBlock error, string? problem)
    {
        error.Text = problem ?? "";
        error.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
        if (problem is not null)
        {
            // A screen reader hears why the dialog stayed open.
            AutomationProperties.SetLiveSetting(error, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive);
            Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(error)
                ?.RaiseAutomationEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationEvents.LiveRegionChanged);
        }
    }

    // The naming view with the same images selected (the excluded ones are not exported, so not listed there).
    private void OpenNaming()
    {
        var tiles = Selected();
        if (tiles.Count == 0)
        {
            return;
        }
        ViewModel.NamingSelection = tiles.Select(t => t.File).ToList();
        App.Current.Services.Shell.ShowNaming();
    }

    // ---- Duplicate comparison (#62) ----

    // The duplicate badge of a tile.
    private void OnDuplicateBadgeClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is Badge { DuplicateOf: { } file })
        {
            OpenComparison(file);
        }
    }

    private void OnCompareDuplicates(object sender, RoutedEventArgs e) => CompareDuplicates();

    // U or the menu: the group of the focused (or first selected) image that is in one.
    private void CompareDuplicates()
    {
        if (DuplicateTarget() is { } tile)
        {
            OpenComparison(tile.File);
        }
    }

    private ImageTileViewModel? DuplicateTarget() =>
        (FocusManager.GetFocusedElement(XamlRoot) as GridViewItem)?.Content is ImageTileViewModel { IsDuplicate: true } focused
            ? focused
            : Selected().FirstOrDefault(t => t.IsDuplicate);

    // Steps through every group, starting at this image's.
    private void OpenComparison(string file)
    {
        var groups = ViewModel.DuplicateGroups;
        int index = groups.ToList().FindIndex(g => g.Ids.Contains(file, Core.Import.SourcePath.Comparer));
        if (index >= 0)
        {
            ViewModel.LastEditedFile = file;
            Frame.Navigate(typeof(DuplicateComparePage), new DuplicateCompareArgs([.. groups.Select(g => g.Ids)], index));
        }
    }

    // "Review duplicates": the groups that still need a decision, one after another; all
    // groups when every one is settled, to look at them again.
    private void OnReviewDuplicates(object sender, RoutedEventArgs e)
    {
        var all = ViewModel.DuplicateGroups.Select(g => g.Ids).ToList();
        var open = all.Where(ViewModel.IsOpenDuplicate).ToList();
        if (all.Count > 0)
        {
            Frame.Navigate(typeof(DuplicateComparePage), new DuplicateCompareArgs(open.Count > 0 ? open : all, 0));
        }
    }
}
