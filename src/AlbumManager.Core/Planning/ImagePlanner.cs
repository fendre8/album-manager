using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Planning;

/// <summary>
/// What the review shows for one image: the fit, the part that will be printed, the flags,
/// and the hints. All in the working image (EXIF orientation and the manual rotation applied).
/// </summary>
/// <param name="File">The image.</param>
/// <param name="Width">Working width.</param>
/// <param name="Height">Working height.</param>
/// <param name="Fit">The fit mode in effect.</param>
/// <param name="Crop">For <see cref="FitMode.Crop"/>: the crop window.</param>
/// <param name="Pad">For the pad modes: the canvas, the image's place on it and the window (the trim is decided at export, from the full pixels).</param>
/// <param name="Flags">Crop flags (REQ-CROP-06); only the orientation and manual flags before the analysis.</param>
/// <param name="Faces">The faces in working-image fractions.</param>
/// <param name="IsAnalysed">False while the faces are not known yet: the crop is provisional.</param>
public sealed record ImagePlan(string File, int Width, int Height, FitMode Fit, CropRect? Crop, PadPlan? Pad, CropFlags Flags, IReadOnlyList<FaceBox> Faces, bool IsAnalysed)
{
    /// <summary>Flags that ask for a look (not <see cref="CropFlags.Manual"/>).</summary>
    public const CropFlags ProblemFlags = CropFlags.NoFace | CropFlags.MainFacesDontFit | CropFlags.FaceAtEdge | CropFlags.WrongOrientation | CropFlags.LowResolution;

    public bool HasProblem => (Flags & ProblemFlags) != 0;
}

/// <summary>The plans and hints for a whole project, recomputed from analysis and edits (nothing of this is saved).</summary>
/// <param name="Plans">By file, for images with metadata.</param>
/// <param name="DuplicateOf">For images in a duplicate group: the group's other members (REQ-IMP-06).</param>
/// <param name="Undated">Images without a capture date (REQ-NAME-04).</param>
public sealed record ProjectPlan(IReadOnlyDictionary<string, ImagePlan> Plans, IReadOnlyDictionary<string, IReadOnlyList<string>> DuplicateOf, IReadOnlySet<string> Undated)
{
    /// <summary>The duplicate groups, in file order of their first member (#62).</summary>
    public IReadOnlyList<DuplicateGroup> DuplicateGroups { get; init; } = [];

    /// <summary>
    /// Members of groups that still need a decision: at least two of their images are
    /// exported. A group where all copies but one are excluded is settled.
    /// </summary>
    public IReadOnlySet<string> OpenDuplicates { get; init; } = new HashSet<string>();
}

/// <summary>Plans each image of a project with the Core planners.</summary>
public static class ImagePlanner
{
    /// <summary>
    /// The fit of an image: its own, else pad for screenshots (REQ-CROP-05: a screen capture
    /// loses content when cropped), else the project default.
    /// </summary>
    public static FitMode FitOf(ProjectImage image, ProjectSettings settings)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(settings);
        return image.Edits.Fit
            ?? (image.Classification?.Category == SourceCategory.Screenshot ? FitMode.Pad : settings.DefaultFit);
    }

    /// <summary>The plan of one image, or null without metadata (unreadable since the first scan).</summary>
    public static ImagePlan? Plan(ProjectImage image, ProjectSettings settings)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(settings);
        if (image.WorkingSize is not { } size)
        {
            return null;
        }

        var crop = settings.ToCropSettings();
        bool analysed = image.Analysis is { IsCurrent: true };
        var faces = analysed ? image.Analysis!.Faces.Select(f => f.Rotate(image.Edits.Rotation)).ToList() : [];
        var fit = FitOf(image, settings);

        if (fit != FitMode.Crop)
        {
            var pad = PadPlanner.Plan(size.Width, size.Height, crop);
            var padFlags = CropPlanner.PlanAtPosition(size.Width, size.Height, 0.5, crop).Flags & CropFlags.WrongOrientation;
            // The canvas is printed at the print size, so it needs the same pixels as a crop would.
            if (ImageEditing.Resolution(pad.Window, settings).IsLow)
            {
                padFlags |= CropFlags.LowResolution;
            }
            return new ImagePlan(image.File, size.Width, size.Height, fit, null, pad, padFlags, faces, analysed);
        }

        var plan = image.Edits.Crop is { } manual
            ? CropPlanner.PlanManual(size.Width, size.Height, manual, crop)
            : CropPlanner.Plan(size.Width, size.Height, faces, crop);
        var flags = plan.Flags;
        if (!analysed)
        {
            // Without faces the planner centres and says "no face": not true yet.
            flags &= ~(CropFlags.NoFace | CropFlags.MainFacesDontFit | CropFlags.FaceAtEdge);
        }
        return new ImagePlan(image.File, size.Width, size.Height, fit, plan.Rect, null, flags, faces, analysed);
    }

    /// <summary>Plans every image and finds duplicate groups and undated images.</summary>
    public static ProjectPlan PlanAll(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var plans = new Dictionary<string, ImagePlan>(SourcePath.Comparer);
        var undated = new HashSet<string>(SourcePath.Comparer);
        var naming = project.Settings.ToNamingSettings(out _);
        foreach (var image in project.Images)
        {
            if (Plan(image, project.Settings) is { } plan)
            {
                plans[image.File] = plan;
            }
            if (image.Status == ImageStatus.Present && !ProjectNaming.Resolve(image, naming).HasDate)
            {
                undated.Add(image.File);
            }
        }

        var candidates = project.Images
            .Where(i => i.Status == ImageStatus.Present && (i.Identity.Sha256 is not null || i.Analysis?.Hash is not null))
            .Select(i => new DuplicateCandidate(i.File, i.Identity.Sha256, i.Analysis?.Hash))
            .ToList();
        var groups = DuplicateFinder.Find(candidates, notDuplicates: new NotDuplicates(project.NotDuplicateGroups, SourcePath.Comparer));
        var duplicateOf = new Dictionary<string, IReadOnlyList<string>>(SourcePath.Comparer);
        var open = new HashSet<string>(SourcePath.Comparer);
        var exported = project.Images.Where(i => i.IsExportable).Select(i => i.File).ToHashSet(SourcePath.Comparer);
        foreach (var group in groups)
        {
            foreach (string id in group.Ids)
            {
                duplicateOf[id] = group.Ids.Where(other => other != id).ToList();
            }
            if (group.Ids.Count(exported.Contains) >= 2)
            {
                open.UnionWith(group.Ids);
            }
        }

        return new ProjectPlan(plans, duplicateOf, undated) { DuplicateGroups = groups, OpenDuplicates = open };
    }
}
