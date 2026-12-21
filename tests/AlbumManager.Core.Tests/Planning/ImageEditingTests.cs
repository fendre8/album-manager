using AlbumManager.Core.Export;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

public class ImageEditingTests
{
    private static readonly CropSettings Settings = CropSettings.Default;

    private static ProjectImage Image(int w = 4000, int h = 3000, ImageEdits? edits = null) => new()
    {
        File = "a.jpg",
        Identity = new FileIdentity(1, DateTimeOffset.UnixEpoch),
        Metadata = new ImageMetadata { Format = "JPEG", StoredWidth = w, StoredHeight = h },
        Edits = edits ?? ImageEdits.None,
    };

    [Theory]
    [InlineData(FrameCorner.BottomRight, 3000, 2000, 0, 0, 3000, 2000)]   // drag out: grows from the top-left anchor
    [InlineData(FrameCorner.BottomRight, 1500, 600, 0, 0, 1500, 1000)]    // the larger of the two asks wins
    [InlineData(FrameCorner.TopLeft, 0, 0, 0, 0, 3000, 2000)]             // anchor bottom-right at (3000,2000)
    [InlineData(FrameCorner.TopLeft, 2995, 1995, 2976, 1984, 24, 16)]     // never below the minimum
    [InlineData(FrameCorner.BottomRight, 99999, 99999, 0, 0, 3000, 2000)]   // not past the image
    public void Corner_drag_keeps_the_ratio_and_the_anchor(FrameCorner corner, double px, double py, int x, int y, int w, int h)
    {
        var rect = CropFrame.ResizeFromCorner(new CropRect(0, 0, 3000, 2000), corner, px, py, 3000, 2000, Settings);

        Assert.Equal(new CropRect(x, y, w, h), rect);
    }

