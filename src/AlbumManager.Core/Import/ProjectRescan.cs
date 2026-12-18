using AlbumManager.Core.Imaging;
using AlbumManager.Core.Model;

namespace AlbumManager.Core.Import;

/// <summary>What a rescan changed, for a short report to the user.</summary>
/// <param name="Added">New files.</param>
/// <param name="Changed">Files whose size or time changed: their analysis is recomputed.</param>
/// <param name="Removed">Files that disappeared since the last scan (deleted on purpose, usually).</param>
/// <param name="Returned">Files marked removed earlier that are back.</param>
/// <param name="Unreadable">Files that are there but cannot be read.</param>
public sealed record RescanSummary(int Added, int Changed, int Removed, int Returned, int Unreadable)
{
    public bool HasChanges => Added + Changed + Removed + Returned + Unreadable > 0;
}

/// <summary>
/// Brings a project up to date with a folder scan (REQ-PRJ-03, -06): new files are added,
/// missing ones marked <see cref="ImageStatus.Removed"/> with their edits kept, and files whose
/// size or modification time changed lose their cached analysis (and a manual crop that no
/// longer fits). Nothing is ever dropped from the project.
/// </summary>
public static class ProjectRescan
{
    public static (Project Project, RescanSummary Summary) Apply(Project project, ScanResult scan)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scan);

        var found = new Dictionary<string, ScannedFile>(SourcePath.Comparer);
        foreach (var file in scan.Images.Concat(scan.Skipped))
        {
            found.TryAdd(file.RelativePath, file);
        }

        int added = 0, changed = 0, removed = 0, returned = 0, unreadable = 0;
        var images = new List<ProjectImage>(project.Images.Count + scan.Images.Count);
        var known = new HashSet<string>(SourcePath.Comparer);

        foreach (var image in project.Images)
        {
            known.Add(image.File);
            if (!found.TryGetValue(image.File, out var file) || file.Error == ImageReadError.NotFound)
            {
                if (image.Status != ImageStatus.Removed)
                {
                    removed++;
                }
                images.Add(image with { Status = ImageStatus.Removed });
                continue;
            }

            if (image.Status == ImageStatus.Removed)
            {
                returned++;
            }

            if (!file.IsUsable)
            {
                if (image.Status != ImageStatus.Unreadable)
                {
                    unreadable++;
                }
                images.Add(image with { Status = ImageStatus.Unreadable, Identity = file.Identity, Error = file.Error, ErrorMessage = file.ErrorMessage });
                continue;
            }

            bool same = image.Identity.Matches(file.Identity);
            if (!same)
            {
                changed++;
            }
            var updated = image with
            {
                Status = ImageStatus.Present,
                Error = ImageReadError.None,
                ErrorMessage = null,
                // Keep a computed hash while the file is unchanged.
                Identity = same ? file.Identity with { Sha256 = file.Identity.Sha256 ?? image.Identity.Sha256 } : file.Identity,
                Metadata = file.Metadata,
                Classification = file.Classification,
                Analysis = same ? image.Analysis : null,
            };
            images.Add(DropCropThatNoLongerFits(updated));
        }

        foreach (var file in found.Values)
        {
            if (known.Contains(file.RelativePath))
            {
                continue;
            }
            // Files the app cannot read at all (other formats) are not images of the project;
            // supported files that fail to read are listed so the user sees them.
            if (file.IsUsable)
            {
                added++;
                images.Add(new ProjectImage { File = file.RelativePath, Identity = file.Identity, Metadata = file.Metadata, Classification = file.Classification });
            }
            else if (file.Error is ImageReadError.Corrupt or ImageReadError.AccessDenied)
            {
                added++;
                unreadable++;
                images.Add(new ProjectImage { File = file.RelativePath, Identity = file.Identity, Status = ImageStatus.Unreadable, Error = file.Error, ErrorMessage = file.ErrorMessage });
            }
        }

        images.Sort((a, b) => SourcePath.Comparer.Compare(a.File, b.File));
        return (project with { Images = images }, new RescanSummary(added, changed, removed, returned, unreadable));
    }

    private static ProjectImage DropCropThatNoLongerFits(ProjectImage image) =>
        image.Edits.Crop is { } crop && image.WorkingSize is { } size && !crop.IsInside(size.Width, size.Height)
            ? image with { Edits = image.Edits with { Crop = null } }
            : image;
}
