namespace AlbumManager.Core.Localization;

/// <summary>A language the user can choose. <see cref="Tag"/> is a BCP-47 tag; null means "follow Windows".</summary>
/// <param name="Tag">BCP-47 language tag, or null for the Windows display language.</param>
/// <param name="NativeName">The language's own name (endonym), shown untranslated.</param>
public sealed record LanguageOption(string? Tag, string NativeName);

/// <summary>The languages shipped with the app (REQ-NF-02).</summary>
public static class AppLanguages
{
    /// <summary>Shipped UI languages, in the order shown to the user.</summary>
    public static IReadOnlyList<LanguageOption> Shipped { get; } =
    [
        new("hu-HU", "Magyar"),
        new("en-US", "English"),
    ];

    /// <summary>
    /// The shipped tag that matches <paramref name="tag"/> (case-insensitive, also by the
    /// language part alone, so "hu" or "en-GB" match), or null if none does.
    /// </summary>
    public static string? Normalize(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return null;
        }

        string t = tag.Trim();
        var exact = Shipped.FirstOrDefault(l => string.Equals(l.Tag, t, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact.Tag;
        }

        string language = t.Split('-')[0];
        return Shipped.FirstOrDefault(l => l.Tag!.Split('-')[0].Equals(language, StringComparison.OrdinalIgnoreCase))?.Tag;
    }
}
