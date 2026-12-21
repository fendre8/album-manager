using System.Globalization;
using System.Text;
using AlbumManager.Core.Localization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Export;

/// <summary>
/// The export report (REQ-EXP-04): one row per included image with the source, the output, the
/// sizes, the fit, the crop or canvas, the DPI it gets at the print size, the flags, the date source, what happened and what the
/// verification found. CSV for Excel: <c>;</c>-separated, UTF-8 with BOM, in the app's language.
/// </summary>
public static class ExportReport
{
    /// <summary>The report's file name, in the output folder.</summary>
    public const string FileName = "export-report.csv";

    private static readonly string[] Columns =
        ["Source", "Output", "Status", "SourceSize", "OutputSize", "Fit", "Area", "Dpi", "Flags", "DateSource", "Date", "Check"];

    /// <summary>The report as CSV text (without the BOM, which <see cref="Write"/> adds).</summary>
    /// <param name="batch">The export.</param>
    /// <param name="outcomes">What the export did, by file (images without one were not started).</param>
    /// <param name="verify">The verification, if it ran.</param>
    /// <param name="l">Texts: <c>Report_*</c> keys.</param>
    public static string ToCsv(ExportBatch batch, IReadOnlyDictionary<string, ExportOutcome> outcomes, VerifyResult? verify, ILocalizer l)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(outcomes);
        ArgumentNullException.ThrowIfNull(l);
        var csv = new StringBuilder();
        Line(csv, Columns.Select(c => l.Get($"Report_{c}")));

        var rows = batch.Jobs.Select(j => (j.File, Job: (ExportJob?)j, Skip: (ExportSkip?)null))
            .Concat(batch.Skipped.Select(s => (s.File, Job: (ExportJob?)null, Skip: (ExportSkip?)s)))
            .OrderBy(r => r.File, StringComparer.Ordinal);
        foreach (var (file, job, skip) in rows)
        {
            string check = verify is null ? "" : string.Join(", ", verify.Of(file).Select(f => Finding(f, l)));
            if (verify is not null && check.Length == 0 && job is not null)
            {
                check = l.Get("Report_CheckOk");
            }
            if (job is not null)
            {
                outcomes.TryGetValue(file, out var outcome);
                var plan = job.Plan;
                Line(csv,
                [
                    file,
                    job.OutputName,
                    l.Get($"Report_Status_{(outcome?.Status.ToString() ?? "NotStarted")}"),
                    Size(plan.Width, plan.Height),
                    outcome is { Width: > 0 } o ? Size(o.Width, o.Height) : "",
                    l.Get($"Report_Fit_{plan.Fit}"),
                    Area(plan),
                    Dpi(plan, batch.EffectiveProfile),
                    Flags(plan.Flags, l),
                    Source(job.Date, l),
                    Date(job.Date),
                    outcome is { Status: ExportItemStatus.Failed, Error: { } error } && check.Length == 0 ? error : check,
                ]);
            }
            else
            {
                Line(csv,
                [
                    file, "", l.Get($"Report_Skip_{skip!.Reason}"), "", "", "", "", "", "",
                    Source(skip.Date, l), Date(skip.Date), check,
                ]);
            }
        }
        return csv.ToString();
    }

    /// <summary>Writes the report into the output folder (temporary file, then replace) and returns its path.</summary>
    public static string Write(ExportBatch batch, IReadOnlyDictionary<string, ExportOutcome> outcomes, VerifyResult? verify, ILocalizer l)
    {
        ArgumentNullException.ThrowIfNull(batch);
        string path = Path.Combine(batch.OutputFolder, FileName);
        string temp = path + ".tmp";
        File.WriteAllText(temp, ToCsv(batch, outcomes, verify, l), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        File.Move(temp, path, overwrite: true);
        return path;
    }

    /// <summary>A finding as text: what is wrong, then the numbers.</summary>
    public static string Finding(VerifyFinding finding, ILocalizer l)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(l);
        string what = l.Get($"Verify_{finding.Problem}");
        string detail = finding.Problem == VerifyProblem.NoOutput && Enum.TryParse<ExportSkipReason>(finding.Detail, out var reason)
            ? l.Get($"Report_Skip_{reason}")
            : finding.Detail;
        return detail.Length == 0 ? what : $"{what} ({detail})";
    }

    private static string Area(ImagePlan plan) => plan switch
    {
        { Crop: { } c } => Invariant($"{c.X},{c.Y} {c.Width}×{c.Height}"),
        { Pad: { } p } => Invariant($"{p.CanvasWidth}×{p.CanvasHeight} @ {p.ImageX},{p.ImageY}"),
        _ => "",
    };

    // Whole DPI, rounded: the pixels per inch the printed area gets at the profile's print size.
    private static string Dpi(ImagePlan plan, ExportProfile profile) =>
        PrintResolution.PrintedArea(plan) is { } area
            ? Math.Round(PrintResolution.EffectiveDpi(area.Width, area.Height, profile)).ToString(CultureInfo.InvariantCulture)
            : "";

    private static string Flags(CropFlags flags, ILocalizer l) =>
        string.Join(", ", Enum.GetValues<CropFlags>().Where(f => f != CropFlags.None && flags.HasFlag(f)).Select(f => l.Get($"Report_Flag_{f}")));

    private static string Source(ResolvedDate? date, ILocalizer l) =>
        date is null ? "" : l.Get($"Report_DateSource_{date.Source}");

    private static string Date(ResolvedDate? date) =>
        date?.Date?.Local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "";

    private static string Size(int w, int h) => Invariant($"{w}×{h}");

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    // Excel's CSV: quoted when the field holds the separator, a quote or a line break.
    private static void Line(StringBuilder csv, IEnumerable<string> fields)
    {
        csv.AppendJoin(';', fields.Select(f => f.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? "\"" + f.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : f));
        csv.Append("\r\n");
    }
}
