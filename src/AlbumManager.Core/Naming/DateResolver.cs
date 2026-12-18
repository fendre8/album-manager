using AlbumManager.Core.Imaging;

namespace AlbumManager.Core.Naming;

/// <summary>Where a capture date came from (REQ-NAME-02), shown to the user.</summary>
public enum DateSource
{
    None,
    Manual,
    FileName,
    ExifOriginal,
    ExifDigitized,
    Xmp,
}

/// <summary>The capture date chosen for an image.</summary>
/// <param name="Date">The date, after any clock correction; null if none was found.</param>
/// <param name="Source">Where it came from.</param>
/// <param name="Detail">For <see cref="DateSource.FileName"/>: the pattern's name.</param>
/// <param name="ClockOffset">The camera clock correction applied, if any.</param>
/// <param name="Suggestion">For undated images: the file's modification time, offered but never used silently (REQ-NAME-04).</param>
public sealed record ResolvedDate(CaptureDate? Date, DateSource Source, string? Detail = null, TimeSpan? ClockOffset = null, DateTime? Suggestion = null)
{
    public bool HasDate => Date is not null;
}

/// <summary>Project-wide naming settings.</summary>
public sealed record NamingSettings
{
    /// <summary>User patterns, tried before the built-in ones.</summary>
    public IReadOnlyList<FileNamePattern> UserPatterns { get; init; } = [];

    /// <summary>Use <see cref="FileNamePattern.BuiltIn"/> after the user patterns.</summary>
    public bool UseBuiltInPatterns { get; init; } = true;

    /// <summary>Camera clock corrections by <see cref="DateResolver.CameraKey"/> (REQ-NAME-03).</summary>
    public IReadOnlyDictionary<string, TimeSpan> ClockOffsets { get; init; } = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);

    /// <summary>What happens to images without a date (REQ-NAME-06).</summary>
    public UndatedPolicy Undated { get; init; } = UndatedPolicy.KeepOriginalName;

    public static NamingSettings Default { get; } = new();
}

/// <summary>Chooses the capture date of an image.</summary>
public static class DateResolver
{
    /// <summary>
    /// The date by priority: manual > file-name pattern > EXIF DateTimeOriginal >
    /// DateTimeDigitized > XMP. EXIF DateTime is never used: it is usually the last edit. The
    /// camera's clock offset applies to every automatic source, not to a manual date.
    /// </summary>
    /// <param name="fileName">The source file name (a path is fine; only the name is used).</param>
    /// <param name="metadata">The image metadata, if it could be read.</param>
    /// <param name="manual">A date the user typed.</param>
    /// <param name="fileModified">The file's local modification time, offered for undated images.</param>
    /// <param name="settings">Patterns and clock offsets.</param>
    public static ResolvedDate Resolve(string fileName, ImageMetadata? metadata, CaptureDate? manual = null, DateTime? fileModified = null, NamingSettings? settings = null)
    {
        settings ??= NamingSettings.Default;
        if (manual is not null)
        {
            return new ResolvedDate(manual, DateSource.Manual);
        }

        string name = Path.GetFileName(fileName);
        IEnumerable<FileNamePattern> patterns = settings.UseBuiltInPatterns ? settings.UserPatterns.Concat(FileNamePattern.BuiltIn) : settings.UserPatterns;
        foreach (var pattern in patterns)
        {
            if (pattern.Match(name) is { } fromName)
            {
                return Corrected(fromName, DateSource.FileName, pattern.Name);
            }
        }

        if (metadata?.DateTimeOriginal is { } original)
        {
            return Corrected(original, DateSource.ExifOriginal);
        }
        if (metadata?.DateTimeDigitized is { } digitized)
        {
            return Corrected(digitized, DateSource.ExifDigitized);
        }
        if (metadata?.XmpDateCreated is { } xmp)
        {
            return Corrected(xmp, DateSource.Xmp);
        }
        return new ResolvedDate(null, DateSource.None, Suggestion: fileModified);

        ResolvedDate Corrected(CaptureDate date, DateSource source, string? detail = null)
        {
            if (CameraKey(metadata?.Make, metadata?.Model) is { } camera && settings.ClockOffsets.TryGetValue(camera, out var offset) && offset != TimeSpan.Zero)
            {
                return new ResolvedDate(date with { Local = date.Local + offset }, source, detail, offset);
            }
            return new ResolvedDate(date, source, detail);
        }
    }

    /// <summary>
    /// The key of a camera for clock offsets: "Make Model", without repeating the make when the
    /// model already starts with it (Canon writes "Canon" + "Canon EOS 600D"). Null if both are missing.
    /// </summary>
    public static string? CameraKey(string? make, string? model)
    {
        make = make?.Trim();
        model = model?.Trim();
        if (string.IsNullOrEmpty(model))
        {
            return string.IsNullOrEmpty(make) ? null : make;
        }
        if (string.IsNullOrEmpty(make) || model.StartsWith(make, StringComparison.OrdinalIgnoreCase))
        {
            return model;
        }
        return $"{make} {model}";
    }
}
