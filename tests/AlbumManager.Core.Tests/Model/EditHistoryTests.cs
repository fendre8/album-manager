using AlbumManager.Core.Faces;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Model;

public class EditHistoryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private static ProjectImage Image(string file) => new()
    {
        File = file,
        Identity = new FileIdentity(1, DateTimeOffset.UnixEpoch),
        Metadata = new ImageMetadata { Format = "JPEG", StoredWidth = 4000, StoredHeight = 3000 },
    };

    private static Project Start() => new() { SourceFolder = @"C:\photos", Images = [Image("a.jpg"), Image("b.jpg"), Image("c.jpg")] };

    private static Project Edit(Project p, string file, Func<ImageEdits, ImageEdits> change) =>
        p.WithImage(file, i => i with { Edits = change(i.Edits) });

    private static (EditHistory History, Project Project) Do(EditHistory history, Project project, EditKind kind, DateTimeOffset at, Func<Project, Project> change)
    {
        var after = change(project);
        history.Record(project, after, kind, at);
        return (history, after);
    }

    [Fact]
    public void Undo_and_redo_walk_back_and_forth()
    {
        var history = new EditHistory();
        var p0 = Start();
        var (_, p1) = Do(history, p0, EditKind.Rotation, T0, p => Edit(p, "a.jpg", e => e with { Rotation = 90 }));
        var (_, p2) = Do(history, p1, EditKind.Exclusion, T0.AddSeconds(5), p => Edit(Edit(p, "b.jpg", e => e with { Excluded = true }), "c.jpg", e => e with { Excluded = true }));

        Assert.Equal(EditKind.Exclusion, history.NextUndo!.Kind);
        Assert.Equal(["b.jpg", "c.jpg"], history.NextUndo.Files);

        var u1 = history.Undo(p2, out var undone)!;
        Assert.Equal(EditKind.Exclusion, undone!.Kind);
        Assert.False(u1.Find("b.jpg")!.Edits.Excluded);
        Assert.Equal(90, u1.Find("a.jpg")!.Edits.Rotation);

        var u2 = history.Undo(u1, out _)!;
        Assert.All(u2.Images, i => Assert.True(i.Edits.IsNone));
        Assert.False(history.CanUndo);
        Assert.Null(history.Undo(u2, out _));

        var r1 = history.Redo(u2, out var redone)!;
        Assert.Equal(EditKind.Rotation, redone!.Kind);
        Assert.Equal(90, r1.Find("a.jpg")!.Edits.Rotation);
        var r2 = history.Redo(r1, out _)!;
        Assert.True(r2.Find("c.jpg")!.Edits.Excluded);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void A_new_edit_clears_the_redo_list()
    {
        var history = new EditHistory();
        var (_, p1) = Do(history, Start(), EditKind.Rotation, T0, p => Edit(p, "a.jpg", e => e with { Rotation = 90 }));
        var back = history.Undo(p1, out _)!;
        Assert.True(history.CanRedo);

        Do(history, back, EditKind.Name, T0.AddSeconds(5), p => Edit(p, "b.jpg", e => e with { Name = "x" }));

        Assert.False(history.CanRedo);
        Assert.Equal(EditKind.Name, history.NextUndo!.Kind);
    }

    [Fact]
    public void No_change_records_nothing()
    {
        var history = new EditHistory();
        var p = Start();

        Assert.False(history.Record(p, p, EditKind.Fit, T0));
        Assert.False(history.Record(p, Edit(p, "a.jpg", e => e with { Rotation = 0 }), EditKind.Rotation, T0));
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void Undo_keeps_the_analysis_that_arrived_meanwhile()
    {
        var history = new EditHistory();
        var (_, p1) = Do(history, Start(), EditKind.Rotation, T0, p => Edit(p, "a.jpg", e => e with { Rotation = 180 }));
        var analysis = new ImageAnalysis([new FaceBox(0.1, 0.1, 0.1, 0.1, 0.9, FaceSource.YuNet)], null);
        var analysed = p1.WithAnalysis("a.jpg", p1.Find("a.jpg")!.Identity, analysis);

        var undone = history.Undo(analysed, out _)!;

        Assert.Equal(0, undone.Find("a.jpg")!.Edits.Rotation);
        Assert.Same(analysis, undone.Find("a.jpg")!.Analysis);
    }

    [Fact]
    public void Quick_crop_nudges_of_one_image_are_one_step()
    {
        var history = new EditHistory();
        var p = Start();
        var crops = new[] { new CropRect(0, 0, 3000, 2000), new CropRect(10, 0, 3000, 2000), new CropRect(20, 0, 3000, 2000) };
        for (int n = 0; n < crops.Length; n++)
        {
            var crop = crops[n];
            (_, p) = Do(history, p, EditKind.Crop, T0.AddMilliseconds(400 * n), q => Edit(q, "a.jpg", e => e with { Crop = crop }));
        }
        // Later than the window: a new step.
        (_, p) = Do(history, p, EditKind.Crop, T0.AddSeconds(5), q => Edit(q, "a.jpg", e => e with { Crop = new CropRect(30, 0, 3000, 2000) }));

        var once = history.Undo(p, out _)!;
        Assert.Equal(crops[2], once.Find("a.jpg")!.Edits.Crop);
        var twice = history.Undo(once, out _)!;
        Assert.Null(twice.Find("a.jpg")!.Edits.Crop);
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void Crops_of_different_images_or_other_kinds_do_not_merge()
    {
        var history = new EditHistory();
        var p = Start();
        (_, p) = Do(history, p, EditKind.Crop, T0, q => Edit(q, "a.jpg", e => e with { Crop = new CropRect(0, 0, 3000, 2000) }));
        (_, p) = Do(history, p, EditKind.Crop, T0.AddMilliseconds(100), q => Edit(q, "b.jpg", e => e with { Crop = new CropRect(0, 0, 3000, 2000) }));
        (_, p) = Do(history, p, EditKind.Rotation, T0.AddMilliseconds(200), q => Edit(q, "b.jpg", e => e with { Rotation = 90 }));
        (_, p) = Do(history, p, EditKind.Rotation, T0.AddMilliseconds(300), q => Edit(q, "b.jpg", e => e with { Rotation = 180 }));

        int steps = 0;
        while (history.Undo(p, out _) is { } back)
        {
            p = back;
            steps++;
        }
        Assert.Equal(4, steps);
        Assert.All(p.Images, i => Assert.True(i.Edits.IsNone));
    }

    [Fact]
    public void A_nudge_back_to_the_start_leaves_no_step()
    {
        var history = new EditHistory();
        var p = Start() is var s ? Edit(s, "a.jpg", e => e with { Crop = new CropRect(0, 0, 3000, 2000) }) : null!;
        (_, p) = Do(history, p, EditKind.Crop, T0, q => Edit(q, "a.jpg", e => e with { Crop = new CropRect(10, 0, 3000, 2000) }));
        (_, p) = Do(history, p, EditKind.Crop, T0.AddMilliseconds(300), q => Edit(q, "a.jpg", e => e with { Crop = new CropRect(0, 0, 3000, 2000) }));

        Assert.False(history.CanUndo);
    }

    [Fact]
    public void Settings_changes_are_undone_too()
    {
        var history = new EditHistory();
        var p0 = Start();
        var (_, p1) = Do(history, p0, EditKind.ClockOffset, T0, p => p with { Settings = p.Settings.WithClockOffset("Canon EOS 600D", TimeSpan.FromHours(1)) });

        Assert.Empty(history.NextUndo!.Before);
        var back = history.Undo(p1, out _)!;
        Assert.Empty(back.Settings.ClockOffsets);
        Assert.Equal(TimeSpan.FromHours(1), history.Redo(back, out _)!.Settings.ClockOffsets["Canon EOS 600D"]);

        // The same offsets in a new dictionary are no change.
        var copy = p1 with { Settings = p1.Settings with { ClockOffsets = new Dictionary<string, TimeSpan>(p1.Settings.ClockOffsets) } };
        Assert.False(new EditHistory().Record(p1, copy, EditKind.ClockOffset, T0));
    }

    [Fact]
    public void Only_the_newest_steps_are_kept()
    {
        var history = new EditHistory();
        var p = Start();
        for (int n = 0; n < EditHistory.Capacity + 5; n++)
        {
            bool excluded = n % 2 == 0;
            (_, p) = Do(history, p, EditKind.Exclusion, T0.AddSeconds(n), q => Edit(q, "a.jpg", e => e with { Excluded = excluded }));
        }

        int steps = 0;
        while (history.Undo(p, out _) is { } back)
        {
            p = back;
            steps++;
        }
        Assert.Equal(EditHistory.Capacity, steps);
    }
}
