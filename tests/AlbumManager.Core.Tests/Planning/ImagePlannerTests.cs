using System.Diagnostics;
using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

public class ImagePlannerTests
{
    private static readonly FaceBox Face = new(0.1, 0.1, 0.1, 0.1, 0.9, FaceSource.YuNet);

    private static ProjectImage Image(string file = "a.jpg", int w = 4000, int h = 3000, SourceCategory category = SourceCategory.Camera, ImageAnalysis? analysis = null, ImageEdits? edits = null, CaptureDate? date = null) => new()
    {
        File = file,
        Identity = new FileIdentity(1, DateTimeOffset.UnixEpoch),
        Metadata = new ImageMetadata { Format = "JPEG", StoredWidth = w, StoredHeight = h, DateTimeOriginal = date ?? CaptureDate.FromExif("2025:06:14 18:30:12") },
        Classification = new SourceClassification(category, "test"),
        Analysis = analysis,
        Edits = edits ?? ImageEdits.None,
    };

    [Theory]
    [InlineData(0, 0.1, 0.1, 0.1, 0.2)]
    [InlineData(90, 0.7, 0.1, 0.2, 0.1)]
    [InlineData(180, 0.8, 0.7, 0.1, 0.2)]
    [InlineData(270, 0.1, 0.8, 0.2, 0.1)]
    [InlineData(-90, 0.1, 0.8, 0.2, 0.1)]
    public void Faces_turn_with_the_image(int degrees, double x, double y, double w, double h)
    {
        var turned = new FaceBox(0.1, 0.1, 0.1, 0.2, 1, FaceSource.Windows).Rotate(degrees);

        Assert.Equal((x, y, w, h), (Math.Round(turned.X, 9), Math.Round(turned.Y, 9), Math.Round(turned.Width, 9), Math.Round(turned.Height, 9)));
    }

    [Fact]
    public void Four_quarter_turns_are_none()
    {
        var face = new FaceBox(0.13, 0.27, 0.11, 0.19, 1, FaceSource.YuNet);
        var back = face.Rotate(90).Rotate(90).Rotate(90).Rotate(90);

        Assert.Equal(face.X, back.X, 9);
        Assert.Equal(face.Height, back.Height, 9);
    }

    [Fact]
    public void Before_analysis_the_crop_is_centred_without_face_flags()
    {
        var plan = ImagePlanner.Plan(Image(), ProjectSettings.Default)!;

        Assert.False(plan.IsAnalysed);
        Assert.Equal(CropFlags.None, plan.Flags);
        Assert.Equal(4000 - plan.Crop!.Value.Width, 2 * plan.Crop.Value.X);
    }

    [Fact]
    public void After_analysis_no_face_is_flagged()
    {
        var plan = ImagePlanner.Plan(Image(analysis: new ImageAnalysis([], null)), ProjectSettings.Default)!;

        Assert.True(plan.IsAnalysed);
        Assert.Equal(CropFlags.NoFace, plan.Flags);
        Assert.True(plan.HasProblem);
    }

    [Fact]
    public void The_plan_uses_the_faces_and_the_rotation()
    {
        var analysis = new ImageAnalysis([Face], null);
        var upright = ImagePlanner.Plan(Image(analysis: analysis), ProjectSettings.Default)!;
        var turned = ImagePlanner.Plan(Image(analysis: analysis, edits: new ImageEdits { Rotation = 90 }), ProjectSettings.Default)!;

        Assert.Equal((4000, 3000), (upright.Width, upright.Height));
        Assert.Equal((3000, 4000), (turned.Width, turned.Height));
        Assert.Equal(Face.Rotate(90), Assert.Single(turned.Faces));
        Assert.Equal(CropPlanner.Plan(4000, 3000, [Face]).Rect, upright.Crop);
    }

