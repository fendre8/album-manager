using System.Globalization;
using AlbumManager.Core.Localization;
using Microsoft.Windows.Globalization;

namespace AlbumManager.App.Services;

/// <summary>
/// Applies the UI language at startup (REQ-NF-02). Must run before any XAML with
/// <c>x:Uid</c> is loaded; a change takes effect after a restart.
/// </summary>
public static class LanguageService
{
    /// <summary>
    /// Sets the resource language and the .NET cultures to <paramref name="tag"/>, or leaves
    /// both to Windows when it is null.
    /// </summary>
    public static void Apply(string? tag)
    {
        string? language = AppLanguages.Normalize(tag);
        if (language is not null)
        {
            // The Windows App SDK version rejects an empty string (E_INVALIDARG), unlike
            // Windows.Globalization; leaving it unset follows the Windows display language.
            ApplicationLanguages.PrimaryLanguageOverride = language;

            var culture = CultureInfo.GetCultureInfo(language);
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }
    }
}
