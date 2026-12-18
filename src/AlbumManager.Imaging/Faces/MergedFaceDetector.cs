using AlbumManager.Core.Faces;
using AlbumManager.Imaging.Decoding;

namespace AlbumManager.Imaging.Faces;

/// <summary>
/// Runs a primary detector (YuNet) and optional second opinions (the Windows detector) and
/// merges their boxes with <see cref="FaceMerger"/>. A second opinion that fails is skipped,
/// so the result degrades to the primary detector alone; the primary's errors are not hidden.
/// </summary>
public sealed class MergedFaceDetector(IFaceDetector primary, IReadOnlyList<IFaceDetector> secondary, Action<IFaceDetector, Exception>? onSecondaryError = null)
    : IFaceDetector
{
    /// <summary>
    /// YuNet plus the Windows detector where it exists, as REQ-CROP-03 asks. If Windows has no
    /// detector, the result is YuNet alone.
    /// </summary>
    public static MergedFaceDetector CreateDefault(YuNetFaceDetector yuNet, Action<IFaceDetector, Exception>? onSecondaryError = null)
    {
        var windows = WindowsFaceDetector.TryCreate(out _);
        return new MergedFaceDetector(yuNet, windows is null ? [] : [windows], onSecondaryError);
    }

    /// <summary>The second opinions that are in use.</summary>
    public IReadOnlyList<IFaceDetector> Secondary => secondary;

    public IReadOnlyList<FaceBox> Detect(UprightImage image)
    {
        var boxes = new List<FaceBox>(primary.Detect(image));
        foreach (var detector in secondary)
        {
            try
            {
                boxes.AddRange(detector.Detect(image));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                onSecondaryError?.Invoke(detector, e);
            }
        }
        return FaceMerger.Merge(boxes);
    }
}
