using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Export;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Naming;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Model;

/// <summary>
/// A project: one source folder and what the app knows and the user decided about each image
/// in it (REQ-PRJ-01). Saved by <see cref="Persistence.ProjectFile"/>. Only analysis (a cache)
/// and manual edits are kept; crops, names and flags are planned again from them.
/// </summary>
public sealed record Project
{
    /// <summary>The source folder, absolute.</summary>
    public required string SourceFolder { get; init; }

    public ProjectSettings Settings { get; init; } = ProjectSettings.Default;

    /// <summary>The images, ordered by <see cref="ProjectImage.File"/>.</summary>
    public IReadOnlyList<ProjectImage> Images { get; init; } = [];

    /// <summary>
    /// Images the user said are not duplicates of each other (#62), as groups of files; kept
    /// across rescans, so the hint does not come back.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> NotDuplicateGroups { get; init; } = [];

    public ProjectImage? Find(string relativePath) =>
        Images.FirstOrDefault(i => SourcePath.Comparer.Equals(i.File, relativePath));

    /// <summary>This project with one image changed; unchanged if there is no such image.</summary>
    public Project WithImage(string relativePath, Func<ProjectImage, ProjectImage> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        for (int i = 0; i < Images.Count; i++)
        {
            if (SourcePath.Comparer.Equals(Images[i].File, relativePath))
            {
                var images = Images.ToArray();
                images[i] = change(images[i]);
                return this with { Images = images };
            }
        }
        return this;
    }

    /// <summary>
    /// Stores an analysis result (REQ-PRJ-06) if the image is still the file that was analysed;
    /// a file that changed or vanished meanwhile is left for the next scan.
    /// </summary>
    public Project WithAnalysis(string relativePath, FileIdentity analysedFile, ImageAnalysis analysis) =>
        WithImage(relativePath, image => image.Status == ImageStatus.Present && image.Identity.Matches(analysedFile) ? image with { Analysis = analysis } : image);

    /// <summary>Marks an image unreadable when the analysis could not decode it.</summary>
    public Project WithAnalysisError(string relativePath, ImageReadError error, string? message) =>
        WithImage(relativePath, image => image.Status == ImageStatus.Present
            ? image with { Status = error == ImageReadError.NotFound ? ImageStatus.Removed : ImageStatus.Unreadable, Error = error == ImageReadError.NotFound ? ImageReadError.None : error, ErrorMessage = message }
            : image);
}

/// <summary>How an image is fitted to the print ratio (REQ-CROP-05).</summary>
public enum FitMode
{
    Crop,
    Pad,
    PadTrim,
}

/// <summary>A user file-name pattern as typed (compiled by <see cref="ProjectSettings.ToNamingSettings"/>).</summary>
public sealed record DatePattern(string Name, string Pattern);

/// <summary>Project-wide settings.</summary>
public sealed record ProjectSettings
{
    /// <summary>The print ratio the crops are planned for; follows <see cref="Export"/> (set both with <see cref="WithExport"/>).</summary>
    public AspectRatio Aspect { get; init; } = AspectRatio.Default;

    /// <summary>The project's copy of an export profile (REQ-EXP-01): print size, format, colours, metadata.</summary>
    public ExportProfile Export { get; init; } = ExportProfile.Default;

    /// <summary>Where the export writes (REQ-EXP-02), as a full path; null: <c>_album-manager\export</c> in the photo folder.</summary>
    public string? OutputFolder { get; init; }

    public bool SquareAsLandscape { get; init; } = true;

    /// <summary>The fit mode of images without their own.</summary>
    public FitMode DefaultFit { get; init; } = FitMode.Crop;

    public IReadOnlyList<DatePattern> DatePatterns { get; init; } = [];

    /// <summary>Camera clock corrections by <see cref="DateResolver.CameraKey"/>.</summary>
    public IReadOnlyDictionary<string, TimeSpan> ClockOffsets { get; init; } = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);

    public UndatedPolicy Undated { get; init; } = UndatedPolicy.KeepOriginalName;

    /// <summary>
    /// Pixels the print needs as (long side, short side), for the low-resolution warning: the
    /// export profile's print size at its DPI (not saved; it follows the profile).
    /// </summary>
    public (int LongSide, int ShortSide)? MinimumPixels { get; init; } = DefaultMinimumPixels;

    /// <summary>10×15 cm (150×100 mm) at 300 DPI.</summary>
    public static (int LongSide, int ShortSide) DefaultMinimumPixels { get; } = ExportProfile.Default.MinimumPixels;

    public static ProjectSettings Default { get; } = new();

    /// <summary>These settings with <paramref name="profile"/> copied in: its ratio and print size drive the crops and the low-resolution warning.</summary>
    public ProjectSettings WithExport(ExportProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return this with { Export = profile, Aspect = profile.Aspect, MinimumPixels = profile.MinimumPixels };
    }

    public CropSettings ToCropSettings() => new() { Aspect = Aspect, SquareAsLandscape = SquareAsLandscape, MinimumPixels = MinimumPixels };

    /// <summary>The naming settings; patterns that are not valid regexes are skipped and listed in <paramref name="invalid"/>.</summary>
    public NamingSettings ToNamingSettings(out IReadOnlyList<DatePattern> invalid)
    {
        var compiled = new List<FileNamePattern>();
        var bad = new List<DatePattern>();
        foreach (var p in DatePatterns)
        {
            try
            {
                compiled.Add(new FileNamePattern(p.Name, p.Pattern));
            }
            catch (ArgumentException)
            {
                bad.Add(p);
            }
        }
        invalid = bad;
        return new NamingSettings { UserPatterns = compiled, ClockOffsets = ClockOffsets, Undated = Undated };
    }
}

