using AlbumManager.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AlbumManager.App.Views;

public sealed partial class HomePage : Page
{
    public HomePage()
    {
        ViewModel = new HomeViewModel(App.Current.Services, App.Current.Services.Shell);
        InitializeComponent();
    }

    public HomeViewModel ViewModel { get; }

    private void OnRecentClick(object sender, ItemClickEventArgs e) =>
        ViewModel.OpenRecentCommand.Execute((RecentProject)e.ClickedItem);

    private void OnRemoveRecentClick(object sender, RoutedEventArgs e) =>
        ViewModel.RemoveRecentCommand.Execute((RecentProject)((FrameworkElement)sender).Tag);
}
