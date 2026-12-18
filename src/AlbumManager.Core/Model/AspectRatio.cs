namespace AlbumManager.Core.Model;

/// <summary>
/// A print aspect ratio given as long side : short side, e.g. 3:2 for 10×15 cm.
/// Applied per image orientation (REQ-CROP-01).
/// </summary>
public readonly record struct AspectRatio
{
    public AspectRatio(int longSide, int shortSide)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(longSide);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(shortSide);
        if (longSide < shortSide)
        {
            throw new ArgumentException("The long side must not be shorter than the short side.", nameof(longSide));
        }

        LongSide = longSide;
        ShortSide = shortSide;
    }

    public int LongSide { get; }

    public int ShortSide { get; }

    /// <summary>The default print ratio, 3:2 (10×15 cm).</summary>
    public static AspectRatio Default { get; } = new(3, 2);

    /// <summary>
    /// The target width / height for an upright image of the given size: portrait images get
    /// the portrait form (e.g. 2/3), landscape images the landscape form (e.g. 3/2).
    /// </summary>
    /// <param name="width">Upright width in pixels.</param>
    /// <param name="height">Upright height in pixels.</param>
    /// <param name="squareAsLandscape">Orientation used for square images (a project setting).</param>
    public double TargetWidthOverHeight(int width, int height, bool squareAsLandscape = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        bool landscape = width > height || (width == height && squareAsLandscape);
        return landscape ? (double)LongSide / ShortSide : (double)ShortSide / LongSide;
    }

    public override string ToString() => $"{LongSide}:{ShortSide}";
}
