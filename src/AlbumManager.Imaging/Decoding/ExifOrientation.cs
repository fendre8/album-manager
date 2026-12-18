namespace AlbumManager.Imaging.Decoding;

/// <summary>The EXIF Orientation tag (0x0112) values.</summary>
public enum ExifOrientation
{
    Normal = 1,
    FlipHorizontal = 2,
    Rotate180 = 3,
    FlipVertical = 4,
    Transpose = 5,
    Rotate90 = 6,
    Transverse = 7,
    Rotate270 = 8,
}

public static class ExifOrientationExtensions
{
    /// <summary>
    /// Whether the stored pixels must be turned by 90° to be upright, i.e. the upright
    /// width and height are swapped (values 5–8). (Lesson from the scripts: half of the
    /// iPhone photos are stored rotated, REQ-IMP-02.)
    /// </summary>
    public static bool SwapsDimensions(this ExifOrientation orientation) =>
        orientation is >= ExifOrientation.Transpose and <= ExifOrientation.Rotate270;

    /// <summary>The upright size of an image stored as <paramref name="storedWidth"/> × <paramref name="storedHeight"/>.</summary>
    public static (int Width, int Height) UprightSize(this ExifOrientation orientation, int storedWidth, int storedHeight) =>
        orientation.SwapsDimensions() ? (storedHeight, storedWidth) : (storedWidth, storedHeight);

    /// <summary>Parses a raw tag value; missing or invalid values mean <see cref="ExifOrientation.Normal"/>.</summary>
    public static ExifOrientation FromTag(int? value) =>
        value is >= 1 and <= 8 ? (ExifOrientation)value.Value : ExifOrientation.Normal;
}
