using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Persistence;
using AlbumManager.Imaging.Import;

namespace AlbumManager.Imaging.Projects;

/// <summary>A project ready to work with.</summary>
/// <param name="Project">The project after the rescan.</param>
/// <param name="FilePath">Where it is saved.</param>
/// <param name="Rescan">What the scan changed.</param>
/// <param name="Existed">True if the project file was there already (opened rather than created).</param>
public sealed record OpenedProject(Project Project, string FilePath, RescanSummary Rescan, bool Existed);

/// <summary>The source folder of a project does not exist (moved, renamed, a drive not connected).</summary>
public sealed class SourceFolderMissingException(string folder)
    : DirectoryNotFoundException($"Source folder not found: {folder}")
{
    public string Folder { get; } = folder;
}

/// <summary>
/// Creates and opens projects (REQ-PRJ-01, -03): every open rescans the source folder and saves
/// the project if the scan changed it.
/// </summary>
public sealed class ProjectLoader(FolderScanner scanner)
{
    /// <summary>
    /// A project for <paramref name="sourceFolder"/> at <paramref name="projectFilePath"/> (default:
    /// the <c>_album-manager</c> subfolder). If a project file is there already, it is opened instead.
    /// </summary>
    public async Task<OpenedProject> CreateAsync(string sourceFolder, string? projectFilePath = null, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceFolder));
        if (!Directory.Exists(folder))
        {
            throw new SourceFolderMissingException(folder);
        }
        string path = Path.GetFullPath(projectFilePath ?? ProjectFile.DefaultPath(folder));
        if (File.Exists(path))
        {
            return await OpenAsync(path, progress, cancellationToken).ConfigureAwait(false);
        }

        var (project, summary) = await RescanAsync(new Project { SourceFolder = folder }, progress, cancellationToken).ConfigureAwait(false);
        ProjectFile.Save(project, path);
        return new OpenedProject(project, path, summary, Existed: false);
    }

    /// <summary>Loads a project file and rescans its folder. Throws <see cref="ProjectFileException"/> or <see cref="SourceFolderMissingException"/>.</summary>
    public async Task<OpenedProject> OpenAsync(string projectFilePath, IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        string path = Path.GetFullPath(projectFilePath);
        var loaded = await Task.Run(() => ProjectFile.Load(path), cancellationToken).ConfigureAwait(false);
        if (!Directory.Exists(loaded.SourceFolder))
        {
            throw new SourceFolderMissingException(loaded.SourceFolder);
        }

        var (project, summary) = await RescanAsync(loaded, progress, cancellationToken).ConfigureAwait(false);
        if (summary.HasChanges)
        {
            ProjectFile.Save(project, path);
        }
        return new OpenedProject(project, path, summary, Existed: true);
    }

    private async Task<(Project, RescanSummary)> RescanAsync(Project project, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
    {
        var scan = await scanner.ScanAsync(project.SourceFolder, progress: progress, cancellationToken: cancellationToken).ConfigureAwait(false);
        return ProjectRescan.Apply(project, scan);
    }
}
