using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Export;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Persistence;

/// <summary>
/// Reads and writes the <c>.albumproj</c> JSON (ARCHITECTURE.md, Project file). The source
/// folder is stored relative to the project file when it can be, so a project moved together
/// with its photos still opens. Older schemas are upgraded by <see cref="ProjectMigrations"/>.
/// Saving writes a temporary file first and then replaces the old one.
/// </summary>
public static partial class ProjectFile
{
    public const string Extension = ".albumproj";

    /// <summary>The default project folder inside the source folder (REQ-PRJ-01); the scanner skips it.</summary>
    public const string DefaultFolderName = "_album-manager";

    /// <summary><c>&lt;source&gt;\_album-manager\&lt;folder name&gt;.albumproj</c>.</summary>
    public static string DefaultPath(string sourceFolder)
    {
        string full = Path.GetFullPath(sourceFolder);
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(full));
        return Path.Combine(full, DefaultFolderName, (string.IsNullOrEmpty(name) ? "project" : name) + Extension);
    }

    public static Project Load(string path)
    {
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new ProjectFileException(ProjectFileError.NotFound, $"Project file not found: {path}", e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ProjectFileException(ProjectFileError.Unreadable, $"Cannot read the project file: {e.Message}", e);
        }
        return Parse(json, path);
    }

    public static void Save(Project project, string path)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temp = full + ".tmp";
        File.WriteAllText(temp, Serialize(project, full));
        File.Move(temp, full, overwrite: true);
    }

    /// <summary>Reads a project from JSON; <paramref name="projectFilePath"/> resolves a relative source folder.</summary>
    public static Project Parse(string json, string projectFilePath)
    {
        ProjectDto dto;
        try
        {
            var root = JsonNode.Parse(json) as JsonObject
                ?? throw new ProjectFileException(ProjectFileError.Corrupt, "The file is not a JSON object.");
            root = ProjectMigrations.Upgrade(root);
            dto = root.Deserialize(ProjectJsonContext.Default.ProjectDto)
                ?? throw new ProjectFileException(ProjectFileError.Corrupt, "The file is empty.");
        }
        catch (JsonException e)
        {
            throw new ProjectFileException(ProjectFileError.Corrupt, $"The project file is damaged: {e.Message}", e);
        }

        try
        {
            return FromDto(dto, projectFilePath);
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException or InvalidOperationException)
        {
            throw new ProjectFileException(ProjectFileError.Corrupt, $"The project file has an invalid value: {e.Message}", e);
        }
    }

    /// <summary>The JSON for a project saved at <paramref name="projectFilePath"/>.</summary>
    public static string Serialize(Project project, string projectFilePath)
    {
        ArgumentNullException.ThrowIfNull(project);
        return JsonSerializer.Serialize(ToDto(project, projectFilePath), ProjectJsonContext.Default.ProjectDto);
    }

    // ---- source folder ----

    private static string StoreFolder(string sourceFolder, string projectFilePath)
    {
        string projectDir = Path.GetDirectoryName(Path.GetFullPath(projectFilePath))!;
        string relative = Path.GetRelativePath(projectDir, Path.GetFullPath(sourceFolder));
        // Another drive: GetRelativePath returns the absolute path.
        return Path.IsPathRooted(relative) ? Path.GetFullPath(sourceFolder) : relative.Replace('\\', '/');
    }

    private static string ResolveFolder(string stored, string projectFilePath)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            throw new ArgumentException("sourceFolder is missing.");
        }
        string projectDir = Path.GetDirectoryName(Path.GetFullPath(projectFilePath))!;
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(projectDir, stored)));
    }

    // ---- model → DTO ----

    private static ProjectDto ToDto(Project p, string projectFilePath) => new()
    {
        SchemaVersion = ProjectMigrations.CurrentVersion,
        SourceFolder = StoreFolder(p.SourceFolder, projectFilePath),
        Settings = new SettingsDto
        {
            Aspect = [p.Settings.Aspect.LongSide, p.Settings.Aspect.ShortSide],
            SquareOrientation = p.Settings.SquareAsLandscape ? "landscape" : "portrait",
            DefaultFit = p.Settings.DefaultFit,
            DatePatterns = p.Settings.DatePatterns.Select(d => new PatternDto { Name = d.Name, Pattern = d.Pattern }).ToList(),
            ClockOffsets = p.Settings.ClockOffsets.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .ToDictionary(kv => kv.Key, kv => FormatOffset(kv.Value)),
            UndatedPolicy = p.Settings.Undated,
            // The crops follow Aspect, so the saved profile carries the same ratio.
            Export = p.Settings.Export with { Aspect = p.Settings.Aspect },
            OutputFolder = p.Settings.OutputFolder is { Length: > 0 } output ? StoreFolder(output, projectFilePath) : null,
        },
        Images = p.Images.Select(ToDto).ToList(),
        NotDuplicates = p.NotDuplicateGroups.Count == 0 ? null : p.NotDuplicateGroups.Select(g => g.ToList()).ToList(),
    };

    private static ImageDto ToDto(ProjectImage i) => new()
    {
        File = i.File,
        Identity = new IdentityDto { Size = i.Identity.Size, Modified = i.Identity.ModifiedUtc, Sha256 = i.Identity.Sha256 },
        Status = i.Status,
        Error = i.Error == ImageReadError.None ? null : i.Error,
        ErrorMessage = i.ErrorMessage,
        Metadata = i.Metadata is { } m ? new MetadataDto
        {
            Format = m.Format,
            StoredSize = [m.StoredWidth, m.StoredHeight],
            Orientation = (int)m.Orientation,
            Make = m.Make,
            Model = m.Model,
            Software = m.Software,
            Dates = m.DateTimeOriginal is null && m.DateTimeDigitized is null && m.DateTime is null && m.XmpDateCreated is null ? null : new DatesDto
            {
                ExifOriginal = m.DateTimeOriginal?.ToIso(),
                ExifDigitized = m.DateTimeDigitized?.ToIso(),
                ExifDateTime = m.DateTime?.ToIso(),
                Xmp = m.XmpDateCreated?.ToIso(),
            },
            IccProfile = m.IccProfileName,
            HasIccProfile = m.HasIccProfile ? true : null,
            HasAlpha = m.HasAlpha ? true : null,
        } : null,
        Classification = i.Classification is { } c ? new ClassificationDto { Category = c.Category, Rule = c.Rule } : null,
        Analysis = i.Analysis is { } a ? new AnalysisDto
        {
            Version = a.Version,
            Faces = a.Faces.Select(f => new FaceDto { X = f.X, Y = f.Y, W = f.Width, H = f.Height, Score = f.Score, Source = f.Source }).ToList(),
            Phash = a.Hash?.ToString(),
        } : null,
        Edits = i.Edits.IsNone ? null : new EditsDto
        {
            Rotation = i.Edits.Rotation == 0 ? null : i.Edits.Rotation,
            Fit = i.Edits.Fit,
            Crop = i.Edits.Crop is { } r ? [r.X, r.Y, r.Width, r.Height] : null,
            Date = i.Edits.Date?.ToIso(),
            Name = i.Edits.Name,
            Excluded = i.Edits.Excluded ? true : null,
        },
    };

    // ---- DTO → model ----

    private static Project FromDto(ProjectDto d, string projectFilePath)
    {
        var s = d.Settings ?? new SettingsDto();
        var settings = new ProjectSettings
        {
            Aspect = s.Aspect is [int l, int sh] ? new AspectRatio(l, sh) : AspectRatio.Default,
            SquareAsLandscape = !string.Equals(s.SquareOrientation, "portrait", StringComparison.OrdinalIgnoreCase),
            DefaultFit = s.DefaultFit ?? FitMode.Crop,
            DatePatterns = (s.DatePatterns ?? []).Select(p => new DatePattern(p.Name ?? "", p.Pattern ?? "")).ToList(),
            ClockOffsets = (s.ClockOffsets ?? []).ToDictionary(kv => kv.Key, kv => ParseOffset(kv.Value), StringComparer.OrdinalIgnoreCase),
            Undated = s.UndatedPolicy ?? UndatedPolicy.KeepOriginalName,
            OutputFolder = string.IsNullOrWhiteSpace(s.OutputFolder) ? null : ResolveFolder(s.OutputFolder, projectFilePath),
        };
        // Files from before export profiles: the default profile with the project's ratio.
        settings = settings.WithExport(s.Export ?? ExportProfile.Default with
        {
            Aspect = settings.Aspect,
            Name = settings.Aspect == AspectRatio.Default ? ExportProfile.Default.Name : settings.Aspect.ToString(),
        });

        var images = new List<ProjectImage>();
        var seen = new HashSet<string>(SourcePath.Comparer);
        foreach (var i in d.Images ?? [])
        {
            if (string.IsNullOrWhiteSpace(i.File))
            {
                throw new ArgumentException("An image has no file name.");
            }
            string file = SourcePath.Normalize(i.File);
            if (!seen.Add(file))
            {
                continue; // a hand-edited duplicate: the first entry wins
            }
            images.Add(FromDto(i, file));
        }
        images.Sort((a, b) => SourcePath.Comparer.Compare(a.File, b.File));

        // "Not duplicates" marks (#62): paths normalized like the images; a mark of fewer than two files means nothing.
        var notDuplicates = (d.NotDuplicates ?? [])
            .Select(g => (IReadOnlyList<string>)(g ?? []).Where(f => !string.IsNullOrWhiteSpace(f)).Select(SourcePath.Normalize)
                .Distinct(SourcePath.Comparer).Order(SourcePath.Comparer).ToList())
            .Where(g => g.Count >= 2)
            .ToList();

        return new Project
        {
            SourceFolder = ResolveFolder(d.SourceFolder ?? "", projectFilePath),
            Settings = settings,
            Images = images,
            NotDuplicateGroups = notDuplicates,
        };
    }

    private static ProjectImage FromDto(ImageDto i, string file)
    {
        var id = i.Identity ?? throw new ArgumentException($"{file}: identity is missing.");
        var m = i.Metadata;
        var e = i.Edits;
        return new ProjectImage
        {
            File = file,
            Identity = new FileIdentity(id.Size, id.Modified.ToUniversalTime(), id.Sha256),
            Status = i.Status ?? ImageStatus.Present,
            Error = i.Error ?? ImageReadError.None,
            ErrorMessage = i.ErrorMessage,
            Metadata = m is null ? null : new ImageMetadata
            {
                Format = m.Format ?? "",
                StoredWidth = m.StoredSize is [int w, _] && w > 0 ? w : throw new ArgumentException($"{file}: storedSize is invalid."),
                StoredHeight = m.StoredSize is [_, int h] && h > 0 ? h : throw new ArgumentException($"{file}: storedSize is invalid."),
                Orientation = ExifOrientationExtensions.FromTag(m.Orientation),
                Make = m.Make,
                Model = m.Model,
                Software = m.Software,
                DateTimeOriginal = CaptureDate.FromIso(m.Dates?.ExifOriginal),
                DateTimeDigitized = CaptureDate.FromIso(m.Dates?.ExifDigitized),
                DateTime = CaptureDate.FromIso(m.Dates?.ExifDateTime),
                XmpDateCreated = CaptureDate.FromIso(m.Dates?.Xmp),
                IccProfileName = m.IccProfile,
                HasIccProfile = m.HasIccProfile ?? false,
                HasAlpha = m.HasAlpha ?? false,
            },
            Classification = i.Classification is { } c ? new SourceClassification(c.Category, c.Rule ?? "") : null,
            Analysis = i.Analysis is { } a ? new ImageAnalysis(
                (a.Faces ?? []).Select(f => new FaceBox(f.X, f.Y, f.W, f.H, f.Score, f.Source)).ToList(),
                string.IsNullOrEmpty(a.Phash) ? null : PerceptualHash.Parse(a.Phash),
                a.Version) : null,
            Edits = e is null ? ImageEdits.None : new ImageEdits
            {
                Rotation = e.Rotation ?? 0,
                Fit = e.Fit,
                // A crop without a positive size is ignored (the planned one is used).
                Crop = e.Crop is [int x, int y, int cw, int ch] && cw > 0 && ch > 0 && x >= 0 && y >= 0 ? new CropRect(x, y, cw, ch) : null,
                Date = e.Date is null ? null : CaptureDate.FromIso(e.Date) ?? throw new ArgumentException($"{file}: the manual date '{e.Date}' is invalid."),
                Name = string.IsNullOrWhiteSpace(e.Name) ? null : e.Name,
                Excluded = e.Excluded ?? false,
            },
        };
    }

    // Days are written as "d.hh:mm:ss" (TimeSpan.Parse reads both forms back).
    private static string FormatOffset(TimeSpan offset) =>
        (offset < TimeSpan.Zero ? "-" : "") + offset.Duration().ToString(offset.Duration().Days > 0 ? @"d\.hh\:mm\:ss" : @"hh\:mm\:ss", CultureInfo.InvariantCulture);

    private static TimeSpan ParseOffset(string value) =>
        value.StartsWith('-') ? -TimeSpan.Parse(value[1..], CultureInfo.InvariantCulture)
        : TimeSpan.Parse(value.TrimStart('+'), CultureInfo.InvariantCulture);

    // ---- JSON shape (camelCase; nulls omitted; source generated, so it works trimmed) ----

    [JsonSourceGenerationOptions(
        WriteIndented = true,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters =
        [
            typeof(CamelEnum<FitMode>), typeof(CamelEnum<UndatedPolicy>), typeof(CamelEnum<ImageStatus>),
            typeof(CamelEnum<ImageReadError>), typeof(CamelEnum<SourceCategory>), typeof(CamelEnum<FaceSource>),
        ])]
    [JsonSerializable(typeof(ProjectDto))]
    internal sealed partial class ProjectJsonContext : JsonSerializerContext;

    internal sealed class CamelEnum<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        where T : struct, Enum;

    internal sealed class ProjectDto
    {
        public int SchemaVersion { get; set; }
        public string? SourceFolder { get; set; }
        public SettingsDto? Settings { get; set; }
        public List<ImageDto>? Images { get; set; }
        public List<List<string>>? NotDuplicates { get; set; }
    }

    internal sealed class SettingsDto
    {
        public int[]? Aspect { get; set; }
        public string? SquareOrientation { get; set; }
        public FitMode? DefaultFit { get; set; }
        public List<PatternDto>? DatePatterns { get; set; }
        public Dictionary<string, string>? ClockOffsets { get; set; }
        public UndatedPolicy? UndatedPolicy { get; set; }
        public ExportProfile? Export { get; set; }
        public string? OutputFolder { get; set; }
    }

    internal sealed class PatternDto
    {
        public string? Name { get; set; }
        public string? Pattern { get; set; }
    }

    internal sealed class ImageDto
    {
        public string? File { get; set; }
        public IdentityDto? Identity { get; set; }
        public ImageStatus? Status { get; set; }
        public ImageReadError? Error { get; set; }
        public string? ErrorMessage { get; set; }
        public MetadataDto? Metadata { get; set; }
        public ClassificationDto? Classification { get; set; }
        public AnalysisDto? Analysis { get; set; }
        public EditsDto? Edits { get; set; }
    }

    internal sealed class IdentityDto
    {
        public long Size { get; set; }
        public DateTimeOffset Modified { get; set; }
        public string? Sha256 { get; set; }
    }

    internal sealed class MetadataDto
    {
        public string? Format { get; set; }
        public int[]? StoredSize { get; set; }
        public int? Orientation { get; set; }
        public string? Make { get; set; }
        public string? Model { get; set; }
        public string? Software { get; set; }
        public DatesDto? Dates { get; set; }
        public string? IccProfile { get; set; }
        public bool? HasIccProfile { get; set; }
        public bool? HasAlpha { get; set; }
    }

    internal sealed class DatesDto
    {
        public string? ExifOriginal { get; set; }
        public string? ExifDigitized { get; set; }
        public string? ExifDateTime { get; set; }
        public string? Xmp { get; set; }
    }

    internal sealed class ClassificationDto
    {
        public SourceCategory Category { get; set; }
        public string? Rule { get; set; }
    }

    internal sealed class AnalysisDto
    {
        public int Version { get; set; }
        public List<FaceDto>? Faces { get; set; }
        public string? Phash { get; set; }
    }

    internal sealed class FaceDto
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public double Score { get; set; }
        public FaceSource Source { get; set; }
    }

    internal sealed class EditsDto
    {
        public int? Rotation { get; set; }
        public FitMode? Fit { get; set; }
        public int[]? Crop { get; set; }
        public string? Date { get; set; }
        public string? Name { get; set; }
        public bool? Excluded { get; set; }
    }
}
