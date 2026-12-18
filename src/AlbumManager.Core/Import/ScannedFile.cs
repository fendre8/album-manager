using AlbumManager.Core.Imaging;

namespace AlbumManager.Core.Import;

/// <summary>What a scan found for one file: an image, or a file that cannot be used and why.</summary>
public sealed record ScannedFile
{
    /// <summary>Relative, NFC, '/' separated (see <see cref="SourcePath"/>).</summary>
    public required string RelativePath { get; init; }

    public required FileIdentity Identity { get; init; }

    /// <summary>The metadata, for usable images; null otherwise.</summary>
    public ImageMetadata? Metadata { get; init; }

    /// <summary>The source category, for usable images; null otherwise.</summary>
    public SourceClassification? Classification { get; init; }

    /// <summary><see cref="ImageReadError.None"/> for usable images.</summary>
    public ImageReadError Error { get; init; }

    /// <summary>A technical reason when <see cref="Error"/> is set (not localized).</summary>
    public string? ErrorMessage { get; init; }

    public bool IsUsable => Error == ImageReadError.None;
}

/// <summary>The result of scanning a folder.</summary>
/// <param name="Images">Usable images, ordered by relative path.</param>
/// <param name="Skipped">Unsupported or unreadable files with the reason (REQ-IMP-01, -07), ordered by relative path.</param>
public sealed record ScanResult(IReadOnlyList<ScannedFile> Images, IReadOnlyList<ScannedFile> Skipped);