    [Fact]
    public void Screenshots_are_padded_unless_the_user_chose()
    {
        var screenshot = Image(w: 1080, h: 2340, category: SourceCategory.Screenshot);

        var auto = ImagePlanner.Plan(screenshot, ProjectSettings.Default)!;
        var chosen = ImagePlanner.Plan(screenshot with { Edits = new ImageEdits { Fit = FitMode.Crop } }, ProjectSettings.Default)!;

        Assert.Equal((FitMode.Pad, (CropRect?)null), (auto.Fit, auto.Crop));
        Assert.Equal(PadPlanner.Plan(1080, 2340), auto.Pad);
        Assert.Equal(FitMode.Crop, chosen.Fit);
        Assert.Equal(FitMode.PadTrim, ImagePlanner.FitOf(Image(), ProjectSettings.Default with { DefaultFit = FitMode.PadTrim }));
    }

    [Fact]
    public void A_manual_crop_is_kept_and_flagged()
    {
        var plan = ImagePlanner.Plan(Image(analysis: new ImageAnalysis([], null), edits: new ImageEdits { Crop = new CropRect(0, 0, 3000, 2000) }), ProjectSettings.Default)!;

        Assert.Equal(new CropRect(0, 0, 3000, 2000), plan.Crop);
        Assert.True(plan.Flags.HasFlag(CropFlags.Manual));
        Assert.False(plan.HasProblem);
    }

    [Fact]
    public void Images_without_metadata_have_no_plan() =>
        Assert.Null(ImagePlanner.Plan(Image() with { Metadata = null }, ProjectSettings.Default));

    [Fact]
    public void Project_plan_finds_duplicates_and_undated_images()
    {
        var hash = new PerceptualHash(0xF0F0F0F0F0F0F0F0);
        var project = new Project
        {
            SourceFolder = @"C:\p",
            Images =
            [
                Image("a.jpg", analysis: new ImageAnalysis([], hash)),
                Image("b.jpg", analysis: new ImageAnalysis([], new PerceptualHash(hash.Bits ^ 0b111))),
                Image("c.jpg", analysis: new ImageAnalysis([], new PerceptualHash(~hash.Bits))),
                Image("received_1.jpg") with { Metadata = Image().Metadata! with { DateTimeOriginal = null } },
                Image("IMG_20250101_120000.jpg") with { Metadata = Image().Metadata! with { DateTimeOriginal = null } },
                Image("gone.jpg", analysis: new ImageAnalysis([], hash)) with { Status = ImageStatus.Removed },
                Image("manual.jpg", edits: new ImageEdits { Date = CaptureDate.FromExif("2020:01:01") }) with { Metadata = Image().Metadata! with { DateTimeOriginal = null } },
            ],
        };

        var plan = ImagePlanner.PlanAll(project);

        Assert.Equal(["b.jpg"], plan.DuplicateOf["a.jpg"]);
        Assert.False(plan.DuplicateOf.ContainsKey("c.jpg"));
        Assert.False(plan.DuplicateOf.ContainsKey("gone.jpg"));
        Assert.Equal(["received_1.jpg"], plan.Undated);
        Assert.Equal(7, plan.Plans.Count);
    }

    [Fact]
    public void Planning_1500_images_is_fast()
    {
        var rnd = new Random(1);
        var project = new Project
        {
            SourceFolder = @"C:\p",
            Images = Enumerable.Range(0, 1500).Select(i => Image($"{i:0000}.jpg", 4032, 3024,
                analysis: new ImageAnalysis([Face with { X = rnd.NextDouble() * 0.8 }], new PerceptualHash((ulong)rnd.NextInt64())))).ToList(),
        };
        ImagePlanner.PlanAll(project);

        var watch = Stopwatch.StartNew();
        var plan = ImagePlanner.PlanAll(project);

        Assert.Equal(1500, plan.Plans.Count);
        Assert.True(watch.ElapsedMilliseconds < 1000, $"took {watch.ElapsedMilliseconds} ms");
    }
}
