using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

public class ProjectNamingTests
{
    private static ProjectImage Image(string file, string? exif = "2025:06:14 18:30:12", string? make = "Canon", string? model = "Canon EOS 600D", ImageEdits? edits = null, ImageStatus status = ImageStatus.Present) => new()
    {
        File = file,
        Identity = new FileIdentity(1, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero)),
        Status = status,
        Metadata = new ImageMetadata { Format = "JPEG", StoredWidth = 4000, StoredHeight = 3000, DateTimeOriginal = CaptureDate.FromExif(exif), Make = make, Model = model },
        Edits = edits ?? ImageEdits.None,
    };

    private static Project ProjectOf(params ProjectImage[] images) => new() { SourceFolder = @"C:\photos", Images = images };

    [Fact]
    public void Only_exported_images_are_named_and_names_end_in_jpg()
    {
        var project = ProjectOf(
            Image("a.HEIC"),
            Image("b.jpg", exif: "2025:06:14 18:30:13"),
            Image("excluded.jpg", edits: new ImageEdits { Excluded = true }),
            Image("gone.jpg", status: ImageStatus.Removed));

        var rows = ProjectNaming.Plan(project);

        Assert.Equal(["a.HEIC", "b.jpg"], rows.Select(r => r.File));
        Assert.Equal(["20250614_183012.jpg", "20250614_183013.jpg"], rows.Select(r => r.Name.OutputName));
        Assert.All(rows, r => Assert.Equal(DateSource.ExifOriginal, r.Date.Source));
    }

    [Fact]
    public void Excluded_images_do_not_take_a_name()
    {
        var project = ProjectOf(
            Image("a.jpg", edits: new ImageEdits { Excluded = true }),
            Image("b.jpg"));

        Assert.Equal("20250614_183012.jpg", ProjectNaming.Plan(project).Single().Name.OutputName);
    }

    [Fact]
    public void A_manual_date_wins_and_an_undated_image_gets_the_modification_time_as_a_suggestion()
    {
        ManualDate.TryCreate(new DateOnly(2024, 12, 24), null, out var christmas);
        var project = ProjectOf(
            Image("a.jpg", edits: new ImageEdits { Date = christmas }),
            Image("scan.jpg", exif: null, make: null, model: null));

        var rows = ProjectNaming.Plan(project);

        Assert.Equal((DateSource.Manual, "20241224_000000.jpg"), (rows[0].Date.Source, rows[0].Name.OutputName));
        Assert.Equal((DateSource.None, NameKind.Original, "scan.jpg"), (rows[1].Date.Source, rows[1].Name.Kind, rows[1].Name.OutputName));
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).LocalDateTime, rows[1].Date.Suggestion);
    }

    [Fact]
    public void The_camera_clock_offset_moves_the_date_and_the_name()
    {
        var project = ProjectOf(Image("a.jpg"), Image("b.jpg", make: "Apple", model: "iPhone 13"));
        project = project with { Settings = project.Settings.WithClockOffset("Canon EOS 600D", TimeSpan.FromHours(-1)) };

        var rows = ProjectNaming.Plan(project);

        Assert.Equal("20250614_173012.jpg", rows[0].Name.OutputName);
        Assert.Equal(TimeSpan.FromHours(-1), rows[0].Date.ClockOffset);
        Assert.Equal("Canon EOS 600D", rows[0].Camera);
        Assert.Equal("20250614_183012.jpg", rows[1].Name.OutputName);
    }

    [Fact]
    public void Setting_a_zero_offset_removes_it()
    {
        var settings = ProjectSettings.Default.WithClockOffset("Canon EOS 600D", TimeSpan.FromHours(1));

        Assert.Equal(TimeSpan.FromHours(1), settings.ClockOffsets["canon eos 600d"]);
        Assert.Empty(settings.WithClockOffset("CANON EOS 600D", TimeSpan.Zero).ClockOffsets);
        Assert.Empty(ProjectSettings.Default.ClockOffsets);
    }

    [Fact]
    public void Cameras_are_counted_and_saved_offsets_of_missing_cameras_stay_listed()
    {
        var project = ProjectOf(
            Image("a.jpg"),
            Image("b.jpg"),
            Image("c.jpg", make: "Apple", model: "iPhone 13"),
            Image("d.jpg", make: null, model: null),
            Image("e.jpg", status: ImageStatus.Removed));
        project = project with { Settings = project.Settings.WithClockOffset("Nikon D70", TimeSpan.FromDays(1)) };

        var cameras = ProjectNaming.Cameras(project);

        Assert.Equal(
            [new CameraClock("Apple iPhone 13", 1, TimeSpan.Zero), new CameraClock("Canon EOS 600D", 2, TimeSpan.Zero), new CameraClock("Nikon D70", 0, TimeSpan.FromDays(1))],
            cameras);
    }

    [Fact]
    public void A_name_is_checked_against_the_others_before_it_is_stored()
    {
        var project = ProjectOf(
            Image("a.jpg", edits: new ImageEdits { Name = "beach" }),
            Image("b.jpg", exif: "2025:06:14 18:30:13"));

        Assert.Equal("a.jpg", ProjectNaming.Check(project, "b.jpg", "BEACH.jpg")!.ConflictsWith);
        Assert.Equal(FileNameProblem.InvalidCharacter, ProjectNaming.Check(project, "b.jpg", "a/b")!.Problem);
        Assert.Equal("sunset.jpg", ProjectNaming.Check(project, "b.jpg", "sunset")!.OutputName);
        // Empty means automatic.
        Assert.Equal((NameKind.Dated, "20250614_183013.jpg"), (ProjectNaming.Check(project, "b.jpg", " ")!.Kind, ProjectNaming.Check(project, "b.jpg", " ")!.OutputName));
        // The stored project is not changed by a check.
        Assert.Null(project.Find("b.jpg")!.Edits.Name);
    }

    [Fact]
    public void A_manual_name_pushes_a_generated_name_to_the_next_suffix()
    {
        var project = ProjectOf(
            Image("a.jpg"),
            Image("b.jpg", exif: "2025:01:01 00:00:00", edits: new ImageEdits { Name = "20250614_183012" }));

        var rows = ProjectNaming.Plan(project);

        Assert.Equal("20250614_183012_2.jpg", rows[0].Name.OutputName);
        Assert.Equal((NameKind.Manual, "20250614_183012.jpg"), (rows[1].Name.Kind, rows[1].Name.OutputName));
    }

    [Fact]
    public void The_undated_hint_of_the_review_follows_a_manual_date()
    {
        ManualDate.TryCreate(new DateOnly(2024, 12, 24), null, out var christmas);
        var project = ProjectOf(Image("scan.jpg", exif: null), Image("dated.jpg"));

        Assert.Equal(["scan.jpg"], ImagePlanner.PlanAll(project).Undated);
        project = project.WithImage("scan.jpg", i => i with { Edits = i.Edits with { Date = christmas } });
        Assert.Empty(ImagePlanner.PlanAll(project).Undated);
    }
}
