using AlbumManager.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace AlbumManager.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsPage()
    {
        var services = App.Current.Services;
        ViewModel = new SettingsViewModel(services.SettingsStore, services.Settings, services.Localizer);
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; }
}
