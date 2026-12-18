using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

public class PadPlannerTests
{
    [Theory]
    [InlineData(1080, 2340, 1560, 2340, 240, 0)]   // portrait phone screenshot → 2:3, bars left/right
    [InlineData(2340, 1080, 2340, 1560, 0, 240)]   // landscape → 3:2, bars top/bottom
    [InlineData(1000, 1000, 1500, 1000, 250, 0)]   // square → landscape by default
    [InlineData(1200, 1800, 1200, 1800, 0, 0)]     // already exact: no padding
    [InlineData(1201, 1800, 1202, 1803, 0, 1)]     // 1 px off: grows to the next exact size
    [InlineData(1199, 1800, 1200, 1800, 0, 0)]
    [InlineData(1, 1, 3, 2, 1, 0)]
    public void Canvas_has_the_exact_ratio_and_the_image_is_centred(int w, int h, int cw, int ch, int x, int y)
    {
        var plan = PadPlanner.Plan(w, h);

        Assert.Equal(new PadPlan(cw, ch, x, y, new CropRect(0, 0, cw, ch)), plan);
        Assert.False(plan.IsTrimmed);
    }

    [Theory]
    [InlineData(7, 5, 3024, 4032, 3025, 4235)]     // 5:7 = 605 units of 5×7
    [InlineData(4, 3, 4000, 3000, 4000, 3000)]
    [InlineData(4, 3, 4001, 3000, 4004, 3003)]
    [InlineData(1, 1, 3000, 2000, 3000, 3000)]
    [InlineData(10, 4, 1000, 300, 1000, 400)]      // 5:2 after reduction
    public void Any_aspect_ratio_gives_an_exact_canvas(int longSide, int shortSide, int w, int h, int cw, int ch)
    {
        var settings = new CropSettings { Aspect = new AspectRatio(longSide, shortSide) };

        var plan = PadPlanner.Plan(w, h, settings);

        Assert.Equal((cw, ch), (plan.CanvasWidth, plan.CanvasHeight));
    }

    [Fact]
    public void Square_orientation_is_a_setting() =>
        Assert.Equal((1000, 1500), PadDims(PadPlanner.Plan(1000, 1000, new CropSettings { SquareAsLandscape = false })));

    [Fact]
    public void Random_sizes_always_hold_the_image_with_the_exact_ratio()
    {
        var rnd = new Random(5);
        for (int i = 0; i < 5000; i++)
        {
            int w = rnd.Next(1, 10000), h = rnd.Next(1, 10000);
            var aspect = new AspectRatio(rnd.Next(5, 12), rnd.Next(1, 5));
            var plan = PadPlanner.Plan(w, h, new CropSettings { Aspect = aspect });

            bool landscape = w >= h;
            (long a, long b) = landscape ? (aspect.LongSide, aspect.ShortSide) : (aspect.ShortSide, aspect.LongSide);
            Assert.Equal((long)plan.CanvasWidth * b, (long)plan.CanvasHeight * a);
            Assert.True(plan.CanvasWidth >= w && plan.CanvasHeight >= h);
            Assert.True(plan.ImageX >= 0 && plan.ImageX + w <= plan.CanvasWidth && plan.ImageY >= 0 && plan.ImageY + h <= plan.CanvasHeight);
            // Minimal: one unit smaller would not hold the image.
            Assert.True(plan.CanvasWidth - (a / Gcd(a, b)) < w || plan.CanvasHeight - (b / Gcd(a, b)) < h);
        }
    }

    [Fact]
    public void Screenshot_with_black_bars_on_both_axes_is_trimmed()
    {
        // 1080×2340 screenshot whose content is only the middle 1080×1200: padded to 1560×2340,
        // black above, below and beside → trimmed to the smallest 2:3 window around the content.
        const int w = 1080, h = 2340;
        byte[] bgr = PadPlannerGoldenTests.Draw(w, h, "0,570,1080,1770,200");
        var pad = PadPlanner.Plan(w, h);

        var trimmed = PadPlanner.Trim(pad, bgr, w, h);

        Assert.True(trimmed.IsTrimmed);
        Assert.Equal(new CropRect(240, 570, 1080, 1200), PadPlanner.FindContent(pad, bgr, w, h));
        Assert.Equal(new CropRect(240, 360, 1080, 1620), trimmed.Window);
        Assert.Equal(2 * trimmed.Window.Height, 3 * trimmed.Window.Width);
    }

    [Fact]
    public void Padding_on_one_axis_only_is_kept()
    {
        const int w = 1080, h = 2340;
        byte[] bgr = PadPlannerGoldenTests.Draw(w, h, "0,0,1080,2340,200");

        Assert.False(PadPlanner.Trim(PadPlanner.Plan(w, h), bgr, w, h).IsTrimmed);
    }

    [Fact]
    public void A_dark_image_is_kept()
    {
        byte[] bgr = PadPlannerGoldenTests.Draw(400, 300, "0,0,400,300,24");
        var pad = PadPlanner.Plan(400, 300);

        Assert.Null(PadPlanner.FindContent(pad, bgr, 400, 300));
        Assert.Equal(pad, PadPlanner.Trim(pad, bgr, 400, 300));
    }

    private static (int, int) PadDims(PadPlan p) => (p.CanvasWidth, p.CanvasHeight);

    private static long Gcd(long a, long b) => b == 0 ? a : Gcd(b, a % b);
}
