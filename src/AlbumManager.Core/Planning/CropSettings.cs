using AlbumManager.Core.Model;

namespace AlbumManager.Core.Planning;

/// <summary>The orientation expected for a batch of images (the reference's <c>--expect</c>).</summary>
public enum ExpectedOrientation
{
    Any,
    Portrait,
    Landscape,
}

/// <summary>Inputs of <see cref="CropPlanner"/> that are the same for every image of a project.</summary>
public sealed record CropSettings
{
    public AspectRatio Aspect { get; init; } = AspectRatio.Default;

    /// <summary>Square images get the landscape form (default) or the portrait form (REQ-CROP-01).</summary>
    public bool SquareAsLandscape { get; init; } = true;

    /// <summary>Flags images of the other orientation; <see cref="ExpectedOrientation.Any"/> flags nothing.</summary>
    public ExpectedOrientation Expected { get; init; } = ExpectedOrientation.Any;

    /// <summary>
    /// Pixels the print size needs as (long side, short side), e.g. (1772, 1181) for 10×15 cm at
    /// 300 DPI; null disables the low-resolution flag.
    /// </summary>
    public (int LongSide, int ShortSide)? MinimumPixels { get; init; }

    public static CropSettings Default { get; } = new();
}
