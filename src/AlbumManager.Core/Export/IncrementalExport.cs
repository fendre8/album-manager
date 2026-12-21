using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Export;

/// <summary>
/// The inputs of one output as a short hash (#64): the source file (path, size and modification
/// time), the output name, the rotation, the fit with its crop or pad, and the profile settings
/// that change the written pixels or bytes. Any change gives another fingerprint.
/// </summary>
public static class ExportFingerprint
{
    /// <summary>
    /// Raised when the renderer writes other bytes for the same inputs (e.g. a new encoder
    /// setting), so outputs of an older app version are written again.
    /// </summary>
    public const int RendererVersion = 1;

    /// <summary>The fingerprint of <paramref name="job"/>; <paramref name="source"/> null means the photo is not there.</summary>
    public static string Of(ExportJob job, FileIdentity? source, ExportProfile profile, CropSettings crop) =>
        Hash(Describe(job, source, profile, crop));

    /// <summary>The inputs as text, one per line (what is hashed; also handy in a test failure).</summary>
    public static string Describe(ExportJob job, FileIdentity? source, ExportProfile profile, CropSettings crop)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(crop);
        var plan = job.Plan;
        var text = new StringBuilder();
        void Line(FormattableString line) => text.Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');

        Line($"renderer={RendererVersion}");
        Line($"source={job.File}");
        Line($"sourceFile={(source is null ? "missing" : Invariant($"{source.Size}@{source.ModifiedUtc.ToUnixTimeSeconds()}"))}");
        Line($"output={job.OutputName}");
        Line($"rotation={((job.Rotation % 360) + 360) % 360}");
        Line($"fit={plan.Fit} {plan.Width}x{plan.Height}");
        if (plan.Crop is { } c)
        {
            Line($"crop={c.X},{c.Y} {c.Width}x{c.Height}");
        }
        if (plan.Pad is { } p)
        {
            Line($"pad={p.CanvasWidth}x{p.CanvasHeight} @{p.ImageX},{p.ImageY} window={p.Window.X},{p.Window.Y} {p.Window.Width}x{p.Window.Height}");
        }
        if (plan.Fit == FitMode.PadTrim)
        {
            // The trim is decided from the pixels at export, with these settings.
            Line($"trim={crop.Aspect} squareAsLandscape={crop.SquareAsLandscape}");
        }

        bool png = string.Equals(Path.GetExtension(job.OutputName), ".png", StringComparison.OrdinalIgnoreCase);
        if (!png)
        {
            Line($"jpeg={profile.JpegQuality} chroma={profile.Chroma}");
        }
        if (plan.Fit != FitMode.Crop)
        {
            Line($"padColor={profile.PadColor.Trim().ToUpperInvariant()}");
        }
        Line($"color={profile.ColorSpace}");
        Line($"exif={profile.KeepExif} stripGps={profile.KeepExif && profile.StripGps}");
        return text.ToString();
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static string Hash(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
}

/// <summary>What a re-export would do with one image.</summary>
public enum ExportChangeKind
{
    /// <summary>No output of this name yet.</summary>
    New,

    /// <summary>Its inputs changed, or its output was changed or deleted by hand: written again.</summary>
    Changed,

    /// <summary>Written by an earlier export from the same inputs and not touched since: left alone.</summary>
    Unchanged,

    /// <summary>A file of this name is there, but no export recorded it: replaced only on a yes (REQ-EXP-02).</summary>
    Unrecorded,
}

/// <summary>Why an image counts as changed.</summary>
public enum ExportChangeReason
{
    None,

    /// <summary>The source file, the crop, rotation, fit, name or the profile changed.</summary>
    Inputs,

    /// <summary>The output was changed by hand since it was written.</summary>
    OutputEdited,

    /// <summary>The output was deleted since it was written.</summary>
    OutputMissing,
}

/// <summary>One image of a re-export.</summary>
/// <param name="Job">The job.</param>
/// <param name="Kind">What will happen to it.</param>
/// <param name="Reason">Why it is changed.</param>
/// <param name="Fingerprint">Its inputs now.</param>
/// <param name="Recorded">What the last export recorded for its output name.</param>
public sealed record ExportChange(ExportJob Job, ExportChangeKind Kind, ExportChangeReason Reason, string Fingerprint, ManifestEntry? Recorded);

/// <summary>
/// The plan of a re-export into a folder (#64): every job as new, changed, unchanged or
/// unrecorded, and the outputs of earlier exports that this one no longer makes.
/// </summary>
/// <param name="OutputFolder">The output folder.</param>
/// <param name="Items">One per job, in job order.</param>
/// <param name="Obsolete">Recorded outputs still in the folder whose image is now excluded, renamed or gone.</param>
public sealed record ExportChangeSet(string OutputFolder, IReadOnlyList<ExportChange> Items, IReadOnlyList<ManifestEntry> Obsolete)
{
    public int NewCount => Count(ExportChangeKind.New);

    public int ChangedCount => Count(ExportChangeKind.Changed);

    public int UnchangedCount => Count(ExportChangeKind.Unchanged);

    public int UnrecordedCount => Count(ExportChangeKind.Unrecorded);

