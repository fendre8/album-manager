using AlbumManager.Core.Export;
using AlbumManager.Core.Model;

namespace AlbumManager.Core.Planning;

/// <summary>
/// How sharp the printed area of an image is at the export profile's print size (REQ-CROP-06,
/// -07, REQ-EXP-04): the DPI it gets there and the largest print it fills at the profile's DPI.
/// Each side of the area is matched to the print side of the same orientation.
/// </summary>
public static class PrintResolution
{
    private const double MmPerInch = 25.4;

    /// <summary>The area that is printed: the crop, or for the pad modes the canvas window.</summary>
    public static CropRect? PrintedArea(ImagePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Crop ?? plan.Pad?.Window;
    }

    /// <summary>
    /// The DPI an area of <paramref name="width"/>×<paramref name="height"/> px gets when it is
    /// printed at the profile's print size: the lower of the two sides. 0 for an empty area.
    /// </summary>
    public static double EffectiveDpi(int width, int height, ExportProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return width <= 0 || height <= 0 ? 0 : Dpi(width, height, profile);
    }

    /// <summary>
    /// The largest print of the profile's shape that the area fills at the profile's DPI, as
    /// (long side, short side) in whole millimetres, rounded down. It may be larger than the
    /// profile's print size. An area with the pixels <see cref="ExportProfile.MinimumPixels"/>
    /// asks for fills the profile's print size.
    /// </summary>
    public static (double LongMm, double ShortMm) LargestPrint(int width, int height, ExportProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (width <= 0 || height <= 0)
        {
            return (0, 0);
        }
        // The needed pixels are rounded to whole pixels, so half a pixel more is counted here:
        // an area that is not flagged as low resolution fills at least the profile's print size.
        double scale = Math.Min(Dpi(width + 0.5, height + 0.5, profile) / profile.Dpi, MaxScale);
        return (Math.Floor(profile.PrintLongMm * scale), Math.Floor(profile.PrintShortMm * scale));
    }

    // Far beyond any print; keeps the result finite for odd inputs.
    private const double MaxScale = 1000;

    private static double Dpi(double width, double height, ExportProfile profile)
    {
        double longPx = Math.Max(width, height), shortPx = Math.Min(width, height);
        return Math.Min(longPx / profile.PrintLongMm, shortPx / profile.PrintShortMm) * MmPerInch;
    }
}
