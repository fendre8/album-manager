using AlbumManager.Core.Localization;

namespace AlbumManager.Core.Tests.Localization;

public class AppLanguagesTests
{
    [Theory]
    [InlineData("hu-HU", "hu-HU")]
    [InlineData("HU-hu", "hu-HU")]
    [InlineData("hu", "hu-HU")]
    [InlineData("en-GB", "en-US")]
    [InlineData(" en-US ", "en-US")]
    [InlineData("de-DE", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalize_maps_to_a_shipped_language(string? tag, string? expected) =>
        Assert.Equal(expected, AppLanguages.Normalize(tag));

    [Fact]
    public void Hungarian_and_English_are_shipped() =>
        Assert.Equal(["hu-HU", "en-US"], AppLanguages.Shipped.Select(l => l.Tag));
}