    /// <summary>Nothing was exported into the folder before: no plan to show, everything is new.</summary>
    public bool IsFresh => Obsolete.Count == 0 && Items.All(i => i.Kind == ExportChangeKind.New);

    /// <summary>The change of a job's image.</summary>
    public ExportChange? Of(string file) => Items.FirstOrDefault(i => i.Job.File == file);

    private int Count(ExportChangeKind kind) => Items.Count(i => i.Kind == kind);
}

/// <summary>How much an export writes.</summary>
public enum ExportMode
{
    /// <summary>Only new and changed images (the default for a folder exported into before).</summary>
    Changes,

    /// <summary>Every image again, as before incremental export.</summary>
    RewriteAll,
}

/// <summary>What happens to obsolete outputs.</summary>
public enum ObsoleteAction
{
    Keep,
    Delete,

    /// <summary>Moved to a dated <c>obsolete-…</c> subfolder.</summary>
    Move,
}

/// <summary>What the export writes, decided from the plan and the user's choice.</summary>
/// <param name="Replace">Images whose existing output may be replaced.</param>
/// <param name="Unchanged">Images that are not written, with their outcome (the recorded output).</param>
public sealed record ExportWork(IReadOnlySet<string> Replace, IReadOnlyDictionary<string, ExportOutcome> Unchanged)
{
    /// <summary>Everything written, existing outputs replaced or kept (the export before #64).</summary>
    public static ExportWork All(ExportBatch batch, bool replaceExisting)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var replace = replaceExisting ? batch.Jobs.Select(j => j.File).ToHashSet(StringComparer.Ordinal) : new HashSet<string>(StringComparer.Ordinal);
        return new ExportWork(replace, new Dictionary<string, ExportOutcome>(StringComparer.Ordinal));
    }
}

/// <summary>What clearing the obsolete outputs did.</summary>
/// <param name="Cleared">Output names deleted or moved.</param>
/// <param name="Failed">Output names that could not be, with the error.</param>
/// <param name="Folder">The folder they were moved to, if they were.</param>
public sealed record ObsoleteResult(IReadOnlyList<string> Cleared, IReadOnlyList<(string Output, string Error)> Failed, string? Folder);

/// <summary>
/// Incremental re-export (#64): compares an export with what the last export into the same
/// folder recorded, decides what to write, records what was written, and clears the outputs
/// that are no longer part of the export.
/// </summary>
public static class IncrementalExport
{
    /// <summary>Prefix of the dated subfolder that takes the new and changed files, to send them on their own.</summary>
    public const string ChangesFolderPrefix = "changes-";

    /// <summary>Prefix of the dated subfolder that takes obsolete outputs when they are moved.</summary>
    public const string ObsoleteFolderPrefix = "obsolete-";

    /// <summary>The identity of a file, or null if it is not there (the file system).</summary>
    public static FileIdentity? IdentifyFile(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? FileIdentity.Of(info) : null;
    }

    /// <summary>The plan of exporting <paramref name="batch"/> into a folder that holds <paramref name="manifest"/>.</summary>
    /// <param name="batch">The export.</param>
    /// <param name="manifest">What the last export into the folder recorded.</param>
    /// <param name="profile">The project's export profile.</param>
    /// <param name="crop">The project's crop settings.</param>
    /// <param name="identify">Size and time of a file by full path, null if it is not there (the file system by default).</param>
    public static ExportChangeSet Compare(ExportBatch batch, ExportManifest manifest, ExportProfile profile, CropSettings crop, Func<string, FileIdentity?>? identify = null)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(manifest);
        identify ??= IdentifyFile;
        var items = new List<ExportChange>(batch.Jobs.Count);
        foreach (var job in batch.Jobs)
        {
            string fingerprint = ExportFingerprint.Of(job, identify(job.SourcePath), profile, crop);
            var output = identify(Path.Combine(batch.OutputFolder, job.OutputName));
            var recorded = manifest.Find(job.OutputName);
            var (kind, reason) = (recorded, output) switch
            {
                (null, null) => (ExportChangeKind.New, ExportChangeReason.None),
                (null, _) => (ExportChangeKind.Unrecorded, ExportChangeReason.None),
                (_, null) => (ExportChangeKind.Changed, ExportChangeReason.OutputMissing),
                _ when recorded.Fingerprint != fingerprint => (ExportChangeKind.Changed, ExportChangeReason.Inputs),
                _ when !output.Matches(recorded.Identity) => (ExportChangeKind.Changed, ExportChangeReason.OutputEdited),
                _ => (ExportChangeKind.Unchanged, ExportChangeReason.None),
            };
            items.Add(new ExportChange(job, kind, reason, fingerprint, recorded));
        }

        var planned = batch.Jobs.Select(j => j.OutputName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var obsolete = manifest.Entries
            .Where(e => !planned.Contains(e.Output) && identify(Path.Combine(batch.OutputFolder, e.Output)) is not null)
            .ToList();
        return new ExportChangeSet(batch.OutputFolder, items, obsolete);
    }

