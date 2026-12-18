using AlbumManager.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace AlbumManager.App.Views;

/// <summary>The open project: analysis progress, problem files and the image list (the grid comes with #17).</summary>
public sealed partial class ProjectPage : Page
{
    public ProjectPage()
    {
        ViewModel = App.Current.Services.Shell.Project
            ?? throw new InvalidOperationException("No project is open.");
        InitializeComponent();
    }

    public ProjectViewModel ViewModel { get; }
}
