using AlbumManager.Core.Model;

namespace AlbumManager.Core.Planning;

/// <summary>Along which axis the crop window slides.</summary>
public enum CropAxis
{
    /// <summary>The image already has the ratio (±1 px): nothing is cut.</summary>
    None,

    /// <summary>The image is too wide: the window is cut left and right.</summary>
    Sideways,

    /// <summary>The image is too tall: the window is cut at the top and bottom.</summary>
    TopBottom,
}

/// <summary>What the review should look at (REQ-CROP-06). Combine freely.</summary>
[Flags]
public enum CropFlags
{
    None = 0,

    /// <summary>No face was found: the crop is centred.</summary>
    NoFace = 1,

    /// <summary>Not every main face fits with head room: the crop keeps as much face as possible.</summary>
    MainFacesDontFit = 2,

    /// <summary>A main face box touches or crosses the crop edge.</summary>
    FaceAtEdge = 4,

    /// <summary>The image does not have the orientation expected for the batch.</summary>
    WrongOrientation = 8,

    /// <summary>The crop has fewer pixels than the print size needs.</summary>
    LowResolution = 16,

    /// <summary>The crop was set by hand, not planned.</summary>
    Manual = 32,
}

/// <summary>The planned crop of one image.</summary>
public sealed record CropPlan(CropRect Rect, CropAxis Axis, CropFlags Flags);
