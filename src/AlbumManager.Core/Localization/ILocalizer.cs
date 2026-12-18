namespace AlbumManager.Core.Localization;

/// <summary>
/// Gives user-visible strings by resource key (ADR-0005). View models and services never
/// contain literal UI text; XAML uses <c>x:Uid</c> for the same resources.
/// </summary>
public interface ILocalizer
{
    /// <summary>The string for <paramref name="key"/> in the current language.</summary>
    /// <remarks>A missing key returns the key itself in brackets, so it is visible but not fatal.</remarks>
    string Get(string key);

    /// <summary>The string for <paramref name="key"/>, formatted with the current culture.</summary>
    string Format(string key, params object?[] args);
}
