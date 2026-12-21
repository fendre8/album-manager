using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Planning;

/// <summary>
/// What the duplicate comparison shows of one copy (#62).
/// </summary>
/// <param name="File">The image.</param>
/// <param name="Width">Upright width in pixels (EXIF orientation applied, not the manual rotation).</param>
/// <param name="Height">Upright height in pixels.</param>
/// <param name="FileSize">Bytes on disk.</param>
/// <param name="Format">The detected format, e.g. <c>JPEG</c>.</param>
/// <param name="Category">The source category, if classified.</param>
/// <param name="Date">The capture date the naming uses (manual, file name or metadata), with its source.</param>
/// <param name="HasEmbeddedDate">The file itself says when it was taken (EXIF or XMP capture date).</param>
/// <param name="HasExif">Any EXIF camera or date tag is present.</param>
/// <param name="IsExcluded">Left out of the export now.</param>
public sealed record DuplicateMember(
    string File,
    int Width,
    int Height,
    long FileSize,
    string Format,
    SourceCategory? Category,
    ResolvedDate Date,
    bool HasEmbeddedDate,
    bool HasExif,
    bool IsExcluded)
{
    public long Pixels => (long)Width * Height;
}

/// <summary>
/// The duplicate comparison (#62, REQ-IMP-06): the facts of each copy, a suggested keeper, and
/// the decisions. Each decision returns the changed project, so the caller records it as one
/// undo step and saves it.
/// </summary>
public static class DuplicateReview
{
    /// <summary>The members of a group that are in the project, in the group's order.</summary>
    public static IReadOnlyList<DuplicateMember> Members(Project project, IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(files);
        var naming = project.Settings.ToNamingSettings(out _);
        var byFile = project.Images.ToDictionary(i => i.File, SourcePath.Comparer);
        var members = new List<DuplicateMember>(files.Count);
        foreach (string file in files)
        {
            if (byFile.TryGetValue(file, out var image))
            {
                members.Add(Describe(image, naming));
            }
        }
        return members;
    }

    /// <summary>The facts of one image.</summary>
    public static DuplicateMember Describe(ProjectImage image, NamingSettings naming)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(naming);
        var m = image.Metadata;
        return new DuplicateMember(
            image.File,
            m?.UprightWidth ?? 0,
            m?.UprightHeight ?? 0,
            image.Identity.Size,
            m?.Format ?? "",
            image.Classification?.Category,
            ProjectNaming.Resolve(image, naming),
            HasEmbeddedDate: m is not null && (m.DateTimeOriginal ?? m.DateTimeDigitized ?? m.XmpDateCreated) is not null,
            HasExif: m is not null && (m.Make is not null || m.Model is not null || m.Software is not null
                || m.DateTimeOriginal is not null || m.DateTimeDigitized is not null || m.DateTime is not null),
            image.Edits.Excluded);
    }

    /// <summary>
    /// The copy to keep: the most pixels; then one that says when it was taken; then camera
    /// metadata over a saved or re-sent copy (camera, unknown, screenshot, downloaded); then any
    /// EXIF; then the larger file (less compression); then the first. Null for no members.
    /// </summary>
    public static string? SuggestKeeper(IReadOnlyList<DuplicateMember> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        return members
            .Select((m, index) => (m, index))
            .OrderByDescending(x => x.m.Pixels)
            .ThenByDescending(x => x.m.HasEmbeddedDate)
            .ThenBy(x => SourceRank(x.m.Category))
            .ThenByDescending(x => x.m.HasExif)
            .ThenByDescending(x => x.m.FileSize)
            .ThenBy(x => x.index)
            .Select(x => x.m.File)
            .FirstOrDefault();
    }

    /// <summary>Whether at least two members are still exported: the group needs a decision.</summary>
    public static bool IsOpen(Project project, IReadOnlyCollection<string> files)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(files);
        var wanted = new HashSet<string>(files, SourcePath.Comparer);
        return project.Images.Count(i => wanted.Contains(i.File) && i.IsExportable) >= 2;
    }

    /// <summary>
    /// Keeps <paramref name="keeper"/> and excludes the other members of the group
    /// (REQ-PRJ-04); the keeper is included again if it was excluded.
    /// </summary>
    public static Project Keep(Project project, IReadOnlyCollection<string> group, string keeper)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(keeper);
        var members = new HashSet<string>(group, SourcePath.Comparer);
        if (!members.Contains(keeper))
        {
            throw new ArgumentException($"{keeper} is not in the group.", nameof(keeper));
        }
        bool changed = false;
        var images = project.Images.Select(i =>
        {
            if (!members.Contains(i.File))
            {
                return i;
            }
            bool exclude = !SourcePath.Comparer.Equals(i.File, keeper);
            if (i.Edits.Excluded == exclude)
            {
                return i;
            }
            changed = true;
            return i with { Edits = i.Edits with { Excluded = exclude } };
        }).ToList();
        return changed ? project with { Images = images } : project;
    }

    /// <summary>
    /// Marks the group as not duplicates (REQ-IMP-06: the hint is only a hint): it is stored in
    /// the project and the finder no longer links its members. Exclusions are left as they are.
    /// Earlier marks that this one covers are folded into it.
    /// </summary>
    public static Project MarkNotDuplicates(Project project, IReadOnlyCollection<string> group)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(group);
        var files = group.Distinct(SourcePath.Comparer).Order(SourcePath.Comparer).ToList();
        if (files.Count < 2)
        {
            return project;
        }
        var covered = new HashSet<string>(files, SourcePath.Comparer);
        if (project.NotDuplicateGroups.Any(g => files.All(f => g.Contains(f, SourcePath.Comparer))))
        {
            return project;
        }
        var kept = project.NotDuplicateGroups.Where(g => !g.All(covered.Contains)).ToList();
        kept.Add(files);
        return project with { NotDuplicateGroups = kept };
    }

    private static int SourceRank(SourceCategory? category) => category switch
    {
        SourceCategory.Camera => 0,
        SourceCategory.Unknown or null => 1,
        SourceCategory.Screenshot => 2,
        _ => 3,
    };
}
