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

    /// <summary>
    /// Resizes by dragging a corner: the opposite corner stays put and the frame keeps the
    /// target ratio, follows the pointer as far as the image allows, and is never smaller
    /// than <see cref="MinimumSide"/> or larger than the planned window.
    /// </summary>
    /// <param name="rect">The frame before the drag.</param>
    /// <param name="corner">The corner being dragged.</param>
    /// <param name="pointerX">The pointer, in image pixels.</param>
    /// <param name="pointerY">The pointer, in image pixels.</param>
    public static CropRect ResizeFromCorner(CropRect rect, FrameCorner corner, double pointerX, double pointerY, int imageWidth, int imageHeight, CropSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var window = CropPlanner.Window(imageWidth, imageHeight, settings);
        double ratio = window.Width / (double)window.Height;
        bool left = corner is FrameCorner.TopLeft or FrameCorner.BottomLeft;
        bool top = corner is FrameCorner.TopLeft or FrameCorner.TopRight;
        int ax = left ? rect.Right : rect.X, ay = top ? rect.Bottom : rect.Y;

        // The room from the anchor towards the dragged corner, and the size the pointer asks for.
        double roomW = left ? ax : imageWidth - ax, roomH = top ? ay : imageHeight - ay;
        double wantW = Math.Max(Math.Abs(pointerX - ax), Math.Abs(pointerY - ay) * ratio);
        double width = Math.Min(Math.Min(wantW, roomW), Math.Min(roomH * ratio, window.Width));
        int minimum = Math.Min(MinimumSide, Math.Min(window.Width, window.Height));
        width = Math.Max(width, ratio >= 1 ? minimum * ratio : minimum);

        int w = Math.Min((int)Math.Round(width), window.Width);
        int h = Math.Min(Math.Max(1, (int)Math.Round(w / ratio)), window.Height);
        int x = Math.Clamp(left ? ax - w : ax, 0, imageWidth - w);
        int y = Math.Clamp(top ? ay - h : ay, 0, imageHeight - h);
        return new CropRect(x, y, w, h);
    }

    /// <summary>
    /// The same region after the image is turned clockwise by <paramref name="degrees"/>
    /// (a multiple of 90); <paramref name="imageWidth"/> × <paramref name="imageHeight"/> is the size before.
    /// </summary>
    public static CropRect Rotate(CropRect rect, int degrees, int imageWidth, int imageHeight) => (((degrees % 360) + 360) % 360) switch
    {
        90 => new CropRect(imageHeight - rect.Bottom, rect.X, rect.Height, rect.Width),
        180 => new CropRect(imageWidth - rect.Right, imageHeight - rect.Bottom, rect.Width, rect.Height),
        270 => new CropRect(rect.Y, imageWidth - rect.Right, rect.Height, rect.Width),
        _ => rect,
    };
}

/// <summary>A corner of the crop frame.</summary>
public enum FrameCorner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}
