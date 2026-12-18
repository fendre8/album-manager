using AlbumManager.Core.Faces;
using AlbumManager.Imaging.Decoding;

namespace AlbumManager.Imaging.Faces;

/// <summary>Finds faces in an upright image. Implementations are safe to call from several threads.</summary>
public interface IFaceDetector
{
    /// <summary>Faces as fractions of the upright image, in no particular order.</summary>
    IReadOnlyList<FaceBox> Detect(UprightImage image);
}
