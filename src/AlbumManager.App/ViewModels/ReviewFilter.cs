using AlbumManager.Core.Import;
using AlbumManager.Core.Planning;

namespace AlbumManager.App.ViewModels;

/// <summary>What the review grid shows (REQ-CROP-06, REQ-IMP-04, -06, REQ-PRJ-04).</summary>
public enum ReviewFilter
{
    All,
    Problems,
    NoFace,
    FacesDontFit,
    FaceAtEdge,
    WrongOrientation,
    LowResolution,
    Manual,
    Excluded,
    Undated,
    Duplicates,
    Pending,
}

/// <summary>A filter choice in a combo box.</summary>
public sealed record FilterChoice<T>(T Value, string Text);

public static class ReviewFilters
{
    public static bool Matches(ImageTileViewModel tile, ReviewFilter filter, SourceCategory? category)
    {
        if (category is { } c && tile.Category != c)
        {
            return false;
        }
        var flags = tile.Plan.Flags;
        return filter switch
        {
            ReviewFilter.Problems => tile.Plan.HasProblem || tile.IsOpenDuplicate || tile.IsUndated,
            ReviewFilter.NoFace => flags.HasFlag(CropFlags.NoFace),
            ReviewFilter.FacesDontFit => flags.HasFlag(CropFlags.MainFacesDontFit),
            ReviewFilter.FaceAtEdge => flags.HasFlag(CropFlags.FaceAtEdge),
            ReviewFilter.WrongOrientation => flags.HasFlag(CropFlags.WrongOrientation),
            ReviewFilter.LowResolution => flags.HasFlag(CropFlags.LowResolution),
            ReviewFilter.Manual => flags.HasFlag(CropFlags.Manual),
            ReviewFilter.Excluded => tile.IsExcluded,
            ReviewFilter.Undated => tile.IsUndated,
            ReviewFilter.Duplicates => tile.IsDuplicate,
            ReviewFilter.Pending => !tile.Plan.IsAnalysed,
            _ => true,
        };
    }
}
