using System.Globalization;
using AlbumManager.Core.Localization;
using Microsoft.Windows.ApplicationModel.Resources;

namespace AlbumManager.App.Services;

/// <summary><see cref="ILocalizer"/> over the app's <c>Strings/&lt;locale&gt;/Resources.resw</c> (MRT Core).</summary>
/// <remarks>
/// The loader is created on first use: a <see cref="ResourceLoader"/> keeps the language that
/// was in effect when it was created, so it must not exist before <see cref="LanguageService.Apply"/>.
/// </remarks>
public sealed class ResourceLocalizer : ILocalizer
{
    private readonly Lazy<ResourceLoader> _loader = new(() => new ResourceLoader());

    public string Get(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        string value = _loader.Value.GetString(key);
        return string.IsNullOrEmpty(value) ? $"[{key}]" : value;
    }

    public string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);
}
