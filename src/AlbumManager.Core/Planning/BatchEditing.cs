using AlbumManager.Core.Import;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Planning;

/// <summary>
/// Batch actions of the review grid (#61): one change applied to every selected image. Each
/// returns the changed project, so the caller records it as one undo step and saves it. Files
/// that are not in the project are skipped.
/// </summary>
public static class BatchEditing
{
    /// <summary>
    /// Excludes the images (REQ-PRJ-04), or includes them again if all of them are excluded
    /// already, like the single-image toggle.
    /// </summary>
    public static Project ToggleExcluded(Project project, IReadOnlyCollection<string> files)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(files);
        var images = Selected(project, files);
        bool exclude = !images.All(i => i.Edits.Excluded);
        return Change(project, files, i => i.Edits with { Excluded = exclude });
    }

    /// <summary>The fit mode of every image (REQ-CROP-05); a manual crop is kept for when it goes back to crop.</summary>
    public static Project SetFit(Project project, IReadOnlyCollection<string> files, FitMode fit) =>
        Change(project, files, i => ImageEditing.SetFit(i, fit));

    /// <summary>Back to the automatic crop and the default fit (REQ-CROP-07); rotations stay.</summary>
    public static Project ResetCrop(Project project, IReadOnlyCollection<string> files) =>
        Change(project, files, ImageEditing.ResetCrop);

    /// <summary>Turns every image by a quarter turn (90 = right, -90 = left), manual crops with it.</summary>
    public static Project Rotate(Project project, IReadOnlyCollection<string> files, int quarterTurnDegrees) =>
        Change(project, files, i => ImageEditing.Rotate(i, quarterTurnDegrees));

    /// <summary>The same manual date on every image (REQ-NAME-04).</summary>
    public static Project SetDate(Project project, IReadOnlyCollection<string> files, CaptureDate date)
    {
        ArgumentNullException.ThrowIfNull(date);
        return Change(project, files, i => i.Edits with { Date = date });
    }

    /// <summary>
    /// Moves the date of every image by <paramref name="offset"/> (REQ-NAME-03 for a group
    /// rather than a camera): the date the image has now (manual, or automatic with its
    /// camera's correction) plus the offset becomes its manual date, with the same precision.
    /// Images without a date are left as they are and counted in <paramref name="undated"/>.
    /// </summary>
    public static Project ShiftDates(Project project, IReadOnlyCollection<string> files, TimeSpan offset, out int undated)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(files);
        var naming = project.Settings.ToNamingSettings(out _);
        int skipped = 0;
        var shifted = new Dictionary<string, CaptureDate>(SourcePath.Comparer);
        foreach (var image in Selected(project, files))
        {
            if (ProjectNaming.Resolve(image, naming).Date is { } date)
            {
                shifted[image.File] = date with { Local = date.Local + offset };
            }
            else
            {
                skipped++;
            }
        }
        undated = skipped;
        return offset == TimeSpan.Zero ? project : Change(project, shifted.Keys, i => i.Edits with { Date = shifted[i.File] });
    }

    private static List<ProjectImage> Selected(Project project, IReadOnlyCollection<string> files)
    {
        var wanted = new HashSet<string>(files, SourcePath.Comparer);
        return project.Images.Where(i => wanted.Contains(i.File)).ToList();
    }

    // One pass over the images, so a batch of 1500 does not copy the list 1500 times.
    private static Project Change(Project project, IReadOnlyCollection<string> files, Func<ProjectImage, ImageEdits> change)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(files);
        var wanted = new HashSet<string>(files, SourcePath.Comparer);
        if (wanted.Count == 0)
        {
            return project;
        }
        bool changed = false;
        var images = project.Images.Select(i =>
        {
            if (!wanted.Contains(i.File))
            {
                return i;
            }
            var edits = change(i);
            if (edits == i.Edits)
            {
                return i;
            }
            changed = true;
            return i with { Edits = edits };
        }).ToList();
        return changed ? project with { Images = images } : project;
    }
}