/// <summary>Whether the source file of an image is there.</summary>
public enum ImageStatus
{
    /// <summary>In the folder and readable.</summary>
    Present,

    /// <summary>Gone from the folder (usually deleted on purpose); kept with its edits, never exported (REQ-PRJ-03).</summary>
    Removed,

    /// <summary>In the folder but cannot be read now.</summary>
    Unreadable,
}

/// <summary>The expensive analysis of an image, cached until the file changes (REQ-PRJ-06).</summary>
/// <param name="Faces">Merged face boxes.</param>
/// <param name="Hash">The perceptual hash.</param>
/// <param name="Version">The analysis version; results of an older one are recomputed.</param>
public sealed record ImageAnalysis(IReadOnlyList<FaceBox> Faces, PerceptualHash? Hash, int Version = ImageAnalysis.CurrentVersion)
{
    /// <summary>Raise when detection or hashing changes so old caches are recomputed.</summary>
    public const int CurrentVersion = 1;

    public bool IsCurrent => Version == CurrentVersion;
}

/// <summary>The user's decisions about an image (REQ-PRJ-02); default values mean "automatic".</summary>
public sealed record ImageEdits
{
    private readonly int _rotation;

    /// <summary>Clockwise degrees on top of the EXIF orientation: 0, 90, 180 or 270.</summary>
    public int Rotation
    {
        get => _rotation;
        init => _rotation = NormalizeRotation(value);
    }

    /// <summary>The fit mode, or null for the project default.</summary>
    public FitMode? Fit { get; init; }

    /// <summary>A manual crop in rotated upright pixels, or null for the planned one.</summary>
    public CropRect? Crop { get; init; }

    /// <summary>A manual capture date (REQ-NAME-04).</summary>
    public CaptureDate? Date { get; init; }

    /// <summary>A manual output name (REQ-NAME-05).</summary>
    public string? Name { get; init; }

    /// <summary>Left out of the export (REQ-PRJ-04).</summary>
    public bool Excluded { get; init; }

    public static ImageEdits None { get; } = new();

    public bool IsNone => Rotation == 0 && Fit is null && Crop is null && Date is null && Name is null && !Excluded;

    /// <summary>A multiple of 90 in 0..270; anything else is 0.</summary>
    public static int NormalizeRotation(int degrees)
    {
        int r = ((degrees % 360) + 360) % 360;
        return r % 90 == 0 ? r : 0;
    }
}

/// <summary>One image of a project.</summary>
public sealed record ProjectImage
{
    /// <summary>Relative to the source folder, NFC, '/' separated (<see cref="SourcePath"/>).</summary>
    public required string File { get; init; }

    public required FileIdentity Identity { get; init; }

    public ImageStatus Status { get; init; } = ImageStatus.Present;

    /// <summary>Why it is <see cref="ImageStatus.Unreadable"/>.</summary>
    public ImageReadError Error { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>The metadata from the last scan that could read the file.</summary>
    public ImageMetadata? Metadata { get; init; }

    public SourceClassification? Classification { get; init; }

    /// <summary>The cached analysis, or null when it has to be (re)computed.</summary>
    public ImageAnalysis? Analysis { get; init; }

    public ImageEdits Edits { get; init; } = ImageEdits.None;

    public bool NeedsAnalysis => Status == ImageStatus.Present && Analysis is not { IsCurrent: true };

    /// <summary>Exported: present and not excluded (undated images depend on the naming policy).</summary>
    public bool IsExportable => Status == ImageStatus.Present && !Edits.Excluded;

    /// <summary>The size after EXIF orientation and the manual rotation; null without metadata.</summary>
    public (int Width, int Height)? WorkingSize => Metadata is null ? null
        : Edits.Rotation is 90 or 270 ? (Metadata.UprightHeight, Metadata.UprightWidth) : (Metadata.UprightWidth, Metadata.UprightHeight);
}
