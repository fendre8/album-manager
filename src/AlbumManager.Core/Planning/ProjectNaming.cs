using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Planning;

/// <summary>The planned date and output name of one exported image.</summary>
/// <param name="File">The image.</param>
/// <param name="Date">The resolved date, with its source.</param>
/// <param name="Name">The output name.</param>
/// <param name="Camera">The camera key for clock offsets, if the metadata names one.</param>
public sealed record NameRow(string File, ResolvedDate Date, NameResult Name, string? Camera);

/// <summary>A camera of the project, for the clock offset editor (REQ-NAME-03).</summary>
/// <param name="Key">The <see cref="DateResolver.CameraKey"/>.</param>
/// <param name="Images">How many present images it took.</param>
/// <param name="Offset">Its clock correction (zero: none).</param>
public sealed record CameraClock(string Key, int Images, TimeSpan Offset);

/// <summary>
/// Dates and output names for a whole project (REQ-NAME-01..06), recomputed from the
/// metadata, the settings and the manual edits; nothing of this is saved.
/// </summary>
public static class ProjectNaming
{
    /// <summary>
    /// The output extension until export profiles exist (#21): the default export is JPEG
    /// (ADR-0006), so every name ends in .jpg.
    /// </summary>
    public const string DefaultExtension = ".jpg";

    /// <summary>The dates and names of the exported images (present, not excluded), in file order.</summary>
    /// <param name="project">The project.</param>
    /// <param name="override">Plans as if this image had this manual name (null: automatic), to check a name before it is stored.</param>
    public static IReadOnlyList<NameRow> Plan(Project project, (string File, string? Name)? @override = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        var naming = project.Settings.ToNamingSettings(out _);
        var images = project.Images.Where(i => i.IsExportable).ToList();

        var dates = images.Select(i => Resolve(i, naming)).ToList();
        var requests = images.Select((image, n) => new NameRequest(
            image.File,
            Path.GetFileName(image.File),
            DefaultExtension,
            dates[n],
            @override is { } o && SourcePath.Comparer.Equals(o.File, image.File) ? o.Name : image.Edits.Name)).ToList();
        var names = NamePlanner.Plan(requests, naming.Undated);

        return images.Select((image, n) => new NameRow(image.File, dates[n], names[n], DateResolver.CameraKey(image.Metadata?.Make, image.Metadata?.Model))).ToList();
    }

    /// <summary>The name an image would get with <paramref name="name"/> as its manual name.</summary>
    public static NameResult? Check(Project project, string file, string? name) =>
        Plan(project, (file, string.IsNullOrWhiteSpace(name) ? null : name))
            .FirstOrDefault(r => SourcePath.Comparer.Equals(r.File, file))?.Name;

    /// <summary>The date of one image: the manual one, else the automatic one with the camera's correction.</summary>
    public static ResolvedDate Resolve(ProjectImage image, NamingSettings naming)
    {
        ArgumentNullException.ThrowIfNull(image);
        return DateResolver.Resolve(image.File, image.Metadata, image.Edits.Date, image.Identity.ModifiedUtc.LocalDateTime, naming);
    }

    /// <summary>The cameras of the present images, by key, with their corrections; offsets of cameras no longer in the folder are listed too.</summary>
    public static IReadOnlyList<CameraClock> Cameras(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var image in project.Images.Where(i => i.Status == ImageStatus.Present))
        {
            if (DateResolver.CameraKey(image.Metadata?.Make, image.Metadata?.Model) is { } key)
            {
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }
        foreach (string key in project.Settings.ClockOffsets.Keys)
        {
            counts.TryAdd(key, 0);
        }
        return counts
            .Select(kv => new CameraClock(kv.Key, kv.Value, project.Settings.ClockOffsets.GetValueOrDefault(kv.Key)))
            .OrderBy(c => c.Key, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>These settings with the camera's clock correction set; zero removes it.</summary>
    public static ProjectSettings WithClockOffset(this ProjectSettings settings, string camera, TimeSpan offset)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(camera);
        var offsets = new Dictionary<string, TimeSpan>(settings.ClockOffsets, StringComparer.OrdinalIgnoreCase);
        if (offset == TimeSpan.Zero)
        {
            offsets.Remove(camera);
        }
        else
        {
            offsets[camera] = offset;
        }
        return settings with { ClockOffsets = offsets };
    }
}
