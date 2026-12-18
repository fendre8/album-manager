namespace AlbumManager.Core.Import;

/// <summary>Where an image probably comes from (REQ-IMP-04). Shown as a filter, never acted on silently.</summary>
public enum SourceCategory
{
    /// <summary>A camera or phone photo: the file names its camera (EXIF make or model).</summary>
    Camera,

    /// <summary>A screen capture: a screenshot file name, or a PNG without camera metadata.</summary>
    Screenshot,

    /// <summary>Saved from a messaging app or the web: no camera metadata, typically re-compressed.</summary>
    Downloaded,

    /// <summary>None of the rules fit, e.g. an edited export that kept its dates but not its camera.</summary>
    Unknown,
}

/// <summary>The category and the rule that decided it (rule names are for logs and tests, not localized).</summary>
public sealed record SourceClassification(SourceCategory Category, string Rule);
