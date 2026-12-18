using AlbumManager.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
        ViewModel = new NamingViewModel(project, App.Current.Services.Localizer);
        InitializeComponent();
        Unloaded += (_, _) => ViewModel.Detach();
    }

    public NamingViewModel ViewModel { get; }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.Select(List.SelectedItems.OfType<NameRowViewModel>().ToList());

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
