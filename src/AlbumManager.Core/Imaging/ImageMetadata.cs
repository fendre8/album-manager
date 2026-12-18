namespace AlbumManager.Core.Imaging;

/// <summary>
/// What the app knows about one image file without decoding its pixels (REQ-IMP-03).
/// Sizes are in pixels; <see cref="UprightWidth"/> × <see cref="UprightHeight"/> is the size
/// after <see cref="Orientation"/> is applied, the size everything else works in.
/// </summary>
public sealed record ImageMetadata
{
    /// <summary>The detected file format (by content, not extension), e.g. <c>JPEG</c>, <c>PNG</c>, <c>HEIC</c>.</summary>
    public required string Format { get; init; }

    public required int StoredWidth { get; init; }

    public required int StoredHeight { get; init; }

    /// <summary>
    /// The rotation still to apply to the stored pixels. For HEIC the decoder applies the
    /// container's rotation itself, so this is always <see cref="ExifOrientation.Normal"/>.
    /// </summary>
    public ExifOrientation Orientation { get; init; } = ExifOrientation.Normal;

    public int UprightWidth => Orientation.UprightSize(StoredWidth, StoredHeight).Width;

    public int UprightHeight => Orientation.UprightSize(StoredWidth, StoredHeight).Height;

    public string? Make { get; init; }

    public string? Model { get; init; }

    public string? Software { get; init; }

    /// <summary>EXIF DateTimeOriginal (+ OffsetTimeOriginal): when the photo was taken.</summary>
    public CaptureDate? DateTimeOriginal { get; init; }

    /// <summary>EXIF DateTimeDigitized (+ OffsetTimeDigitized).</summary>
    public CaptureDate? DateTimeDigitized { get; init; }

    /// <summary>EXIF DateTime (+ OffsetTime): often the last edit or export, not the capture.</summary>
    public CaptureDate? DateTime { get; init; }

    /// <summary>The first XMP capture date found: <c>exif:DateTimeOriginal</c>, <c>photoshop:DateCreated</c>, <c>xmp:CreateDate</c>.</summary>
    public CaptureDate? XmpDateCreated { get; init; }

    /// <summary>The embedded ICC profile's description, e.g. <c>Display P3</c>; null if there is none.</summary>
    public string? IccProfileName { get; init; }

    public bool HasIccProfile { get; init; }

    public bool HasAlpha { get; init; }
}
