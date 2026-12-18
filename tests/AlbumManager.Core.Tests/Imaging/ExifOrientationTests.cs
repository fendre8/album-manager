using AlbumManager.Core.Imaging;

namespace AlbumManager.Core.Tests.Imaging;

public class ExifOrientationTests
{
    [Theory]
    [InlineData(1, 4032, 3024)]
    [InlineData(2, 4032, 3024)]
    [InlineData(3, 4032, 3024)]
    [InlineData(4, 4032, 3024)]
    [InlineData(5, 3024, 4032)]
    [InlineData(6, 3024, 4032)]
    [InlineData(7, 3024, 4032)]
    [InlineData(8, 3024, 4032)]
    public void Upright_size_swaps_for_values_5_to_8(int tag, int expectedWidth, int expectedHeight)
    {
        var (width, height) = ExifOrientationExtensions.FromTag(tag).UprightSize(4032, 3024);

        Assert.Equal((expectedWidth, expectedHeight), (width, height));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(9)]
    public void Missing_or_invalid_tag_means_normal(int? tag) =>
        Assert.Equal(ExifOrientation.Normal, ExifOrientationExtensions.FromTag(tag));
}
