using AlbumManager.App.ViewModels;
using AlbumManager.App.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;

namespace AlbumManager.App;

public sealed partial class MainWindow : Window
{
    private readonly ShellViewModel _shell = App.Current.Services.Shell;
    private bool _closing;
    private SizeInt32 _restoredSize;

    public MainWindow()
    {
        InitializeComponent();

        Title = App.Current.Services.Localizer.Get("AppDisplayName");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        // Title bar and taskbar icon; a package takes it from the manifest, an unpackaged run from here.
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        App.Current.Services.Pickers.Owner = AppWindow.Id;

        _shell.ProjectShown += (_, _) =>
        {
            NavProject.IsEnabled = true;
            NavNaming.IsEnabled = true;
            NavExport.IsEnabled = true;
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
        // The navigation follows the selection, so selecting the item opens the page.
        _shell.NamingRequested += (_, _) => NavView.SelectedItem = NavNaming;
        _shell.GridRequested += (_, _) => NavView.SelectedItem = NavProject;
        AppWindow.Closing += OnClosing;
        RestoreWindowState();

        NavView.SelectedItem = NavView.MenuItems[0];
    }

    // Opens the window as it was left: the size and the maximized state of the last session.
    private void RestoreWindowState()
    {
        if (App.Current.Services.SettingsStore.Load().Window is { IsUsable: true } saved)
        {
            AppWindow.Resize(new SizeInt32(saved.Width, saved.Height));
            if (saved.IsMaximized && AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.Maximize();
            }
        }
        _restoredSize = AppWindow.Size;
        // A maximized window reports the screen's size, so keep the last size it had when restored.
        AppWindow.Changed += (sender, args) =>
        {
            if (args.DidSizeChange && sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
            {
                _restoredSize = sender.Size;
            }
        };
    }

    private void SaveWindowState()
    {
        bool maximized = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized };
        var state = new Core.Settings.WindowState(_restoredSize.Width, _restoredSize.Height, maximized);
        try
        {
            App.Current.Services.SettingsStore.Update(s => s with { Window = state });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not worth stopping the close for.
        }
    }

    // Saves the window state, and the analysis done so far, before the window goes away.
    private async void OnClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (!_closing)
        {
            SaveWindowState();
        }
        if (_closing || _shell.Project is null)
        {
            return;
        }
        args.Cancel = true;
        _closing = true;
        await _shell.CloseAsync();
        Close();
    }

    private void OnUndoInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_shell.Project is { CanUndo: true } project)
        {
            project.Undo();
        }
        args.Handled = true;
    }

    private void OnRedoInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_shell.Project is { CanRedo: true } project)
        {
            project.Redo();
        }
        args.Handled = true;
    }

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var page = args.IsSettingsSelected ? typeof(SettingsPage)
            : ((args.SelectedItem as NavigationViewItem)?.Tag as string) switch
            {
                "Project" => typeof(ProjectPage),
                "Naming" => typeof(NamingPage),
                "Export" => typeof(ExportPage),
                _ => typeof(HomePage),
            };
        if (ContentFrame.CurrentSourcePageType != page)
        {
            ContentFrame.Navigate(page);
        }
    }
}
