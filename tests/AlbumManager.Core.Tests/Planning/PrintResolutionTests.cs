using AlbumManager.Core.Export;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

public class PrintResolutionTests
{
    private static ExportProfile Profile(double longMm, double shortMm, int dpi) =>
        ExportProfile.Default with { PrintLongMm = longMm, PrintShortMm = shortMm, Dpi = dpi };

    [Theory]
    [InlineData(1772, 1181, 150, 100, 300)]   // 10×15 cm at 300 DPI: just enough
    [InlineData(1181, 1772, 150, 100, 300)]   // portrait: sides follow the orientation
    [InlineData(3000, 2000, 300, 200, 254)]   // 20×30 cm: 3000 px over 11.8 in
    [InlineData(3000, 1000, 300, 200, 127)]   // the short side limits
    [InlineData(0, 1000, 150, 100, 0)]
    public void Effective_dpi_is_the_lower_of_the_two_sides(int w, int h, double longMm, double shortMm, int dpi) =>
        Assert.Equal(dpi, Math.Round(PrintResolution.EffectiveDpi(w, h, Profile(longMm, shortMm, 300))));

    [Theory]
    [InlineData(1772, 1181, 300, 150, 100)]   // exactly 10×15 cm at 300 DPI
    [InlineData(4000, 2667, 300, 338, 225)]   // a 12 MP crop: up to about 22.5×33.8 cm
    [InlineData(4000, 2667, 200, 508, 338)]   // more at a lower DPI
    [InlineData(960, 640, 300, 81, 54)]       // a chat image: smaller than 10×15
    public void Largest_print_keeps_the_profile_shape_at_its_dpi(int w, int h, int dpi, double longMm, double shortMm) =>
        Assert.Equal((longMm, shortMm), PrintResolution.LargestPrint(w, h, Profile(150, 100, dpi)));

    [Fact]
    public void A_larger_profile_gets_the_same_largest_print_at_the_same_dpi()
    {
        var small = PrintResolution.LargestPrint(4000, 2667, Profile(150, 100, 300));
        var large = PrintResolution.LargestPrint(4000, 2667, Profile(300, 200, 300));

        Assert.Equal(small, large);
    }

    [Fact]
    public void The_printed_area_is_the_crop_or_the_padded_canvas()
    {
        var crop = new ImagePlan("a.jpg", 4000, 3000, FitMode.Crop, new CropRect(0, 166, 4000, 2667), null, CropFlags.None, Array.Empty<FaceBox>(), true);
        var pad = new ImagePlan("s.png", 1000, 1000, FitMode.Pad, null, new PadPlan(1500, 1000, 250, 0, new CropRect(0, 0, 1500, 1000)), CropFlags.None, Array.Empty<FaceBox>(), true);

        Assert.Equal(new CropRect(0, 166, 4000, 2667), PrintResolution.PrintedArea(crop));
        Assert.Equal(new CropRect(0, 0, 1500, 1000), PrintResolution.PrintedArea(pad));
    }
}
