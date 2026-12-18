using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

public class CropFrameTests
{
    private static readonly CropSettings Settings = CropSettings.Default;

    [Fact]
    public void Manual_rectangle_is_respected_when_valid()
    {
        var plan = CropPlanner.PlanManual(3024, 4032, new CropRect(100, 200, 2000, 3000), Settings);

        Assert.Equal(new CropRect(100, 200, 2000, 3000), plan.Rect);
        Assert.Equal(CropFlags.Manual, plan.Flags);
        Assert.Equal(CropAxis.Sideways, plan.Axis);
    }

    [Fact]
    public void Manual_rectangle_gets_the_ratio_from_its_width()
    {
        var rect = CropFrame.Constrain(new CropRect(100, 100, 1500, 1000), 3024, 4032, Settings);

        Assert.Equal((1500, 2250), (rect.Width, rect.Height));
        Assert.True(rect.IsInside(3024, 4032));
    }

    [Fact]
    public void Manual_rectangle_is_no_larger_than_the_automatic_window()
    {
        // Centre requested at (4000, 4000): the largest window, as far right as it can go.
        var rect = CropFrame.Constrain(new CropRect(-500, -500, 9000, 9000), 3024, 4032, Settings);

        Assert.Equal(new CropRect(336, 0, 2688, 4032), rect);
    }

    [Theory]
    [InlineData(-1000, -1000, 0, 0)]
    [InlineData(5000, 5000, 1024, 1032)]
    public void Move_stops_at_the_edges(int dx, int dy, int x, int y)
    {
        var moved = CropFrame.Move(new CropRect(500, 500, 2000, 3000), dx, dy, 3024, 4032);

        Assert.Equal(new CropRect(x, y, 2000, 3000), moved);
    }

    [Fact]
    public void Resize_keeps_the_ratio_and_the_centre()
    {
        var rect = new CropRect(512, 516, 2000, 3000);

        var smaller = CropFrame.Resize(rect, 1000, 3024, 4032, Settings);

        Assert.Equal(new CropRect(1012, 1266, 1000, 1500), smaller);
    }

    [Fact]
    public void Resize_near_an_edge_shifts_instead_of_cutting()
    {
        var rect = new CropRect(0, 0, 1000, 1500);

        var larger = CropFrame.Resize(rect, 2400, 3024, 4032, Settings);

        Assert.Equal(new CropRect(0, 0, 2400, 3600), larger);
    }

    [Fact]
    public void Frames_never_collapse()
    {
        var rect = CropFrame.Constrain(new CropRect(10, 10, 0, 0), 3024, 4032, Settings);

        Assert.True(rect.Width >= CropFrame.MinimumSide && rect.Height >= CropFrame.MinimumSide, rect.ToString());
    }

    [Fact]
    public void Random_edits_always_stay_valid()
    {
        var rnd = new Random(3);
        for (int i = 0; i < 2000; i++)
        {
            int w = rnd.Next(20, 6000), h = rnd.Next(20, 6000);
            var settings = new CropSettings { Aspect = new AspectRatio(rnd.Next(3, 8), 3) };
            var rect = CropFrame.Constrain(new CropRect(rnd.Next(-w, w), rnd.Next(-h, h), rnd.Next(0, 2 * w), rnd.Next(0, 2 * h)), w, h, settings);
            rect = CropFrame.Move(rect, rnd.Next(-w, w), rnd.Next(-h, h), w, h);
            rect = CropFrame.Resize(rect, rnd.Next(0, 2 * w), w, h, settings);

            var window = CropPlanner.Plan(w, h, [], settings).Rect;
            double ratio = window.Width / (double)window.Height;
            Assert.True(rect.IsInside(w, h), $"{w}×{h}: {rect}");
            Assert.True(Math.Abs(rect.Height - (rect.Width / ratio)) <= 1 || rect == window with { X = rect.X, Y = rect.Y }, $"ratio {w}×{h}: {rect}");
        }
    }
}
