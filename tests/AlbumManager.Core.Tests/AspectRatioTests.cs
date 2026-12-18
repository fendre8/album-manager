using AlbumManager.Core.Model;

namespace AlbumManager.Core.Tests;

public class AspectRatioTests
{
    [Theory]
    [InlineData(3024, 4032, 2.0 / 3)] // iPhone portrait
    [InlineData(4032, 3024, 3.0 / 2)] // iPhone landscape
    [InlineData(1000, 1000, 3.0 / 2)] // square, default landscape
    public void Default_ratio_follows_image_orientation(int width, int height, double expected) =>
        Assert.Equal(expected, AspectRatio.Default.TargetWidthOverHeight(width, height), 10);

    [Fact]
    public void Square_can_be_treated_as_portrait() =>
        Assert.Equal(2.0 / 3, AspectRatio.Default.TargetWidthOverHeight(1000, 1000, squareAsLandscape: false), 10);

    [Fact]
    public void Other_print_ratios_are_supported() =>
        Assert.Equal(5.0 / 7, new AspectRatio(7, 5).TargetWidthOverHeight(1000, 2000), 10);

    [Theory]
    [InlineData(2, 3)]
    [InlineData(0, 1)]
    [InlineData(3, -2)]
    public void Invalid_ratios_are_rejected(int longSide, int shortSide) =>
        Assert.ThrowsAny<ArgumentException>(() => new AspectRatio(longSide, shortSide));
}
