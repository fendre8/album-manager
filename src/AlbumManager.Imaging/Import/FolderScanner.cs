using System.Collections.Concurrent;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Imaging.Decoding;

namespace AlbumManager.Imaging.Import;

/// <summary>Scan progress: files done out of the total found.</summary>
public readonly record struct ScanProgress(int Done, int Total);

/// <summary>Options for <see cref="FolderScanner"/>.</summary>
public sealed record ScanOptions
{
    /// <summary>Also scan subfolders. Off by default: the app works on one folder.</summary>
    public bool IncludeSubfolders { get; init; }

    /// <summary>How many files are read at once. Defaults to the processor count.</summary>
    public int MaxParallelism { get; init; } = Environment.ProcessorCount;
}

/// <summary>
/// Lists a source folder and reads every image's metadata (REQ-IMP-01, -04, -05, -07). Only
/// reads: the folder and its files are never changed.
/// </summary>
public sealed class FolderScanner(IImageReader reader)
{
    // Files that operating systems and sync tools leave in photo folders; not worth listing.
    private static readonly HashSet<string> IgnoredNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Thumbs.db", "desktop.ini", ".DS_Store", "ehthumbs.db", "ehthumbs_vista.db",
    };

    public async Task<ScanResult> ScanAsync(
        string folder,
        ScanOptions? options = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new ScanOptions();
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"Folder not found: {folder}");
        }

        var enumeration = new EnumerationOptions
        {
            RecurseSubdirectories = options.IncludeSubfolders,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };
        var files = new DirectoryInfo(folder).EnumerateFiles("*", enumeration)
            .Where(f => !IsIgnored(f.Name) && !InProjectFolder(folder, f))
            .ToList();

        var results = new ConcurrentBag<ScannedFile>();
        int done = 0;
        progress?.Report(new ScanProgress(0, files.Count));

        await Parallel.ForEachAsync(
            files,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.MaxParallelism), CancellationToken = cancellationToken },
            (file, _) =>
            {
                results.Add(Scan(folder, file));
                progress?.Report(new ScanProgress(Interlocked.Increment(ref done), files.Count));
                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);

        var ordered = results.OrderBy(r => r.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();
        return new ScanResult(
            ordered.Where(r => r.IsUsable).ToList(),
            ordered.Where(r => !r.IsUsable).ToList());
    }

    // The default project folder (_album-manager) holds the project file and maybe exports.
    private static bool InProjectFolder(string root, FileInfo file) =>
        SourcePath.ToRelative(root, file.FullName).Split('/')[..^1]
            .Any(d => string.Equals(d, AlbumManager.Core.Persistence.ProjectFile.DefaultFolderName, StringComparison.OrdinalIgnoreCase));

    // AppleDouble "._name" files hold macOS metadata, not images.
    private static bool IsIgnored(string name) => IgnoredNames.Contains(name) || name.StartsWith("._", StringComparison.Ordinal);

    private ScannedFile Scan(string root, FileInfo file)
    {
        string relative = SourcePath.ToRelative(root, file.FullName);
        FileIdentity identity;
        try
        {
            identity = FileIdentity.Of(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new ScannedFile
            {
                RelativePath = relative,
                Identity = new FileIdentity(0, DateTimeOffset.MinValue),
                Error = e is UnauthorizedAccessException ? ImageReadError.AccessDenied : ImageReadError.NotFound,
                ErrorMessage = e.Message,
            };
        }

        var read = reader.ReadMetadata(file.FullName);
        if (!read.Succeeded)
        {
            return new ScannedFile { RelativePath = relative, Identity = identity, Error = read.Error, ErrorMessage = read.Message };
        }

        return new ScannedFile
        {
            RelativePath = relative,
            Identity = identity,
            Metadata = read.Value,
            Classification = SourceClassifier.Classify(file.Name, read.Value!),
        };
    }
}
