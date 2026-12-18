using AlbumManager.Core.Export;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;

namespace AlbumManager.Core.Planning;

/// <summary>
/// Applying an export profile to a project (REQ-EXP-01, REQ-CROP-01). The automatic crops
/// follow the new ratio by themselves (they are planned, not saved). A manual crop keeps its
/// centre and is fitted to the new ratio, which may cut what the user chose, so those images
/// are named first and can be reset to automatic instead.
/// </summary>
public static class ExportProfileChange
{
    /// <summary>The images with a manual crop that a change to <paramref name="profile"/> refits (none when the ratio stays).</summary>
    public static IReadOnlyList<string> AffectedManualCrops(Project project, ExportProfile profile)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Aspect == project.Settings.Aspect)
        {
            return [];
        }
        return project.Images
            .Where(i => i.Status != ImageStatus.Unreadable && i.Edits.Crop is not null)
            .Select(i => i.File)
            .Order(SourcePath.Comparer)
            .ToList();
    }

    /// <summary>The project with <paramref name="profile"/> copied in; with <paramref name="resetManualCrops"/> the affected manual crops go back to automatic.</summary>
    public static Project Apply(Project project, ExportProfile profile, bool resetManualCrops)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(profile);
        var affected = resetManualCrops ? AffectedManualCrops(project, profile).ToHashSet(SourcePath.Comparer) : [];
        var images = affected.Count == 0
            ? project.Images
            : project.Images.Select(i => affected.Contains(i.File) ? i with { Edits = i.Edits with { Crop = null } } : i).ToList();
        return project with { Settings = project.Settings.WithExport(profile), Images = images };
    }
}
