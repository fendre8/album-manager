using AlbumManager.Core.Faces;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Tests.Persistence;

namespace AlbumManager.Core.Tests.Import;

public class ProjectRescanTests
{
    private static readonly ImageAnalysis Analysed = new([new FaceBox(0.4, 0.2, 0.1, 0.1, 0.9, FaceSource.YuNet)], null);

    private static ScannedFile Scanned(string file, long size = 1000, int minute = 0, ImageReadError error = ImageReadError.None, int width = 4032)
    {
        var image = ProjectFileTests.Image(file, size, minute);
        return new ScannedFile
        {
            RelativePath = file,
            Identity = image.Identity,
            Error = error,
            Metadata = error == ImageReadError.None ? image.Metadata! with { StoredWidth = width } : null,
            Classification = error == ImageReadError.None ? image.Classification : null,
        };
    }

    private static ScanResult Scan(params ScannedFile[] files) =>
        new(files.Where(f => f.IsUsable).ToList(), files.Where(f => !f.IsUsable).ToList());

    private static Project Project(params ProjectImage[] images) => new() { SourceFolder = @"C:\Photos", Images = images };

    [Fact]
    public void First_scan_adds_every_image_for_analysis()
    {
        var (project, summary) = ProjectRescan.Apply(Project(), Scan(Scanned("b.jpg"), Scanned("a.jpg"), Scanned("notes.txt", error: ImageReadError.Unsupported), Scanned("bad.jpg", error: ImageReadError.Corrupt)));

        Assert.Equal(["a.jpg", "b.jpg", "bad.jpg"], project.Images.Select(i => i.File));
        Assert.Equal(new RescanSummary(3, 0, 0, 0, 1), summary);
        Assert.True(project.Images[0].NeedsAnalysis);
        Assert.Equal(ImageStatus.Unreadable, project.Images[2].Status);
    }

    [Fact]
    public void Unchanged_files_keep_their_analysis_and_edits()
    {
        var edits = new ImageEdits { Rotation = 90, Name = "x" };
        var image = ProjectFileTests.Image("a.jpg") with { Analysis = Analysed, Edits = edits };

        var (project, summary) = ProjectRescan.Apply(Project(image), Scan(Scanned("A.JPG".ToLowerInvariant())));

        Assert.False(summary.HasChanges);
        Assert.Same(Analysed, project.Images[0].Analysis);
        Assert.Same(edits, project.Images[0].Edits);
        Assert.False(project.Images[0].NeedsAnalysis);
    }

    [Fact]
    public void Changed_files_are_analysed_again_and_lose_a_crop_that_no_longer_fits()
    {
        var keepCrop = ProjectFileTests.Image("keep.jpg") with { Analysis = Analysed, Edits = new ImageEdits { Crop = new(0, 0, 3000, 2000), Excluded = true } };
        var dropCrop = ProjectFileTests.Image("drop.jpg") with { Analysis = Analysed, Edits = new ImageEdits { Crop = new(0, 0, 3000, 4000) } };

        var (project, summary) = ProjectRescan.Apply(Project(keepCrop, dropCrop), Scan(Scanned("keep.jpg", minute: 5), Scanned("drop.jpg", size: 999, width: 3000)));

        Assert.Equal(2, summary.Changed);
        Assert.All(project.Images, i => Assert.True(i.NeedsAnalysis));
        Assert.Null(project.Find("drop.jpg")!.Edits.Crop);                         // upright 3024×3000 now
        Assert.Equal(new ImageEdits { Crop = new(0, 0, 3000, 2000), Excluded = true }, project.Find("keep.jpg")!.Edits);
    }

    [Fact]
    public void Missing_files_are_marked_removed_and_come_back_with_their_edits()
    {
        var image = ProjectFileTests.Image("dup.jpg") with { Analysis = Analysed, Edits = new ImageEdits { Name = "kept" } };

        var (gone, s1) = ProjectRescan.Apply(Project(image), Scan());
        var (again, s2) = ProjectRescan.Apply(gone, Scan());
        var (back, s3) = ProjectRescan.Apply(again, Scan(Scanned("dup.jpg")));

        Assert.Equal((ImageStatus.Removed, 1, "kept"), (gone.Images[0].Status, s1.Removed, gone.Images[0].Edits.Name));
        Assert.False(gone.Images[0].IsExportable);
        Assert.False(gone.Images[0].NeedsAnalysis);
        Assert.False(s2.HasChanges);
        Assert.Equal((ImageStatus.Present, 1, "kept"), (back.Images[0].Status, s3.Returned, back.Images[0].Edits.Name));
        Assert.Same(Analysed, back.Images[0].Analysis);
    }

    [Fact]
    public void A_file_that_becomes_unreadable_keeps_its_edits()
    {
        var image = ProjectFileTests.Image("a.jpg") with { Edits = new ImageEdits { Excluded = true } };

        var (project, summary) = ProjectRescan.Apply(Project(image), Scan(Scanned("a.jpg", error: ImageReadError.AccessDenied)));

        Assert.Equal((ImageStatus.Unreadable, ImageReadError.AccessDenied, true, 1), (project.Images[0].Status, project.Images[0].Error, project.Images[0].Edits.Excluded, summary.Unreadable));
        Assert.NotNull(project.Images[0].Metadata);
    }

    [Fact]
    public void A_computed_hash_survives_while_the_file_is_unchanged()
    {
        var image = ProjectFileTests.Image("a.jpg") with { Identity = ProjectFileTests.Image("a.jpg").Identity with { Sha256 = "ab" } };

        var (project, _) = ProjectRescan.Apply(Project(image), Scan(Scanned("a.jpg")));

        Assert.Equal("ab", project.Images[0].Identity.Sha256);
    }

    [Fact]
    public void Old_analysis_versions_are_recomputed() =>
        Assert.True((ProjectFileTests.Image("a.jpg") with { Analysis = Analysed with { Version = 0 } }).NeedsAnalysis);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(90, 90)]
    [InlineData(-90, 270)]
    [InlineData(450, 90)]
    [InlineData(45, 0)]
    public void Rotation_is_a_quarter_turn(int given, int stored) =>
        Assert.Equal(stored, new ImageEdits { Rotation = given }.Rotation);

    [Fact]
    public void Working_size_follows_exif_and_manual_rotation()
    {
        var image = ProjectFileTests.Image("a.jpg"); // 4032×3024 stored, EXIF 90° → 3024×4032 upright

        Assert.Equal((3024, 4032), image.WorkingSize);
        Assert.Equal((4032, 3024), (image with { Edits = new ImageEdits { Rotation = 90 } }).WorkingSize);
    }
}
