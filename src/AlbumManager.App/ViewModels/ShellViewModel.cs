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

    /// <summary>Raised when a page asks for the review grid of the open project.</summary>
    public event EventHandler? GridRequested;

    /// <summary>Opens the review grid, with the filter the caller set on <see cref="Project"/>.</summary>
    public void ShowGrid() => GridRequested?.Invoke(this, EventArgs.Empty);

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

    /// <summary>Raised when a page asks for the naming view (the review grid's batch action, #61).</summary>
    public event EventHandler? NamingRequested;

    public void ShowNaming() => NamingRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Stops the analysis and saves; called when the window closes.</summary>
    public Task CloseAsync() => Project?.CloseAsync() ?? Task.CompletedTask;
}
