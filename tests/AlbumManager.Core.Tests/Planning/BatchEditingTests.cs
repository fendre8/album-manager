using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

public class BatchEditingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static ProjectImage Image(string file, CaptureDate? taken = null, string? model = null, ImageEdits? edits = null) => new()
    {
        File = file,
        Identity = new FileIdentity(1, DateTimeOffset.UnixEpoch),
        Metadata = new ImageMetadata { Format = "JPEG", StoredWidth = 4000, StoredHeight = 3000, DateTimeOriginal = taken, Make = model is null ? null : "Acme", Model = model },
        Edits = edits ?? ImageEdits.None,
    };

    private static CaptureDate At(int hour, int minute = 0, DatePrecision precision = DatePrecision.Second) =>
        new(new DateTime(2025, 6, 14, hour, minute, 0), null, precision);

    private static Project Start(params ProjectImage[] images) => new() { SourceFolder = @"C:\photos", Images = images };

    private static ImageEdits EditsOf(Project p, string file) => p.Find(file)!.Edits;

    [Fact]
    public void Exclude_applies_to_the_selection_only()
    {
        var p = Start(Image("a.jpg"), Image("b.jpg"), Image("c.jpg"));

        var after = BatchEditing.ToggleExcluded(p, ["a.jpg", "c.jpg"]);

        Assert.True(EditsOf(after, "a.jpg").Excluded);
        Assert.False(EditsOf(after, "b.jpg").Excluded);
        Assert.True(EditsOf(after, "c.jpg").Excluded);
    }

    [Fact]
    public void Exclude_excludes_a_mixed_selection_and_includes_an_all_excluded_one()
    {
        var p = Start(Image("a.jpg", edits: new ImageEdits { Excluded = true }), Image("b.jpg"));

        var mixed = BatchEditing.ToggleExcluded(p, ["a.jpg", "b.jpg"]);
        var back = BatchEditing.ToggleExcluded(mixed, ["a.jpg", "b.jpg"]);

        Assert.True(EditsOf(mixed, "a.jpg").Excluded && EditsOf(mixed, "b.jpg").Excluded);
        Assert.False(EditsOf(back, "a.jpg").Excluded || EditsOf(back, "b.jpg").Excluded);
    }

    [Fact]
    public void Fit_keeps_a_manual_crop_for_when_it_goes_back_to_crop()
    {
        var crop = new CropRect(0, 0, 1500, 1000);
        var p = Start(Image("a.jpg", edits: new ImageEdits { Crop = crop }), Image("b.jpg"));

        var padded = BatchEditing.SetFit(p, ["a.jpg", "b.jpg"], FitMode.Pad);
        var cropped = BatchEditing.SetFit(padded, ["a.jpg"], FitMode.Crop);

        Assert.Equal((FitMode?)FitMode.Pad, EditsOf(padded, "a.jpg").Fit);
        Assert.Equal((FitMode?)FitMode.Pad, EditsOf(padded, "b.jpg").Fit);
        Assert.Equal(crop, EditsOf(padded, "a.jpg").Crop);
        Assert.Equal((FitMode?)FitMode.Crop, EditsOf(cropped, "a.jpg").Fit);
    }

    [Fact]
    public void Reset_drops_crop_and_fit_but_keeps_rotation_and_exclusion()
    {
        var edits = new ImageEdits { Crop = new CropRect(0, 0, 1500, 1000), Fit = FitMode.Pad, Rotation = 90, Excluded = true };
        var p = Start(Image("a.jpg", edits: edits));

        var after = BatchEditing.ResetCrop(p, ["a.jpg"]);

        Assert.Equal(edits with { Crop = null, Fit = null }, EditsOf(after, "a.jpg"));
    }

    [Fact]
    public void Rotate_turns_every_selected_image_with_its_crop()
    {
        var p = Start(Image("a.jpg", edits: new ImageEdits { Crop = new CropRect(0, 0, 1500, 1000) }), Image("b.jpg", edits: new ImageEdits { Rotation = 270 }));

        var after = BatchEditing.Rotate(p, ["a.jpg", "b.jpg"], 90);

        Assert.Equal((90, new CropRect(2000, 0, 1000, 1500)), (EditsOf(after, "a.jpg").Rotation, EditsOf(after, "a.jpg").Crop!.Value));
        Assert.Equal(0, EditsOf(after, "b.jpg").Rotation);
    }

    [Fact]
    public void Set_date_gives_every_image_the_same_manual_date()
    {
        var p = Start(Image("a.jpg", At(9)), Image("b.jpg"));
        var date = At(18, 30, DatePrecision.Minute);

        var after = BatchEditing.SetDate(p, ["a.jpg", "b.jpg"], date);

        Assert.Equal(date, EditsOf(after, "a.jpg").Date);
        Assert.Equal(date, EditsOf(after, "b.jpg").Date);
    }

    [Fact]
    public void Shift_moves_each_date_from_where_it_is_and_keeps_its_precision()
    {
        var p = Start(
            Image("a.jpg", At(9)),
            Image("b.jpg", At(10), edits: new ImageEdits { Date = At(23, 30, DatePrecision.Minute) }),
            Image("c.jpg"));

        var after = BatchEditing.ShiftDates(p, ["a.jpg", "b.jpg", "c.jpg"], TimeSpan.FromHours(1), out int undated);

        Assert.Equal(At(10), EditsOf(after, "a.jpg").Date);
        // Past midnight: the day changes too.
        Assert.Equal(new CaptureDate(new DateTime(2025, 6, 15, 0, 30, 0), null, DatePrecision.Minute), EditsOf(after, "b.jpg").Date);
        Assert.Null(EditsOf(after, "c.jpg").Date);
        Assert.Equal(1, undated);
    }

    [Fact]
    public void Shift_starts_from_the_corrected_camera_time()
    {
        var p = Start(Image("a.jpg", At(9), model: "X100"));
        // The camera key is what the resolver uses; take it from there rather than guess its form.
        string key = ProjectNaming.Cameras(p).Single().Key;
        p = p with { Settings = ProjectSettings.Default.WithClockOffset(key, TimeSpan.FromHours(2)) };

        var after = BatchEditing.ShiftDates(p, ["a.jpg"], TimeSpan.FromMinutes(-30), out _);

        Assert.Equal(At(10, 30), EditsOf(after, "a.jpg").Date);
    }

    [Fact]
    public void A_batch_is_one_undo_step()
    {
        var history = new EditHistory();
        var p0 = Start(Image("a.jpg"), Image("b.jpg"), Image("c.jpg"));

        var p1 = BatchEditing.SetFit(p0, ["a.jpg", "b.jpg", "c.jpg"], FitMode.Pad);
        history.Record(p0, p1, EditKind.Fit, T0);
        var undone = history.Undo(p1, out var edit);

        Assert.Equal(3, edit!.Files.Count);
        Assert.False(history.CanUndo);
        Assert.All(undone!.Images, i => Assert.Null(i.Edits.Fit));
    }

    [Fact]
    public void Nothing_to_change_returns_the_same_project()
    {
        var p = Start(Image("a.jpg"), Image("b.jpg", edits: new ImageEdits { Fit = FitMode.Pad }));

        Assert.Same(p, BatchEditing.SetFit(p, ["b.jpg"], FitMode.Pad));
        Assert.Same(p, BatchEditing.ResetCrop(p, ["a.jpg"]));
        Assert.Same(p, BatchEditing.ToggleExcluded(p, []));
        Assert.Same(p, BatchEditing.ShiftDates(p, ["a.jpg"], TimeSpan.FromHours(1), out _));
        Assert.Same(p, BatchEditing.SetFit(p, ["missing.jpg"], FitMode.Crop));
    }
}
