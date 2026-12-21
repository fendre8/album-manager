using AlbumManager.Core.Export;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Tests.Export;

public class ExportPlannerTests
{
    private const string Source = @"C:\photos\2026";

    private static ProjectImage Image(string file, string? exif = "2025:06:14 18:30:12", ImageEdits? edits = null, bool metadata = true) => new()
    {
        File = file,
        Identity = new FileIdentity(1, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero)),
        Metadata = metadata ? new ImageMetadata { Format = "JPEG", StoredWidth = 4000, StoredHeight = 3000, DateTimeOriginal = CaptureDate.FromExif(exif) } : null,
        Edits = edits ?? ImageEdits.None,
    };

    [Theory]
    [InlineData(@"D:\prints", ExportFolderProblem.None)]
    [InlineData(@"C:\photos\2026 export", ExportFolderProblem.None)]
    [InlineData(@"C:\photos", ExportFolderProblem.None)]
    [InlineData(@"C:\photos\2026", ExportFolderProblem.InsideSource)]
    [InlineData(@"C:\photos\2026\", ExportFolderProblem.InsideSource)]
    [InlineData(@"C:\photos\2026\export", ExportFolderProblem.InsideSource)]
    [InlineData(@"C:\photos\2026\_album-manager\export", ExportFolderProblem.None)]
    [InlineData(@"C:\PHOTOS\2026\Sub", ExportFolderProblem.InsideSource)]
    [InlineData(@"prints", ExportFolderProblem.Invalid)]
    [InlineData("", ExportFolderProblem.Invalid)]
    public void The_output_folder_must_not_be_scanned_as_photos(string folder, ExportFolderProblem expected) =>
        Assert.Equal(expected, ExportPlanner.CheckFolder(Source, folder));

    [Fact]
    public void The_default_folder_is_in_the_project_folder()
    {
        var project = new Project { SourceFolder = Source };

        Assert.Equal(@"C:\photos\2026\_album-manager\export", ExportPlanner.OutputFolderOf(project));
        Assert.Equal(@"D:\x", ExportPlanner.OutputFolderOf(project with { Settings = project.Settings with { OutputFolder = @"D:\x" } }));
    }

    [Fact]
    public void Jobs_carry_name_plan_and_rotation_and_left_out_images_say_why()
    {
        var project = new Project
        {
            SourceFolder = Source,
            Settings = new ProjectSettings { Undated = UndatedPolicy.Exclude },
            Images =
            [
                Image("sub/a.jpg", edits: new ImageEdits { Rotation = 90 }),
                Image("b.jpg", exif: null),
                Image("c.jpg", exif: "2025:06:14 18:30:13", edits: new ImageEdits { Name = "con" }),
                Image("d.jpg", exif: "2025:06:14 18:30:14", metadata: true, edits: new ImageEdits { Excluded = true }),
                Image("e.jpg", exif: "2025:06:14 18:30:15") with { Status = ImageStatus.Removed },
            ],
        };

        var batch = ExportPlanner.Plan(project, @"D:\prints", exists: _ => false);

        var job = Assert.Single(batch.Jobs);
        Assert.Equal(("sub/a.jpg", @"C:\photos\2026\sub\a.jpg", "20250614_183012.jpg", 90), (job.File, job.SourcePath, job.OutputName, job.Rotation));
        Assert.Equal((3000, 4000), (job.Plan.Width, job.Plan.Height));
        Assert.Equal([("b.jpg", ExportSkipReason.Undated), ("c.jpg", ExportSkipReason.InvalidName)], batch.Skipped.Select(s => (s.File, s.Reason)));
        Assert.Equal(DateSource.ExifOriginal, job.Date!.Source);
        Assert.True(batch.CanStart);
    }

    [Fact]
    public void Existing_outputs_and_provisional_crops_are_counted()
    {
        var project = new Project { SourceFolder = Source, Images = [Image("a.jpg"), Image("b.jpg", exif: "2025:06:14 18:30:13", edits: new ImageEdits { Crop = new CropRect(0, 0, 3000, 2000) })] };

        var batch = ExportPlanner.Plan(project, @"D:\prints", exists: p => p.EndsWith("183013.jpg", StringComparison.Ordinal));

        Assert.Equal(1, batch.ExistingCount);
        Assert.Equal(1, batch.ProvisionalCount);   // a.jpg: no faces yet, not a manual crop
    }

    [Theory]
    [InlineData(150, 100, 0)]   // 10×15 cm: both crops are large enough
    [InlineData(300, 200, 1)]   // 20×30 cm: the 3000×2000 manual crop is not
    public void Low_resolution_images_are_counted_for_the_project_profile(double longMm, double shortMm, int low)
    {
        var profile = ExportProfile.Default with { PrintLongMm = longMm, PrintShortMm = shortMm };
        var project = new Project
        {
            SourceFolder = Source,
            Settings = ProjectSettings.Default.WithExport(profile),
            Images = [Image("a.jpg"), Image("b.jpg", exif: "2025:06:14 18:30:13", edits: new ImageEdits { Crop = new CropRect(0, 0, 3000, 2000) })],
        };

        var batch = ExportPlanner.Plan(project, @"D:\prints", exists: _ => false);

        Assert.Equal(low, batch.LowResolutionCount);
        Assert.Equal(profile, batch.EffectiveProfile);
    }

    [Fact]
    public void A_folder_in_the_photos_stops_the_export()
    {
        var project = new Project { SourceFolder = Source, Images = [Image("a.jpg")] };

        var batch = ExportPlanner.Plan(project, @"C:\photos\2026\out", exists: _ => throw new InvalidOperationException("not checked"));

        Assert.Equal(ExportFolderProblem.InsideSource, batch.FolderProblem);
        Assert.False(batch.CanStart);
    }
}
