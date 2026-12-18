namespace AlbumManager.Core.Faces;

/// <summary>
/// Merges the boxes of several detectors and passes into one list of faces, as <c>merge</c> in
/// <c>scripts/crop/crop23.py</c>: largest first, and a box is kept only if it overlaps every
/// kept box with an IoU below <see cref="IouThreshold"/>.
/// </summary>
public static class FaceMerger
{
    public const double IouThreshold = 0.3;

    /// <summary>
    /// The merged faces, largest first. Boxes of equal area keep their input order, so put the
    /// preferred detector first (YuNet, then Windows, as the reference does).
    /// </summary>
    public static IReadOnlyList<FaceBox> Merge(IEnumerable<FaceBox> boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        var kept = new List<FaceBox>();
        // OrderByDescending is stable, like Python's sorted.
        foreach (var box in boxes.OrderByDescending(b => b.Area))
        {
            if (kept.TrueForAll(k => box.IntersectionOverUnion(k) < IouThreshold))
            {
                kept.Add(box);
            }
        }
        return kept;
    }
}
