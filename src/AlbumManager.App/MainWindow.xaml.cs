using Microsoft.UI.Xaml;
using Microsoft.Windows.ApplicationModel.Resources;

namespace AlbumManager.App;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        Title = new ResourceLoader().GetString("AppDisplayName");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
    }
}
