using AlbumManager.Core.Model;

namespace AlbumManager.Core.Planning;

/// <summary>
/// Editing a crop frame by hand (REQ-CROP-07): moving and resizing keep the target ratio and
/// keep the frame inside the image. Sizes follow the planner's rounding: the height of a frame
/// of width w is round(w / ratio) (and vice versa for frames limited by height).
/// </summary>
public static class CropFrame
{
    /// <summary>The smallest frame side, so a frame never collapses.</summary>
    public const int MinimumSide = 16;

    /// <summary>
    /// Makes <paramref name="rect"/> valid: the target ratio (its width decides, unless that is
    /// too tall), no larger than the automatic window, not smaller than <see cref="MinimumSide"/>,
    /// centred on the requested centre and moved inside the image.
    /// </summary>
    public static CropRect Constrain(CropRect rect, int imageWidth, int imageHeight, CropSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var window = CropPlanner.Window(imageWidth, imageHeight, settings);
        double ratio = window.Width / (double)window.Height;

        int width = Math.Clamp(rect.Width, 1, window.Width);
        int height = Math.Max(1, (int)Math.Round(width / ratio));
        if (height > window.Height)
        {
            (width, height) = (window.Width, window.Height);
        }
        int minimum = Math.Min(MinimumSide, Math.Min(window.Width, window.Height));
        if (Math.Min(width, height) < minimum)
        {
            (width, height) = width <= height
                ? (minimum, Math.Min(window.Height, Math.Max(1, (int)Math.Round(minimum / ratio))))
                : (Math.Min(window.Width, Math.Max(1, (int)Math.Round(minimum * ratio))), minimum);
        }

        double cx = rect.X + (rect.Width / 2.0), cy = rect.Y + (rect.Height / 2.0);
        int x = Math.Clamp((int)Math.Round(cx - (width / 2.0)), 0, imageWidth - width);
        int y = Math.Clamp((int)Math.Round(cy - (height / 2.0)), 0, imageHeight - height);
        return new CropRect(x, y, width, height);
    }

    /// <summary>Moves the frame by (dx, dy) pixels, stopping at the image edges.</summary>
    public static CropRect Move(CropRect rect, int dx, int dy, int imageWidth, int imageHeight) =>
        rect with
        {
            X = Math.Clamp(rect.X + dx, 0, Math.Max(0, imageWidth - rect.Width)),
            Y = Math.Clamp(rect.Y + dy, 0, Math.Max(0, imageHeight - rect.Height)),
        };

    /// <summary>
    /// Resizes the frame to <paramref name="newWidth"/> around its centre, keeping the ratio and
    /// staying inside the image (it is shifted, never cut, at the edges).
    /// </summary>
    public static CropRect Resize(CropRect rect, int newWidth, int imageWidth, int imageHeight, CropSettings settings)
    {
        double cx = rect.X + (rect.Width / 2.0), cy = rect.Y + (rect.Height / 2.0);
        var request = new CropRect((int)Math.Round(cx - (newWidth / 2.0)), (int)Math.Round(cy - (rect.Height / 2.0)), newWidth, rect.Height);
        return Constrain(request, imageWidth, imageHeight, settings);
    }
}
