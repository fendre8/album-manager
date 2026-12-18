using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Imaging;
using AlbumManager.Imaging.Decoding;

namespace AlbumManager.Imaging.Hashing;

/// <summary>Perceptual hashes of image files (REQ-IMP-06).</summary>
public sealed class ImageHasher(IImageReader reader)
{
    /// <summary>
    /// The decode size used for hashing. Small enough to be fast (JPEGs decode at 1/8), large
    /// enough that the 32×32 thumbnail is an honest average.
    /// </summary>
    public const int WorkingSize = 256;

    /// <summary>The pHash of the upright image, or the read error.</summary>
    public (PerceptualHash? Hash, ImageReadError Error, string? Message) Compute(string path)
    {
        var decoded = reader.Decode(path, WorkingSize);
        if (!decoded.Succeeded)
        {
            return (null, decoded.Error, decoded.Message);
        }

        using var image = decoded.Value!;
        return (PerceptualHash.Compute(image.ToGray8(), image.Width, image.Height), ImageReadError.None, null);
    }

    /// <summary>The pHash of pixels already decoded (e.g. by the analysis step that also detects faces).</summary>
    public static PerceptualHash Compute(UprightImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return PerceptualHash.Compute(image.ToGray8(), image.Width, image.Height);
    }
}
