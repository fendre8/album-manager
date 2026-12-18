namespace AlbumManager.Imaging.Decoding;

/// <summary>The input formats the app accepts (REQ-IMP-01), by file extension.</summary>
public static class SupportedFormats
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".heic", ".heif",
    };

    public static IReadOnlyCollection<string> FileExtensions => Extensions;

    public static bool IsSupported(string path) => Extensions.Contains(Path.GetExtension(path));
}
