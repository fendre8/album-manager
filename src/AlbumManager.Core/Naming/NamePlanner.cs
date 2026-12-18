using System.Globalization;
using AlbumManager.Core.Imaging;

namespace AlbumManager.Core.Naming;

/// <summary>What happens to an image without a capture date (REQ-NAME-06).</summary>
public enum UndatedPolicy
{
    /// <summary>Exported under its original name.</summary>
    KeepOriginalName,

    /// <summary>Left out of the export.</summary>
    Exclude,
}

/// <summary>One image to name.</summary>
/// <param name="Id">The image's key, e.g. its relative path.</param>
/// <param name="SourceName">The source file name.</param>
/// <param name="OutputExtension">The output extension including the dot, e.g. ".jpg" (decided by the export format).</param>
/// <param name="Date">The resolved date.</param>
/// <param name="ManualName">A name the user typed; the extension is added if missing.</param>
public sealed record NameRequest(string Id, string SourceName, string OutputExtension, ResolvedDate Date, string? ManualName = null);

/// <summary>How an output name was made.</summary>
public enum NameKind
{
    /// <summary><c>YYYYMMdd_HHmmss</c> from the capture date, maybe with <c>_2</c>, <c>_3</c>.</summary>
    Dated,

    /// <summary>The user's name.</summary>
    Manual,

    /// <summary>No date: the original name is kept.</summary>
    Original,

    /// <summary>No date and the policy leaves it out: no output.</summary>
    Excluded,
}

/// <summary>The output name of one image.</summary>
/// <param name="Id">The request's id.</param>
/// <param name="OutputName">The output file name, or null when excluded or invalid.</param>
/// <param name="Kind">How it was made.</param>
/// <param name="Problem">For a manual name: why it cannot be used.</param>
/// <param name="ConflictsWith">For a manual name that another manual name already uses: that image's id.</param>
public sealed record NameResult(string Id, string? OutputName, NameKind Kind, FileNameProblem Problem = FileNameProblem.None, string? ConflictsWith = null)
{
    public bool IsValid => Problem == FileNameProblem.None && ConflictsWith is null;
}

/// <summary>
/// Output names for a whole export (REQ-NAME-01, -05, -06), ported from
/// <c>scripts/rename/plan.py</c>: <c>YYYYMMdd_HHmmss</c> from the capture date (a date
/// without time gives <c>_000000</c>); images of the same second get <c>_2</c>, <c>_3</c> in
/// capture order, where a source already named exactly like the base keeps the plain name
/// and the rest follow by source name. Names are unique case-insensitively over the export:
/// manual names and kept original names are reserved first, and a generated name that would
/// clash takes the next free suffix.
/// </summary>
public static class NamePlanner
{
    public static IReadOnlyList<NameResult> Plan(IReadOnlyList<NameRequest> requests, UndatedPolicy undated = UndatedPolicy.KeepOriginalName)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var results = new NameResult?[requests.Count];
        var taken = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // name → id

        // 1. Manual names: validated and reserved, in input order.
        for (int i = 0; i < requests.Count; i++)
        {
            var r = requests[i];
            if (r.ManualName is not { } manual)
            {
                continue;
            }
            string name = WithExtension(manual.Trim(), r.OutputExtension);
            // A name that is only the extension (or nothing) is empty.
            var problem = Path.GetFileNameWithoutExtension(name).Trim().Length == 0 ? FileNameProblem.Empty : FileNameRules.Check(name);
            if (problem != FileNameProblem.None)
            {
                results[i] = new NameResult(r.Id, null, NameKind.Manual, problem);
            }
            else if (taken.TryGetValue(name, out string? other))
            {
                results[i] = new NameResult(r.Id, name, NameKind.Manual, ConflictsWith: other);
            }
            else
            {
                taken[name] = r.Id;
                results[i] = new NameResult(r.Id, name, NameKind.Manual);
            }
        }

        // 2. Undated images: excluded, or their original name reserved (suffixed if taken).
        for (int i = 0; i < requests.Count; i++)
        {
            var r = requests[i];
            if (results[i] is not null || r.Date.HasDate)
            {
                continue;
            }
            if (undated == UndatedPolicy.Exclude)
            {
                results[i] = new NameResult(r.Id, null, NameKind.Excluded);
                continue;
            }
            string original = Path.GetFileName(r.SourceName);
            string stem = Path.GetFileNameWithoutExtension(original);
            // The exact original name when the extension stays the same (as plan.py keeps it).
            string first = string.Equals(Path.GetExtension(original), r.OutputExtension, StringComparison.OrdinalIgnoreCase)
                ? original
                : stem + r.OutputExtension;
            results[i] = new NameResult(r.Id, Reserve(taken, first, stem, r.OutputExtension, r.Id), NameKind.Original);
        }

        // 3. Dated images, grouped by base name; in a group, a source already named exactly
        //    <base> comes first, then by source name (ordinal, like Python's sort).
        var dated = Enumerable.Range(0, requests.Count)
            .Where(i => results[i] is null)
            .GroupBy(i => BaseName(requests[i].Date.Date!))
            .OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var group in dated)
        {
            var ordered = group
                .OrderBy(i => !string.Equals(Path.GetFileNameWithoutExtension(requests[i].SourceName), group.Key, StringComparison.Ordinal))
                .ThenBy(i => Path.GetFileName(requests[i].SourceName), StringComparer.Ordinal);
            int n = 1;
            foreach (int i in ordered)
            {
                var r = requests[i];
                string name;
                do
                {
                    name = group.Key + (n == 1 ? "" : $"_{n}") + r.OutputExtension;
                    n++;
                }
                while (taken.ContainsKey(name));
                taken[name] = r.Id;
                results[i] = new NameResult(r.Id, name, NameKind.Dated);
            }
        }

        return results!;
    }

    /// <summary><c>YYYYMMdd_HHmmss</c> of a capture date (day precision gives <c>_000000</c>).</summary>
    public static string BaseName(CaptureDate date)
    {
        ArgumentNullException.ThrowIfNull(date);
        return date.Local.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
    }

    private static string WithExtension(string name, string extension) =>
        name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? name : name + extension;

    private static string Reserve(Dictionary<string, string> taken, string first, string stem, string extension, string id)
    {
        string name = first;
        for (int n = 2; taken.ContainsKey(name); n++)
        {
            name = $"{stem}_{n}{extension}";
        }
        taken[name] = id;
        return name;
    }
}
