using AlbumManager.Core.Faces;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

public class CropPlannerTests
{
    private static FaceBox Face(double x, double y, double w, double h) => new(x, y, w, h, 0.9, FaceSource.YuNet);

    [Theory]
    [InlineData(3024, 4032, 2688, 4032, CropAxis.Sideways)]   // 3:4 portrait → 2:3
    [InlineData(4032, 3024, 4032, 2688, CropAxis.TopBottom)]  // 4:3 landscape → 3:2
    [InlineData(1080, 2340, 1080, 1620, CropAxis.TopBottom)]  // phone screenshot
    [InlineData(4000, 6000, 4000, 6000, CropAxis.None)]       // already 2:3
    [InlineData(1201, 1800, 1201, 1800, CropAxis.None)]       // within 1 px
    public void Window_has_the_print_ratio(int w, int h, int cw, int ch, CropAxis axis)
    {
        var plan = CropPlanner.Plan(w, h, []);

        Assert.Equal((cw, ch, axis), (plan.Rect.Width, plan.Rect.Height, plan.Axis));
        Assert.True(plan.Rect.IsInside(w, h));
    }

    [Fact]
    public void No_faces_gives_a_centred_crop()
    {
        var plan = CropPlanner.Plan(3024, 4032, []);

        Assert.Equal(new CropRect(168, 0, 2688, 4032), plan.Rect);
        Assert.Equal(CropFlags.NoFace, plan.Flags);
    }

    [Fact]
    public void Faces_pull_the_crop_but_stay_close_to_the_centre()
    {
        // Portrait 3:4, one face near the left edge: the window moves left just enough.
        var plan = CropPlanner.Plan(3024, 4032, [Face(0.05, 0.3, 0.1, 0.1)]);

        Assert.Equal(CropAxis.Sideways, plan.Axis);
        Assert.Equal(CropFlags.None, plan.Flags);
        Assert.True(plan.Rect.X <= (0.05 - 0.03) * 3024, $"x = {plan.Rect.X}");
    }

    [Fact]
    public void Faces_too_far_apart_are_flagged()
    {
        var plan = CropPlanner.Plan(4032, 3024, [Face(0.0, 0.0, 0.1, 0.3), Face(0.0, 0.75, 0.1, 0.25)]);

        Assert.True(plan.Flags.HasFlag(CropFlags.MainFacesDontFit));
    }

    [Theory]
    [InlineData(true, 3000, 2000, CropAxis.TopBottom)]
    [InlineData(false, 2000, 3000, CropAxis.Sideways)]
    public void Square_orientation_is_a_setting(bool landscape, int cw, int ch, CropAxis axis)
    {
        var plan = CropPlanner.Plan(3000, 3000, [], new CropSettings { SquareAsLandscape = landscape });

        Assert.Equal((cw, ch, axis), (plan.Rect.Width, plan.Rect.Height, plan.Axis));
    }

    [Theory]
    [InlineData(7, 5, 3024, 4032, 2880, 4032)]
    [InlineData(4, 3, 4032, 3024, 4032, 3024)]
    [InlineData(5, 4, 6000, 4000, 5000, 4000)]
    [InlineData(1, 1, 6000, 4000, 4000, 4000)]
    public void Aspect_ratio_is_a_parameter(int longSide, int shortSide, int w, int h, int cw, int ch)
    {
        var plan = CropPlanner.Plan(w, h, [], new CropSettings { Aspect = new AspectRatio(longSide, shortSide) });

        Assert.Equal((cw, ch), (plan.Rect.Width, plan.Rect.Height));
    }

    [Theory]
    [InlineData(ExpectedOrientation.Portrait, 4032, 3024, true)]
    [InlineData(ExpectedOrientation.Portrait, 3024, 4032, false)]
    [InlineData(ExpectedOrientation.Landscape, 3024, 4032, true)]
    [InlineData(ExpectedOrientation.Any, 4032, 3024, false)]
    public void Wrong_orientation_only_when_one_is_expected(ExpectedOrientation expected, int w, int h, bool flagged) =>
        Assert.Equal(flagged, CropPlanner.Plan(w, h, [], new CropSettings { Expected = expected }).Flags.HasFlag(CropFlags.WrongOrientation));

    [Theory]
    [InlineData(1772, 1181, false)]
    [InlineData(4800, 3200, true)]
    public void Low_resolution_compares_the_crop_with_the_print_size(int longSide, int shortSide, bool flagged)
    {
        // 3024×4032 → crop 2688×4032.
        var plan = CropPlanner.Plan(3024, 4032, [], new CropSettings { MinimumPixels = (longSide, shortSide) });

        Assert.Equal(flagged, plan.Flags.HasFlag(CropFlags.LowResolution));
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.5, 168)]
    [InlineData(1.0, 336)]
    public void Position_maps_to_a_rectangle(double position, int x)
    {
        var plan = CropPlanner.PlanAtPosition(3024, 4032, position);

        Assert.Equal(new CropRect(x, 0, 2688, 4032), plan.Rect);
        Assert.Equal(CropFlags.Manual, plan.Flags);
    }

    [Fact]
    public void Plans_are_always_inside_the_image()
    {
        var rnd = new Random(7);
        for (int i = 0; i < 2000; i++)
        {
            int w = rnd.Next(1, 5000), h = rnd.Next(1, 5000);
            var faces = Enumerable.Range(0, rnd.Next(0, 5)).Select(_ => Face(rnd.NextDouble() - 0.1, rnd.NextDouble() - 0.1, rnd.NextDouble() * 0.5 + 0.01, rnd.NextDouble() * 0.5 + 0.01)).ToList();
            var settings = new CropSettings { Aspect = new AspectRatio(rnd.Next(1, 8) + 3, 3), SquareAsLandscape = rnd.Next(2) == 0 };

            var plan = CropPlanner.Plan(w, h, faces, settings);

            Assert.True(plan.Rect.IsInside(w, h), $"{w}×{h}: {plan.Rect}");
        }
    }
}
