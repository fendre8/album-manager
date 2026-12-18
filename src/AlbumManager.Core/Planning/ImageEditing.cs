using AlbumManager.Core.Model;

namespace AlbumManager.Core.Planning;

/// <summary>
/// The crop editor's changes to an image's edits (REQ-CROP-05, -07, -08). Each returns new
/// edits; the caller stores them in the project.
/// </summary>
public static class ImageEditing
{
    /// <summary>
    /// Turns the image by a quarter turn (90 = right, -90 = left). The automatic crop is planned
    /// again for the new orientation; a manual crop is turned with the image, so the same part
    /// of the photo stays chosen.
    /// </summary>
    public static ImageEdits Rotate(ProjectImage image, int quarterTurnDegrees)
    {
        ArgumentNullException.ThrowIfNull(image);
        var edits = image.Edits with { Rotation = image.Edits.Rotation + quarterTurnDegrees };
        if (image.Edits.Crop is { } crop && image.WorkingSize is { } size)
        {
            edits = edits with { Crop = CropFrame.Rotate(crop, quarterTurnDegrees, size.Width, size.Height) };
        }
        return edits;
    }

    /// <summary>A manual crop, made valid (ratio, inside the image) as the planner would.</summary>
    public static ImageEdits SetCrop(ProjectImage image, CropRect rect, ProjectSettings settings)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(settings);
        var size = image.WorkingSize ?? throw new InvalidOperationException("The image has no size yet.");
        var plan = CropPlanner.PlanManual(size.Width, size.Height, rect, settings.ToCropSettings());
        return image.Edits with { Crop = plan.Rect, Fit = image.Edits.Fit is null or FitMode.Crop ? image.Edits.Fit : FitMode.Crop };
    }

    /// <summary>
    /// Back to automatic (REQ-CROP-07): the planned crop and the default fit. The rotation
    /// stays; it has its own buttons.
    /// </summary>
    public static ImageEdits ResetCrop(ProjectImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return image.Edits with { Crop = null, Fit = null };
    }

    /// <summary>Whether <see cref="ResetCrop"/> would change anything.</summary>
    public static bool CanReset(ProjectImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return image.Edits.Crop is not null || image.Edits.Fit is not null;
    }

    /// <summary>The fit mode; null follows the default (pad for screenshots, else the project's).</summary>
    public static ImageEdits SetFit(ProjectImage image, FitMode? fit)
    {
        ArgumentNullException.ThrowIfNull(image);
        return image.Edits with { Fit = fit };
    }

    /// <summary>
    /// Whether the crop has fewer pixels than the print needs, with the numbers for the
    /// warning: the crop's size and the size needed in the same orientation.
    /// </summary>
    public static (bool IsLow, int Width, int Height, int NeededWidth, int NeededHeight) Resolution(CropRect crop, ProjectSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.MinimumPixels is not { } min)
        {
            return (false, crop.Width, crop.Height, 0, 0);
        }
        var (nw, nh) = crop.Width >= crop.Height ? (min.LongSide, min.ShortSide) : (min.ShortSide, min.LongSide);
        return (crop.Width < nw || crop.Height < nh, crop.Width, crop.Height, nw, nh);
    }
}
