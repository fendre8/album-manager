using AlbumManager.App.ViewModels;
using AlbumManager.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AlbumManager.App;

public sealed partial class MainWindow : Window
{
    private readonly ShellViewModel _shell = App.Current.Services.Shell;
    private bool _closing;

    public MainWindow()
    {
        InitializeComponent();

        Title = App.Current.Services.Localizer.Get("AppDisplayName");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        App.Current.Services.Pickers.Owner = AppWindow.Id;

        _shell.ProjectShown += (_, _) =>
        {
            NavProject.IsEnabled = true;
            string title = $"{_shell.Project!.Title} – {App.Current.Services.Localizer.Get("AppDisplayName")}";
            Title = title;
            AppTitleText.Text = title;
            if (ReferenceEquals(NavView.SelectedItem, NavProject))
            {
                ContentFrame.Navigate(typeof(ProjectPage));
            }
            else
            {
                NavView.SelectedItem = NavProject;
            }
        };
        AppWindow.Closing += OnClosing;

        NavView.SelectedItem = NavView.MenuItems[0];
    }

    // Saves the analysis done so far before the window goes away.
    private async void OnClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (_closing || _shell.Project is null)
        {
            return;
        }
        args.Cancel = true;
        _closing = true;
        await _shell.CloseAsync();
        Close();
    }

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var page = args.IsSettingsSelected ? typeof(SettingsPage)
            : (args.SelectedItem as NavigationViewItem)?.Tag as string == "Project" ? typeof(ProjectPage)
            : typeof(HomePage);
        if (ContentFrame.CurrentSourcePageType != page)
        {
            ContentFrame.Navigate(page);
        }
    }
}
