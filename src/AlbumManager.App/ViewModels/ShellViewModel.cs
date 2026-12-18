using AlbumManager.App.Services;
using AlbumManager.Imaging.Projects;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AlbumManager.App.ViewModels;

/// <summary>The window's state: which project is open.</summary>
public sealed partial class ShellViewModel(AppServices services) : ObservableObject
{
    [ObservableProperty]
    public partial ProjectViewModel? Project { get; set; }

    public bool HasProject => Project is not null;

    partial void OnProjectChanged(ProjectViewModel? value) => OnPropertyChanged(nameof(HasProject));

    /// <summary>Raised when a project was opened and should be shown.</summary>
    public event EventHandler? ProjectShown;

    public async Task ShowProjectAsync(OpenedProject opened)
    {
        if (Project is { } old)
        {
            await old.CloseAsync();
        }
        Project = new ProjectViewModel(services, opened);
        ProjectShown?.Invoke(this, EventArgs.Empty);
        Project.StartAnalysis();
    }

    /// <summary>Stops the analysis and saves; called when the window closes.</summary>
    public Task CloseAsync() => Project?.CloseAsync() ?? Task.CompletedTask;
}
