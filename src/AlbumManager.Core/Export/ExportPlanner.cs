using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;
using AlbumManager.Core.Persistence;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Export;

/// <summary>One image to export: where it comes from, where it goes and how it is cut.</summary>
/// <param name="File">The image, relative to the source folder.</param>
/// <param name="SourcePath">Its full path.</param>
/// <param name="OutputName">The output file name.</param>
/// <param name="Rotation">The manual rotation, applied after the EXIF orientation.</param>
/// <param name="Plan">The crop or pad, in full-resolution pixels of the rotated image.</param>
/// <param name="Exists">An output of this name is already in the folder.</param>
public sealed record ExportJob(string File, string SourcePath, string OutputName, int Rotation, ImagePlan Plan, bool Exists);

/// <summary>Why an exportable image gets no output.</summary>
public enum ExportSkipReason
{
    /// <summary>No date, and the project leaves undated images out (REQ-NAME-04).</summary>
    Undated,

    /// <summary>Its manual name cannot be used (REQ-NAME-05).</summary>
    InvalidName,

    /// <summary>Its metadata could not be read, so it cannot be planned.</summary>
    NotPlanned,
}

/// <summary>Why the export cannot start.</summary>
public enum ExportFolderProblem
{
    None,

    /// <summary>The output folder is the photo folder or inside it, where a rescan would take the outputs for new photos.</summary>
    InsideSource,

    /// <summary>The path is not a valid absolute folder path.</summary>
    Invalid,
}

/// <summary>What an export would do (REQ-EXP-02): the jobs, the images left out and the outputs that exist already.</summary>
/// <param name="OutputFolder">The full path of the output folder.</param>
/// <param name="Jobs">The images to write, in file order.</param>
/// <param name="Skipped">Exportable images without an output, with the reason.</param>
/// <param name="FolderProblem">Why the folder cannot be used, if it cannot.</param>
public sealed record ExportBatch(string OutputFolder, IReadOnlyList<ExportJob> Jobs, IReadOnlyList<(string File, ExportSkipReason Reason)> Skipped, ExportFolderProblem FolderProblem)
{
    /// <summary>Outputs that are already in the folder: never replaced without the user's yes.</summary>
    public int ExistingCount => Jobs.Count(j => j.Exists);

    /// <summary>Crops planned before the faces were known: centred, not face-aware.</summary>
    public int ProvisionalCount => Jobs.Count(j => j.Plan is { Fit: FitMode.Crop, IsAnalysed: false } && (j.Plan.Flags & CropFlags.Manual) == 0);

    public bool CanStart => FolderProblem == ExportFolderProblem.None && Jobs.Count > 0;
}

/// <summary>Plans an export from the project as it is (nothing of this is saved).</summary>
public static class ExportPlanner
{
    /// <summary>The name of the default output folder, inside the project folder (<c>_album-manager</c>), which scans skip.</summary>
    public const string DefaultFolderName = "export";

    /// <summary>The default output folder: <c>_album-manager\export</c> in the photo folder.</summary>
    public static string DefaultOutputFolder(string sourceFolder) =>
        Path.Combine(Path.GetFullPath(sourceFolder), ProjectFile.DefaultFolderName, DefaultFolderName);

    /// <summary>The folder the project exports to: its own setting, else the default.</summary>
    public static string OutputFolderOf(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Settings.OutputFolder is { Length: > 0 } folder ? folder : DefaultOutputFolder(project.SourceFolder);
    }

    /// <summary>
    /// Whether <paramref name="folder"/> can take the outputs: not the photo folder or a folder
    /// inside it, except the project folder (<c>_album-manager</c>), which scans skip.
    /// </summary>
    public static ExportFolderProblem CheckFolder(string sourceFolder, string folder)
    {
        ArgumentNullException.ThrowIfNull(sourceFolder);
        string full;
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder))
            {
                return ExportFolderProblem.Invalid;
            }
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return ExportFolderProblem.Invalid;
        }

        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceFolder));
        string relative = Path.GetRelativePath(source, full);
        bool inside = relative == "." || (!Path.IsPathRooted(relative) && !relative.StartsWith("..", StringComparison.Ordinal));
        if (!inside)
        {
            return ExportFolderProblem.None;
        }
        bool inProjectFolder = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(d => string.Equals(d, ProjectFile.DefaultFolderName, StringComparison.OrdinalIgnoreCase));
        return inProjectFolder ? ExportFolderProblem.None : ExportFolderProblem.InsideSource;
    }

    /// <summary>The export of <paramref name="project"/> into <paramref name="outputFolder"/> (null: the project's folder).</summary>
    /// <param name="project">The project.</param>
    /// <param name="outputFolder">The output folder, or null for <see cref="OutputFolderOf"/>.</param>
    /// <param name="exists">Whether a file exists (the file system by default; tests pass their own).</param>
    public static ExportBatch Plan(Project project, string? outputFolder = null, Func<string, bool>? exists = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        string folder = outputFolder ?? OutputFolderOf(project);
        var problem = CheckFolder(project.SourceFolder, folder);
        exists ??= File.Exists;

        var names = ProjectNaming.Plan(project).ToDictionary(r => r.File, r => r.Name, SourcePath.Comparer);
        var jobs = new List<ExportJob>();
        var skipped = new List<(string, ExportSkipReason)>();
        foreach (var image in project.Images.Where(i => i.IsExportable))
        {
            var name = names[image.File];
            if (name.Kind == NameKind.Excluded)
            {
                skipped.Add((image.File, ExportSkipReason.Undated));
            }
            else if (!name.IsValid || name.OutputName is null)
            {
                skipped.Add((image.File, ExportSkipReason.InvalidName));
            }
            else if (ImagePlanner.Plan(image, project.Settings) is not { } plan)
            {
                skipped.Add((image.File, ExportSkipReason.NotPlanned));
            }
            else
            {
                string target = problem == ExportFolderProblem.None ? Path.Combine(folder, name.OutputName) : "";
                jobs.Add(new ExportJob(
                    image.File,
                    Path.Combine(project.SourceFolder, image.File.Replace('/', Path.DirectorySeparatorChar)),
                    name.OutputName,
                    image.Edits.Rotation,
                    plan,
                    target.Length > 0 && exists(target)));
            }
        }
        return new ExportBatch(problem == ExportFolderProblem.None ? Path.GetFullPath(folder) : folder, jobs, skipped, problem);
    }
}
