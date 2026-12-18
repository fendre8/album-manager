using System.Text;

namespace AlbumManager.Core.Import;

/// <summary>
/// File paths as the project stores them: relative to the source folder, '/' separated,
/// Unicode NFC (REQ-IMP-05: macOS and some sync tools write NFD names, which look the same
/// but compare different).
/// </summary>
public static class SourcePath
{
    /// <summary>The project form of <paramref name="fullPath"/> under <paramref name="root"/>.</summary>
    public static string ToRelative(string root, string fullPath)
    {
        string relative = Path.GetRelativePath(root, fullPath);
        if (relative == "." || relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            throw new ArgumentException($"'{fullPath}' is not under '{root}'.", nameof(fullPath));
        }
        return Normalize(relative);
    }

    /// <summary>NFC, '/' separators.</summary>
    public static string Normalize(string relativePath) =>
        relativePath.Replace('\\', '/').Normalize(NormalizationForm.FormC);

    /// <summary>
    /// Compares two project paths the way Windows compares file names: after NFC, ignoring case.
    /// </summary>
    public static StringComparer Comparer { get; } = new NfcComparer();

    private sealed class NfcComparer : StringComparer
    {
        public override int Compare(string? x, string? y) =>
            OrdinalIgnoreCase.Compare(x is null ? null : Normalize(x), y is null ? null : Normalize(y));

        public override bool Equals(string? x, string? y) => Compare(x, y) == 0;

        public override int GetHashCode(string obj) => OrdinalIgnoreCase.GetHashCode(Normalize(obj));
    }
}
