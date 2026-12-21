using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;
using AlbumManager.Core.Persistence;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

public class DuplicateReviewTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static readonly CaptureDate Taken = new(new DateTime(2025, 6, 14, 18, 30, 12), null, DatePrecision.Second);

    private static ProjectImage Image(
        string file, int width = 4000, int height = 3000, long size = 1000, SourceCategory category = SourceCategory.Camera,
        bool dated = true, bool camera = true, ulong hash = 0, bool excluded = false, string format = "JPEG") => new()
    {
        File = file,
        Identity = new FileIdentity(size, DateTimeOffset.UnixEpoch),
        Metadata = new ImageMetadata
        {
            Format = format,
            StoredWidth = width,
            StoredHeight = height,
            DateTimeOriginal = dated ? Taken : null,
            Make = camera ? "Acme" : null,
            Model = camera ? "One" : null,
        },
        Classification = new SourceClassification(category, "test"),
        Analysis = new ImageAnalysis([], new PerceptualHash(hash)),
        Edits = excluded ? new ImageEdits { Excluded = true } : ImageEdits.None,
    };

    private static Project Start(params ProjectImage[] images) => new() { SourceFolder = "/photos", Images = images };

    private static string? Keeper(params ProjectImage[] images) =>
        DuplicateReview.SuggestKeeper(DuplicateReview.Members(Start(images), images.Select(i => i.File).ToList()));

    [Fact]
    public void Members_carry_what_the_comparison_shows()
    {
        var p = Start(Image("a.jpg", width: 3000, height: 4000, size: 2_500_000), Image("received_1.jpeg", width: 960, height: 1280, size: 90_000, category: SourceCategory.Downloaded, dated: false, camera: false));

        var members = DuplicateReview.Members(p, ["received_1.jpeg", "a.jpg", "gone.jpg"]);

        Assert.Equal(["received_1.jpeg", "a.jpg"], members.Select(m => m.File));
        var original = members[1];
        Assert.Equal((3000, 4000, 2_500_000L, "JPEG", SourceCategory.Camera), (original.Width, original.Height, original.FileSize, original.Format, original.Category));
        Assert.True(original.HasEmbeddedDate && original.HasExif);
        Assert.Equal(DateSource.ExifOriginal, original.Date.Source);
        var copy = members[0];
        Assert.False(copy.HasEmbeddedDate || copy.HasExif);
        Assert.Equal(DateSource.None, copy.Date.Source);
    }

    [Fact]
    public void The_largest_resolution_is_kept_first()
    {
        Assert.Equal("big.jpg", Keeper(Image("small.jpg", 2000, 1500, size: 9_000_000), Image("big.jpg", 4000, 3000, category: SourceCategory.Downloaded, dated: false, camera: false)));
    }

    [Fact]
    public void Then_a_real_capture_date()
    {
        Assert.Equal("dated.jpg", Keeper(Image("undated.jpg", dated: false, size: 5000), Image("dated.jpg", dated: true)));
    }

    [Fact]
    public void Then_camera_metadata_over_messaging()
    {
        Assert.Equal("camera.jpg", Keeper(Image("messenger.jpg", category: SourceCategory.Downloaded, size: 5000), Image("camera.jpg")));
        Assert.Equal("unknown.jpg", Keeper(Image("screen.png", category: SourceCategory.Screenshot), Image("unknown.jpg", category: SourceCategory.Unknown)));
    }

    [Fact]
    public void Then_the_larger_file_and_then_the_first()
    {
        Assert.Equal("b.jpg", Keeper(Image("a.jpg", size: 100), Image("b.jpg", size: 200)));
        Assert.Equal("a.jpg", Keeper(Image("a.jpg"), Image("b.jpg")));
        Assert.Null(DuplicateReview.SuggestKeeper([]));
    }

    [Fact]
    public void Keep_excludes_the_others_and_includes_the_keeper()
    {
        var p = Start(Image("a.jpg", excluded: true), Image("b.jpg"), Image("c.jpg"), Image("other.jpg"));

        var after = DuplicateReview.Keep(p, ["a.jpg", "b.jpg", "c.jpg"], "a.jpg");

        Assert.False(after.Find("a.jpg")!.Edits.Excluded);
        Assert.True(after.Find("b.jpg")!.Edits.Excluded);
        Assert.True(after.Find("c.jpg")!.Edits.Excluded);
        Assert.False(after.Find("other.jpg")!.Edits.Excluded);
        Assert.Same(after, DuplicateReview.Keep(after, ["a.jpg", "b.jpg", "c.jpg"], "A.JPG"));
        Assert.Throws<ArgumentException>(() => DuplicateReview.Keep(p, ["a.jpg", "b.jpg"], "other.jpg"));
    }

    [Fact]
    public void A_kept_group_is_settled_but_still_a_group()
    {
        var p = Start(Image("a.jpg"), Image("b.jpg"), Image("c.jpg", hash: ulong.MaxValue));

        var plan = ImagePlanner.PlanAll(p);
        var settled = ImagePlanner.PlanAll(DuplicateReview.Keep(p, ["a.jpg", "b.jpg"], "b.jpg"));

        Assert.Equal(["a.jpg", "b.jpg"], Assert.Single(plan.DuplicateGroups).Ids);
        Assert.Equal(["a.jpg", "b.jpg"], plan.OpenDuplicates.Order());
        Assert.Single(settled.DuplicateGroups);
        Assert.Empty(settled.OpenDuplicates);
        Assert.True(settled.DuplicateOf.ContainsKey("a.jpg"));
    }

    [Fact]
    public void Not_duplicates_removes_the_hint_and_keeps_exclusions()
    {
        var p = Start(Image("a.jpg"), Image("b.jpg", excluded: true), Image("c.jpg"));

        var after = DuplicateReview.MarkNotDuplicates(p, ["c.jpg", "a.jpg", "b.jpg"]);

        Assert.Equal(["a.jpg", "b.jpg", "c.jpg"], Assert.Single(after.NotDuplicateGroups));
        Assert.Empty(ImagePlanner.PlanAll(after).DuplicateGroups);
        Assert.True(after.Find("b.jpg")!.Edits.Excluded);
        Assert.Same(after, DuplicateReview.MarkNotDuplicates(after, ["a.jpg", "c.jpg"]));
        Assert.Same(p, DuplicateReview.MarkNotDuplicates(p, ["a.jpg"]));
    }

    [Fact]
    public void A_wider_mark_replaces_the_marks_it_covers()
    {
        var p = Start(Image("a.jpg"), Image("b.jpg"), Image("c.jpg"), Image("x.jpg", hash: ulong.MaxValue), Image("y.jpg", hash: ulong.MaxValue));
        p = DuplicateReview.MarkNotDuplicates(p, ["a.jpg", "b.jpg"]);
        p = DuplicateReview.MarkNotDuplicates(p, ["x.jpg", "y.jpg"]);

        var after = DuplicateReview.MarkNotDuplicates(p, ["a.jpg", "b.jpg", "c.jpg"]);

        Assert.Equal([["x.jpg", "y.jpg"], ["a.jpg", "b.jpg", "c.jpg"]], after.NotDuplicateGroups);
    }

    [Fact]
    public void A_new_look_alike_still_makes_a_group()
    {
        var p = DuplicateReview.MarkNotDuplicates(Start(Image("a.jpg"), Image("b.jpg")), ["a.jpg", "b.jpg"]);
        p = p with { Images = [.. p.Images, Image("c.jpg")] };

        var group = Assert.Single(ImagePlanner.PlanAll(p).DuplicateGroups);

        // c looks like both; a and b are only linked through it.
        Assert.Equal(["a.jpg", "b.jpg", "c.jpg"], group.Ids);
    }

    [Fact]
    public void Not_duplicates_survives_a_rescan_and_a_save()
    {
        var root = Directory.CreateTempSubdirectory("dup-").FullName;
        try
        {
            string source = Path.Combine(root, "Photos");
            var p = DuplicateReview.MarkNotDuplicates(Start(Image("a.jpg"), Image("b.jpg")) with { SourceFolder = source }, ["b.jpg", "a.jpg"]);
            var scan = new ScanResult(
                [.. p.Images.Select(i => new ScannedFile { RelativePath = i.File, Identity = i.Identity, Metadata = i.Metadata, Classification = i.Classification })],
                []);

            var (rescanned, _) = ProjectRescan.Apply(p, scan);
            string file = ProjectFile.DefaultPath(source);
            ProjectFile.Save(rescanned, file);
            var loaded = ProjectFile.Load(file);

            Assert.Equal(["a.jpg", "b.jpg"], Assert.Single(loaded.NotDuplicateGroups));
            Assert.Empty(ImagePlanner.PlanAll(loaded).DuplicateGroups);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Hand_edited_marks_are_normalized()
    {
        const string json = """
            { "schemaVersion": 1, "sourceFolder": ".", "images": [],
              "notDuplicates": [ ["sub\\b.jpg", "a.jpg", "A.JPG"], ["lonely.jpg"], [] ] }
            """;

        var p = ProjectFile.Parse(json, Path.Combine(Path.GetTempPath(), "x", "p.albumproj"));

        Assert.Equal(["a.jpg", "sub/b.jpg"], Assert.Single(p.NotDuplicateGroups));
    }

    [Fact]
    public void Keep_and_not_duplicates_are_each_one_undo_step()
    {
        var history = new EditHistory();
        var p0 = Start(Image("a.jpg"), Image("b.jpg"), Image("c.jpg"));

        var p1 = DuplicateReview.Keep(p0, ["a.jpg", "b.jpg", "c.jpg"], "c.jpg");
        Assert.True(history.Record(p0, p1, EditKind.Duplicates, T0));
        var p2 = DuplicateReview.MarkNotDuplicates(p1, ["a.jpg", "b.jpg", "c.jpg"]);
        Assert.True(history.Record(p1, p2, EditKind.Duplicates, T0.AddSeconds(1)));

        Assert.Equal(["a.jpg", "b.jpg", "c.jpg"], history.NextUndo!.Files);
        var back1 = history.Undo(p2, out _)!;
        Assert.Empty(back1.NotDuplicateGroups);
        Assert.True(back1.Find("a.jpg")!.Edits.Excluded);
        var back0 = history.Undo(back1, out var first)!;
        Assert.Equal(["a.jpg", "b.jpg"], first!.Files);
        Assert.False(back0.Find("a.jpg")!.Edits.Excluded || back0.Find("b.jpg")!.Edits.Excluded);
        var again = history.Redo(history.Redo(back0, out _)!, out _)!;
        Assert.Single(again.NotDuplicateGroups);
        Assert.True(again.Find("b.jpg")!.Edits.Excluded);
    }
}