    /// <summary>What to write for the chosen mode.</summary>
    /// <param name="changes">The plan.</param>
    /// <param name="mode">Only the changes, or everything again.</param>
    /// <param name="replaceUnrecorded">Files of the same name that no export recorded are replaced (else kept, and those images skipped).</param>
    public static ExportWork Decide(ExportChangeSet changes, ExportMode mode, bool replaceUnrecorded)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var replace = new HashSet<string>(StringComparer.Ordinal);
        var unchanged = new Dictionary<string, ExportOutcome>(StringComparer.Ordinal);
        foreach (var item in changes.Items)
        {
            switch (item.Kind)
            {
                case ExportChangeKind.Unchanged when mode == ExportMode.Changes:
                    var r = item.Recorded!;
                    unchanged[item.Job.File] = new ExportOutcome(item.Job.File, Path.Combine(changes.OutputFolder, item.Job.OutputName), r.Width, r.Height, ExportItemStatus.Unchanged);
                    break;
                case ExportChangeKind.Unrecorded when !replaceUnrecorded:
                    break;
                case ExportChangeKind.New:
                    // Nothing to replace; one that appears meanwhile is kept.
                    break;
                default:
                    replace.Add(item.Job.File);
                    break;
            }
        }
        return new ExportWork(replace, unchanged);
    }

    /// <summary>
    /// The manifest after an export: the written outputs recorded as they are now in the folder,
    /// the cleared ones and the ones no longer in the folder forgotten. Kept and failed images keep
    /// what was recorded before (a failed image is tried again next time).
    /// </summary>
    public static ExportManifest Record(
        ExportManifest manifest,
        ExportChangeSet changes,
        IEnumerable<ExportOutcome> outcomes,
        IEnumerable<string>? cleared = null,
        Func<string, FileIdentity?>? identify = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(outcomes);
        identify ??= IdentifyFile;
        string outputFolder = changes.OutputFolder;
        var written = new List<ManifestEntry>();
        foreach (var outcome in outcomes.Where(o => o.Status == ExportItemStatus.Written))
        {
            if (changes.Of(outcome.File) is not { } change
                || identify(Path.Combine(outputFolder, change.Job.OutputName)) is not { } file)
            {
                continue;
            }
            written.Add(new ManifestEntry(change.Job.OutputName, change.Job.File, change.Fingerprint, outcome.Width, outcome.Height, file.Size, file.ModifiedUtc));
        }
        var gone = manifest.Entries
            .Where(e => identify(Path.Combine(outputFolder, e.Output)) is null)
            .Select(e => e.Output);
        return manifest.With(written, gone.Concat(cleared ?? []));
    }

    /// <summary>Deletes the obsolete outputs, or moves them to a dated <c>obsolete-…</c> subfolder.</summary>
    public static ObsoleteResult ClearObsolete(string outputFolder, IReadOnlyList<ManifestEntry> obsolete, ObsoleteAction action, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(outputFolder);
        ArgumentNullException.ThrowIfNull(obsolete);
        var cleared = new List<string>();
        var failed = new List<(string, string)>();
        if (action == ObsoleteAction.Keep || obsolete.Count == 0)
        {
            return new ObsoleteResult(cleared, failed, null);
        }
        string? folder = action == ObsoleteAction.Move ? DatedFolder(outputFolder, ObsoleteFolderPrefix, now) : null;
        foreach (var entry in obsolete)
        {
            string path = Path.Combine(outputFolder, entry.Output);
            try
            {
                if (folder is null)
                {
                    File.Delete(path);
                }
                else
                {
                    Directory.CreateDirectory(folder);
                    File.Move(path, Path.Combine(folder, entry.Output));
                }
                cleared.Add(entry.Output);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                failed.Add((entry.Output, e.Message));
            }
        }
        return new ObsoleteResult(cleared, failed, cleared.Count > 0 ? folder : null);
    }

    /// <summary>
    /// Copies the outputs written by this export into a dated <c>changes-…</c> subfolder, so they
    /// can be sent to the lab on their own. Returns the folder, or null when nothing was written.
    /// </summary>
    public static string? CopyChanges(string outputFolder, IEnumerable<ExportOutcome> outcomes, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(outputFolder);
        ArgumentNullException.ThrowIfNull(outcomes);
        var written = outcomes.Where(o => o is { Status: ExportItemStatus.Written, OutputPath: not null }).ToList();
        if (written.Count == 0)
        {
            return null;
        }
        string folder = DatedFolder(outputFolder, ChangesFolderPrefix, now);
        Directory.CreateDirectory(folder);
        foreach (var outcome in written)
        {
            string target = Path.Combine(folder, Path.GetFileName(outcome.OutputPath!));
            File.Copy(outcome.OutputPath!, target, overwrite: true);
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(outcome.OutputPath!));
        }
        return folder;
    }

    // A subfolder named by the local time, made unique if an export ran in the same second.
    private static string DatedFolder(string outputFolder, string prefix, DateTime now)
    {
        string name = prefix + now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
        string folder = Path.Combine(outputFolder, name);
        for (int i = 2; Directory.Exists(folder); i++)
        {
            folder = Path.Combine(outputFolder, Invariant($"{name}-{i}"));
        }
        return folder;
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
