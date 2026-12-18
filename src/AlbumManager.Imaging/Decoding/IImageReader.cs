using AlbumManager.Core.Imaging;

namespace AlbumManager.Imaging.Decoding;

/// <summary>
/// Reads image files (REQ-IMP-01..03, -07). Never throws for a bad file: the result says why
/// it could not be read. Safe to call from several threads at once.
/// </summary>
public interface IImageReader
{
    /// <summary>Metadata and sizes, without decoding the pixels.</summary>
    ImageReadResult<ImageMetadata> ReadMetadata(string path);

    /// <summary>
    /// The upright pixels (orientation applied, transparency flattened onto white). With
    /// <paramref name="maxLongSide"/> the image is scaled so that its longer side is at most
    /// that many pixels (never upscaled); without it, the full resolution.
    /// </summary>
    ImageReadResult<UprightImage> Decode(string path, int? maxLongSide = null);
}
