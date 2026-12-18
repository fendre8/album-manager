namespace AlbumManager.Core.Faces;

/// <summary>Which detector found a face.</summary>
public enum FaceSource
{
    YuNet,
    Windows,
}

/// <summary>
/// A detected face in fractions of the upright image (0..1), so it is independent of the
/// size the image was decoded at (ARCHITECTURE.md, Coordinates).
/// </summary>
/// <param name="X">Left edge / image width.</param>
/// <param name="Y">Top edge / image height.</param>
/// <param name="Width">Box width / image width.</param>
/// <param name="Height">Box height / image height.</param>
/// <param name="Score">Detector confidence, 0..1 (1 for detectors without one).</param>
/// <param name="Source">The detector.</param>
public sealed record FaceBox(double X, double Y, double Width, double Height, double Score, FaceSource Source)
{
    public double Area => Width * Height;

    /// <summary>Intersection over union with another box (0 = disjoint, 1 = identical).</summary>
    public double IntersectionOverUnion(FaceBox other)
    {
        ArgumentNullException.ThrowIfNull(other);
        double iw = Math.Max(0, Math.Min(X + Width, other.X + other.Width) - Math.Max(X, other.X));
        double ih = Math.Max(0, Math.Min(Y + Height, other.Y + other.Height) - Math.Max(Y, other.Y));
        double inter = iw * ih;
        double union = Area + other.Area - inter;
        return union <= 0 ? 0 : inter / union;
    }
}
