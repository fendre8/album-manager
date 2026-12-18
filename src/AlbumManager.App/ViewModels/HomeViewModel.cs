using System.Collections.ObjectModel;
using AlbumManager.App.Services;
using AlbumManager.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlbumManager.App.ViewModels;

/// <summary>A recent project as listed on the home page.</summary>
public sealed record RecentProject(string Path, string Name, string Folder, bool Exists);

/// <summary>Start page: new project, open project, recent projects (REQ-PRJ-01).</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly ShellViewModel _shell;

    public HomeViewModel(AppServices services, ShellViewModel shell)
    {
        _services = services;
        _shell = shell;
        LoadRecent();
    }

    public ObservableCollection<RecentProject> Recent { get; } = [];

    public bool HasRecent => Recent.Count > 0;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    public bool HasError => Error is not null;

    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [RelayCommand]
    private async Task NewProjectAsync()
    {
        string? folder = await _services.Pickers.PickFolderAsync();
        if (folder is not null)
        {
            await RunAsync(() => _services.ProjectLoader.CreateAsync(folder));
        }
    }

    [RelayCommand]
    private async Task OpenProjectAsync()
    {
        string? file = await _services.Pickers.PickProjectFileAsync();
        if (file is not null)
        {
            await RunAsync(() => _services.ProjectLoader.OpenAsync(file));
        }
    }

    [RelayCommand]
    private Task OpenRecentAsync(RecentProject recent) => RunAsync(() => _services.ProjectLoader.OpenAsync(recent.Path));

    [RelayCommand]
    private void RemoveRecent(RecentProject recent)
    {
        _services.SettingsStore.Update(s => s.WithoutRecentProject(recent.Path));
        LoadRecent();
    }

    private async Task RunAsync(Func<Task<Imaging.Projects.OpenedProject>> open)
    {
        Error = null;
        IsBusy = true;
        try
        {
            var opened = await open();
            _services.SettingsStore.Update(s => s.WithRecentProject(opened.FilePath));
            LoadRecent();
            await _shell.ShowProjectAsync(opened);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Error = Messages.ForOpenError(_services.Localizer, e);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void LoadRecent()
    {
        Recent.Clear();
        foreach (string path in _services.SettingsStore.Load().RecentProjects)
        {
            Recent.Add(new RecentProject(path, System.IO.Path.GetFileNameWithoutExtension(path), System.IO.Path.GetDirectoryName(path) ?? "", File.Exists(path)));
        }
        OnPropertyChanged(nameof(HasRecent));
    }
}
