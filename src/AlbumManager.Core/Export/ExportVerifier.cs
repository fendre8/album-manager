using System.Globalization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Export;

/// <summary>What is wrong with an output (REQ-EXP-05), as <c>scripts/crop/verify.py</c> checks it.</summary>
public enum VerifyProblem
{
    /// <summary>An included image has no output: its export failed, or its name cannot be used.</summary>
    NoOutput,

    /// <summary>The output file is not in the folder.</summary>
    Missing,

    /// <summary>The output file cannot be read as an image.</summary>
    Unreadable,

    /// <summary>The output carries an EXIF orientation, so a viewer would turn it again.</summary>
    NotUpright,

    /// <summary>Portrait where landscape was planned, or the other way round.</summary>
    WrongOrientation,

    /// <summary>The sides are not in the print ratio (more than one pixel of rounding off).</summary>
    WrongRatio,

    /// <summary>Fewer pixels than the planned crop or canvas.</summary>
    SmallerThanPlanned,

    /// <summary>Another size than planned (e.g. an existing file made with other settings was kept).</summary>
    WrongSize,
}

/// <summary>One problem found.</summary>
/// <param name="File">The image, relative to the source folder.</param>
/// <param name="Problem">What is wrong.</param>
/// <param name="Detail">Numbers or the error message, for the report.</param>
public sealed record VerifyFinding(string File, VerifyProblem Problem, string Detail = "");

/// <summary>What a written file is, as read back from the folder.</summary>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
/// <param name="Orientation">The EXIF orientation tag, 0 if there is none.</param>
public sealed record OutputFacts(int Width, int Height, int Orientation);

/// <summary>The verification of an export.</summary>
/// <param name="Checked">Outputs read back.</param>
/// <param name="Findings">Problems, in file order.</param>
/// <param name="OtherFiles">Images in the folder that this export did not plan (e.g. from an earlier export with other names).</param>
public sealed record VerifyResult(int Checked, IReadOnlyList<VerifyFinding> Findings, IReadOnlyList<string> OtherFiles)
{
    public bool IsClean => Findings.Count == 0;

    /// <summary>The findings of one image.</summary>
    public IEnumerable<VerifyFinding> Of(string file) => Findings.Where(f => f.File == file);
}

/// <summary>
/// Checks written outputs against their plans (REQ-EXP-05, ports <c>verify.py</c> and
/// <c>pixcmp.py</c>): upright, the planned orientation, the print ratio, and not smaller than
/// the planned crop. Reading the files is the caller's part.
/// </summary>
public static class ExportVerifier
{
    /// <summary>
    /// The size the output must have: the crop, the pad canvas, or for pad-trim (decided at export
    /// from the pixels) the written (or recorded) size if known; null when only the ratio can be checked.
    /// </summary>
    public static (int Width, int Height)? ExpectedSize(ExportJob job, ExportOutcome? outcome)
    {
        ArgumentNullException.ThrowIfNull(job);
        var plan = job.Plan;
        if (plan.Fit == FitMode.PadTrim)
        {
            return outcome is { Status: ExportItemStatus.Written or ExportItemStatus.Unchanged, Width: > 0 } o ? (o.Width, o.Height) : null;
        }
        if (plan.Fit == FitMode.Pad && plan.Pad is { } pad)
        {
            return (pad.CanvasWidth, pad.CanvasHeight);
        }
        return plan.Crop is { } crop ? (crop.Width, crop.Height) : null;
    }

    /// <summary>
    /// Whether the sides are in the ratio: exact up to the one pixel a planner rounds (the reference
    /// allows <c>|long·s − short·l| ≤ 3</c> for 3:2). Either orientation.
    /// </summary>
    public static bool HasRatio(int width, int height, AspectRatio aspect)
    {
        int g = Gcd(aspect.LongSide, aspect.ShortSide);
        long l = aspect.LongSide / g, s = aspect.ShortSide / g;
        long longSide = Math.Max(width, height), shortSide = Math.Min(width, height);
        return Math.Abs((longSide * s) - (shortSide * l)) <= Math.Max(l, s);
    }