    [Fact]
    public void Corner_drag_from_the_middle_stays_inside()
    {
        var start = new CropRect(1000, 1000, 900, 600);

        var rect = CropFrame.ResizeFromCorner(start, FrameCorner.TopRight, 3900, -500, 4000, 3000, Settings);

        Assert.True(rect.IsInside(4000, 3000));
        Assert.Equal(start.X, rect.X);                 // the left edge is anchored
        Assert.Equal(start.Bottom, rect.Bottom);       // and so is the bottom
        Assert.Equal(1.5, rect.Width / (double)rect.Height, 2);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void A_crop_turns_with_the_image_and_back(int degrees)
    {
        var rect = new CropRect(100, 200, 300, 450);

        var turned = CropFrame.Rotate(rect, degrees, 4000, 3000);
        var (tw, th) = degrees == 180 ? (4000, 3000) : (3000, 4000);

        Assert.True(turned.IsInside(tw, th));
        Assert.Equal(rect, CropFrame.Rotate(turned, 360 - degrees, tw, th));
    }

    [Fact]
    public void Rotating_keeps_a_manual_crop_on_the_same_part()
    {
        var image = Image(edits: new ImageEdits { Crop = new CropRect(0, 0, 1500, 1000) });

        var right = ImageEditing.Rotate(image, 90);
        var left = ImageEditing.Rotate(image, -90);

        Assert.Equal((90, new CropRect(2000, 0, 1000, 1500)), (right.Rotation, right.Crop!.Value));
        Assert.Equal((270, new CropRect(0, 2500, 1000, 1500)), (left.Rotation, left.Crop!.Value));
        Assert.Null(ImageEditing.Rotate(Image(), 90).Crop);     // automatic stays automatic
    }

    [Fact]
    public void Set_crop_constrains_and_switches_a_pad_image_to_crop()
    {
        var image = Image(edits: new ImageEdits { Fit = FitMode.Pad });

        var edits = ImageEditing.SetCrop(image, new CropRect(-50, 10, 1600, 900), ProjectSettings.Default);

        Assert.Equal(FitMode.Crop, edits.Fit);
        Assert.True(edits.Crop!.Value.IsInside(4000, 3000));
        Assert.Equal(1.5, edits.Crop.Value.Width / (double)edits.Crop.Value.Height, 2);
        Assert.Null(ImageEditing.ResetCrop(image with { Edits = edits }).Crop);
        Assert.Null(ImageEditing.SetFit(image, null).Fit);
    }

    [Fact]
    public void Reset_clears_the_crop_and_the_fit_but_keeps_the_rotation()
    {
        var image = Image(edits: new ImageEdits { Fit = FitMode.Pad, Crop = new CropRect(0, 0, 1500, 1000), Rotation = 90 });

        var edits = ImageEditing.ResetCrop(image);

        Assert.Equal(((CropRect?)null, (FitMode?)null, 90), (edits.Crop, edits.Fit, edits.Rotation));
        Assert.True(ImageEditing.CanReset(image));
        Assert.True(ImageEditing.CanReset(Image(edits: new ImageEdits { Fit = FitMode.Pad })));
        Assert.False(ImageEditing.CanReset(Image(edits: new ImageEdits { Rotation = 90 })));
        Assert.False(ImageEditing.CanReset(Image()));
    }

    [Theory]
    [InlineData(60, 40, true)]        // 60×40 canvas
    [InlineData(1600, 1258, false)]   // 1887×1258 canvas
    public void Padded_images_get_the_low_resolution_flag_from_the_canvas(int w, int h, bool low)
    {
        var plan = ImagePlanner.Plan(Image(w, h, new ImageEdits { Fit = FitMode.Pad }), ProjectSettings.Default)!;

        Assert.Equal(low, plan.Flags.HasFlag(CropFlags.LowResolution));
    }

    [Theory]
    [InlineData(1800, 1200, false, 1772, 1181)]
    [InlineData(1700, 1133, true, 1772, 1181)]
    [InlineData(1200, 1800, false, 1181, 1772)]
    [InlineData(800, 1200, true, 1181, 1772)]
    public void Resolution_warning_uses_the_print_size(int w, int h, bool low, int nw, int nh)
    {
        var r = ImageEditing.Resolution(new CropRect(0, 0, w, h), ProjectSettings.Default);

        Assert.Equal((low, nw, nh), (r.IsLow, r.NeededWidth, r.NeededHeight));
        Assert.False(ImageEditing.Resolution(new CropRect(0, 0, w, h), ProjectSettings.Default with { MinimumPixels = null }).IsLow);
    }

    [Theory]
    [InlineData(300, 300, 3000, 2000, true, 3543, 2362)]    // 20×30 cm at 300 DPI
    [InlineData(300, 300, 2000, 3000, true, 2362, 3543)]
    [InlineData(300, 200, 3000, 2000, false, 2362, 1575)]   // 20×30 cm at 200 DPI
    [InlineData(150, 100, 3000, 2000, false, 1772, 1181)]   // 10×15 cm at 300 DPI
    public void Resolution_warning_follows_the_export_profile(int longMm, int dpi, int w, int h, bool low, int nw, int nh)
    {
        var profile = ExportProfile.Default with { PrintLongMm = longMm, PrintShortMm = longMm * 2 / 3.0, Dpi = dpi };
        var r = ImageEditing.Resolution(new CropRect(0, 0, w, h), ProjectSettings.Default.WithExport(profile));

        Assert.Equal((low, nw, nh), (r.IsLow, r.NeededWidth, r.NeededHeight));
    }

    [Fact]
    public void Small_images_get_the_low_resolution_flag()
    {
        var small = ImagePlanner.Plan(Image(960, 720) with { Analysis = new ImageAnalysis([], null) }, ProjectSettings.Default)!;
        var large = ImagePlanner.Plan(Image() with { Analysis = new ImageAnalysis([], null) }, ProjectSettings.Default)!;

        Assert.True(small.Flags.HasFlag(CropFlags.LowResolution));
        Assert.False(large.Flags.HasFlag(CropFlags.LowResolution));
    }
}
