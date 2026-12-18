using AlbumManager.App.Services;
using Microsoft.UI.Xaml;

namespace AlbumManager.App;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        Services = AppServices.Create();
        // Before any XAML is loaded, so that x:Uid resolves in the chosen language.
        LanguageService.Apply(Services.Settings.Language);

        InitializeComponent();
    }

    public static new App Current => (App)Application.Current;

    public AppServices Services { get; }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }
}
