using AlbumManager.Core.Localization;

namespace AlbumManager.Core.Tests.Export;

/// <summary>Gives the key itself, so tests can see which text was asked for.</summary>
internal sealed class KeyLocalizer : ILocalizer
{
    public string Get(string key) => key;

    public string Format(string key, params object?[] args) => key + "(" + string.Join(",", args) + ")";
}