    /// <summary>The problems of one output.</summary>
    /// <param name="job">What was planned.</param>
    /// <param name="outcome">What the export did, if it ran for this image.</param>
    /// <param name="facts">The file as read back; null when it is not there.</param>
    /// <param name="settings">The project's crop settings (ratio, square orientation).</param>
    public static IReadOnlyList<VerifyFinding> Check(ExportJob job, ExportOutcome? outcome, OutputFacts? facts, CropSettings settings)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(settings);
        if (outcome is { Status: ExportItemStatus.Failed } failed)
        {
            return [new VerifyFinding(job.File, VerifyProblem.NoOutput, failed.Error ?? "")];
        }
        if (facts is null)
        {
            return [new VerifyFinding(job.File, VerifyProblem.Missing, job.OutputName)];
        }

        var findings = new List<VerifyFinding>();
        var (w, h) = (facts.Width, facts.Height);
        string size = Size(w, h);
        if (facts.Orientation is not (0 or 1))
        {
            findings.Add(new VerifyFinding(job.File, VerifyProblem.NotUpright, facts.Orientation.ToString(CultureInfo.InvariantCulture)));
        }

        var plan = job.Plan;
        double target = settings.Aspect.TargetWidthOverHeight(plan.Width, plan.Height, settings.SquareAsLandscape);
        if (target != 1 && (w > h) != (target > 1) && w != h)
        {
            findings.Add(new VerifyFinding(job.File, VerifyProblem.WrongOrientation, size));
        }
        if (!HasRatio(w, h, settings.Aspect))
        {
            findings.Add(new VerifyFinding(job.File, VerifyProblem.WrongRatio, $"{size} ≠ {settings.Aspect}"));
        }
        if (ExpectedSize(job, outcome) is { } expected && (w, h) != expected)
        {
            // Fewer pixels than planned; a turned or otherwise different size is told apart.
            var problem = (long)w * h < (long)expected.Width * expected.Height ? VerifyProblem.SmallerThanPlanned : VerifyProblem.WrongSize;
            findings.Add(new VerifyFinding(job.File, problem, $"{size} ≠ {Size(expected.Width, expected.Height)}"));
        }
        return findings;
    }

    /// <summary>
    /// The verification of a whole export: every job's output (by <paramref name="read"/>), and
    /// the included images that got none.
    /// </summary>
    /// <param name="batch">The export.</param>
    /// <param name="outcomes">What the export did, by file; null to verify the folder as it is.</param>
    /// <param name="settings">The project's crop settings.</param>
    /// <param name="read">Reads an output file; null if it is not there, throws <see cref="InvalidDataException"/> if it is not an image.</param>
    /// <param name="folderImages">The image file names in the output folder.</param>
    public static VerifyResult Verify(
        ExportBatch batch,
        IReadOnlyDictionary<string, ExportOutcome>? outcomes,
        CropSettings settings,
        Func<string, OutputFacts?> read,
        IEnumerable<string> folderImages)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(read);
        var findings = new List<VerifyFinding>();
        int checkedCount = 0;
        foreach (var job in batch.Jobs)
        {
            ExportOutcome? outcome = null;
            outcomes?.TryGetValue(job.File, out outcome);
            OutputFacts? facts = null;
            if (outcome is not { Status: ExportItemStatus.Failed })
            {
                try
                {
                    facts = read(Path.Combine(batch.OutputFolder, job.OutputName));
                    checkedCount += facts is null ? 0 : 1;
                }
                catch (InvalidDataException e)
                {
                    findings.Add(new VerifyFinding(job.File, VerifyProblem.Unreadable, e.Message));
                    continue;
                }
            }
            findings.AddRange(Check(job, outcome, facts, settings));
        }
        findings.AddRange(batch.Skipped
            .Where(s => s.Reason != ExportSkipReason.Undated)
            .Select(s => new VerifyFinding(s.File, VerifyProblem.NoOutput, s.Reason.ToString())));

        var planned = batch.Jobs.Select(j => j.OutputName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var others = folderImages.Where(f => !planned.Contains(f)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var ordered = findings.OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Problem).ToList();
        return new VerifyResult(checkedCount, ordered, others);
    }

    private static string Size(int w, int h) => string.Create(CultureInfo.InvariantCulture, $"{w}×{h}");

    private static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
}
