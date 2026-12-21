using AlbumManager.Core.Export;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Export;

public sealed class IncrementalExportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("incremental-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static readonly DateTimeOffset T0 = new(2025, 6, 14, 18, 30, 12, TimeSpan.Zero);
    private static readonly FileIdentity Source = new(1_000_000, T0);
    private static readonly ExportProfile Profile = ExportProfile.Default;
    private static readonly CropSettings Crop = CropSettings.Default;

    private static ExportJob CropJob(string file = "a.jpg", string output = "a_out.jpg", int rotation = 0, CropRect? crop = null) =>
        new(file, "/photos/" + file, output, rotation,
            new ImagePlan(file, 4000, 3000, FitMode.Crop, crop ?? new CropRect(0, 166, 4000, 2667), null, CropFlags.None, Array.Empty<FaceBox>(), true), false);

    private static ExportJob PadJob(FitMode fit = FitMode.Pad, string output = "s.jpg") =>
        new("s.png", "/photos/s.png", output, 0,
            new ImagePlan("s.png", 1000, 1000, fit, null, new PadPlan(1500, 1000, 250, 0, new CropRect(0, 0, 1500, 1000)), CropFlags.None, Array.Empty<FaceBox>(), true), false);

    private static string Print(ExportJob job, FileIdentity? source = null, ExportProfile? profile = null, CropSettings? crop = null) =>
        ExportFingerprint.Of(job, source ?? Source, profile ?? Profile, crop ?? Crop);

    // ---- The fingerprint: any input changes it (acceptance criterion 2) ----

    [Fact]
    public void The_same_inputs_give_the_same_fingerprint()
    {
        Assert.Equal(Print(CropJob()), Print(CropJob()));
        Assert.Equal(32, Print(CropJob()).Length);
    }

    [Fact]
    public void A_change_to_the_source_file_changes_the_fingerprint()
    {
        Assert.NotEqual(Print(CropJob()), Print(CropJob(), Source with { Size = 1_000_001 }));
        Assert.NotEqual(Print(CropJob()), Print(CropJob(), Source with { ModifiedUtc = T0.AddSeconds(1) }));
        Assert.NotEqual(Print(CropJob()), ExportFingerprint.Of(CropJob(), null, Profile, Crop));
        Assert.NotEqual(Print(CropJob()), Print(CropJob(file: "b.jpg")));
    }

    [Fact]
    public void A_change_to_the_crop_rotation_fit_or_name_changes_the_fingerprint()
    {
        string before = Print(CropJob());

        Assert.NotEqual(before, Print(CropJob(crop: new CropRect(0, 160, 4000, 2667))));
        Assert.NotEqual(before, Print(CropJob(rotation: 90)));
        Assert.NotEqual(before, Print(CropJob(output: "b_out.jpg")));
        var job = CropJob();
        Assert.NotEqual(before, Print(job with { Plan = job.Plan with { Fit = FitMode.Pad, Crop = null, Pad = new PadPlan(4500, 3000, 250, 0, new CropRect(0, 0, 4500, 3000)) } }));
        Assert.NotEqual(Print(PadJob(FitMode.Pad)), Print(PadJob(FitMode.PadTrim)));
    }

    [Fact]
    public void Flags_and_rotations_that_turn_the_same_way_do_not_change_the_fingerprint()
    {
        var job = CropJob();

        Assert.Equal(Print(job), Print(job with { Plan = job.Plan with { Flags = CropFlags.NoFace | CropFlags.LowResolution } }));
        Assert.Equal(Print(CropJob(rotation: 90)), Print(CropJob(rotation: 450)));
        Assert.Equal(Print(CropJob(rotation: 270)), Print(CropJob(rotation: -90)));
    }

    [Theory]
    [MemberData(nameof(ProfileChanges))]
    public void A_change_to_the_profile_changes_the_fingerprint(ExportProfile changed) =>
        Assert.NotEqual(Print(PadJob()), Print(PadJob(), profile: changed));

    public static TheoryData<ExportProfile> ProfileChanges() =>
    [
        Profile with { JpegQuality = 90 },
        Profile with { Chroma = ChromaSubsampling.Half },
        Profile with { ColorSpace = ColorSpaceMode.KeepEmbedded },
        Profile with { PadColor = "#FFFFFF" },
        Profile with { KeepExif = false },
        Profile with { StripGps = true },
    ];

    [Fact]
    public void Settings_that_do_not_touch_the_output_leave_the_fingerprint()
    {
        Assert.Equal(Print(CropJob()), Print(CropJob(), profile: Profile with { Name = "Mine", Dpi = 600 }));
        Assert.Equal(Print(PadJob()), Print(PadJob(), profile: Profile with { PadColor = "#000000 " }));
        // A crop has no padding, a PNG has no JPEG quality, GPS needs EXIF.
        Assert.Equal(Print(CropJob()), Print(CropJob(), profile: Profile with { PadColor = "#FFFFFF" }));
        Assert.Equal(Print(PadJob(output: "s.png")), Print(PadJob(output: "s.png"), profile: Profile with { JpegQuality = 80, Chroma = ChromaSubsampling.Half }));
        var noExif = Profile with { KeepExif = false };
        Assert.Equal(Print(CropJob(), profile: noExif), Print(CropJob(), profile: noExif with { StripGps = true }));
    }

    [Fact]
    public void A_pad_trim_also_depends_on_the_ratio_it_trims_to() =>
        Assert.NotEqual(Print(PadJob(FitMode.PadTrim)), Print(PadJob(FitMode.PadTrim), crop: Crop with { Aspect = new AspectRatio(4, 3) }));

    // ---- Comparing with the manifest ----

    private sealed class Files
    {
        public Dictionary<string, FileIdentity> All { get; } = new(StringComparer.Ordinal);

        public FileIdentity? Identify(string path) => All.GetValueOrDefault(path);
    }

    private const string Out = "/prints";

    private static string OutPath(string name) => Path.Combine(Out, name);

    private static ExportBatch Batch(params ExportJob[] jobs) => new(Out, jobs, [], ExportFolderProblem.None);

    private static FileIdentity Written(int n) => new(2000 + n, T0.AddDays(1));

    private static ManifestEntry Entry(ExportJob job, FileIdentity output, string? fingerprint = null) =>
        new(job.OutputName, job.File, fingerprint ?? Print(job), 4000, 2667, output.Size, output.ModifiedUtc);

    [Fact]
    public void Each_image_is_new_changed_unchanged_or_unrecorded()
    {
        ExportJob unchanged = CropJob("u.jpg", "u_out.jpg"), inputs = CropJob("i.jpg", "i_out.jpg", rotation: 90), edited = CropJob("e.jpg", "e_out.jpg"),
            deleted = CropJob("d.jpg", "d_out.jpg"), fresh = CropJob("n.jpg", "n_out.jpg"), foreign = CropJob("f.jpg", "f_out.jpg");
        var files = new Files();
        foreach (var job in new[] { unchanged, inputs, edited, deleted, fresh, foreign })
        {
            files.All[job.SourcePath] = Source;
        }
        files.All[OutPath("u_out.jpg")] = Written(1);
        files.All[OutPath("i_out.jpg")] = Written(2);
        files.All[OutPath("e_out.jpg")] = Written(3) with { ModifiedUtc = T0.AddDays(2) };
        files.All[OutPath("f_out.jpg")] = Written(4);
        var manifest = new ExportManifest(
        [
            Entry(unchanged, Written(1)),
            Entry(inputs, Written(2), fingerprint: Print(CropJob("i.jpg", "i_out.jpg"))),   // exported before the rotation
            Entry(edited, Written(3)),
            Entry(deleted, Written(5)),
        ]);

        var changes = IncrementalExport.Compare(Batch(unchanged, inputs, edited, deleted, fresh, foreign), manifest, Profile, Crop, files.Identify);

        Assert.Equal(
            [
                (ExportChangeKind.Unchanged, ExportChangeReason.None),
                (ExportChangeKind.Changed, ExportChangeReason.Inputs),
                (ExportChangeKind.Changed, ExportChangeReason.OutputEdited),
                (ExportChangeKind.Changed, ExportChangeReason.OutputMissing),
                (ExportChangeKind.New, ExportChangeReason.None),
                (ExportChangeKind.Unrecorded, ExportChangeReason.None),
            ],
            changes.Items.Select(i => (i.Kind, i.Reason)));
        Assert.Equal((1, 3, 1, 1), (changes.NewCount, changes.ChangedCount, changes.UnchangedCount, changes.UnrecordedCount));
        Assert.False(changes.IsFresh);
        Assert.Empty(changes.Obsolete);
    }

    [Fact]
    public void A_changed_source_file_marks_the_image_changed()
    {
        var job = CropJob();
        var files = new Files();
        files.All[job.SourcePath] = Source with { ModifiedUtc = T0.AddMinutes(5) };
        files.All[OutPath(job.OutputName)] = Written(1);

        var changes = IncrementalExport.Compare(Batch(job), new ExportManifest([Entry(job, Written(1))]), Profile, Crop, files.Identify);

        Assert.Equal((ExportChangeKind.Changed, ExportChangeReason.Inputs), (changes.Items[0].Kind, changes.Items[0].Reason));
    }

    [Fact]
    public void A_new_profile_marks_every_image_changed()
    {
        var job = CropJob();
        var files = new Files();
        files.All[job.SourcePath] = Source;
        files.All[OutPath(job.OutputName)] = Written(1);

        var changes = IncrementalExport.Compare(Batch(job), new ExportManifest([Entry(job, Written(1))]), Profile with { JpegQuality = 80 }, Crop, files.Identify);

        Assert.Equal(ExportChangeKind.Changed, Assert.Single(changes.Items).Kind);
    }

    [Fact]
    public void Recorded_outputs_that_this_export_no_longer_makes_are_obsolete_while_they_are_there()
    {
        var kept = CropJob("a.jpg", "a_out.jpg");
        var renamedBefore = CropJob("b.jpg", "b_old.jpg");
        var excluded = CropJob("c.jpg", "c_out.jpg");
        var gone = CropJob("d.jpg", "d_out.jpg");
        var files = new Files();
        files.All[kept.SourcePath] = Source;
        files.All[OutPath("a_out.jpg")] = Written(1);
        files.All[OutPath("b_old.jpg")] = Written(2);
        files.All[OutPath("c_out.jpg")] = Written(3);
        var manifest = new ExportManifest([Entry(kept, Written(1)), Entry(renamedBefore, Written(2)), Entry(excluded, Written(3)), Entry(gone, Written(4))]);

        var changes = IncrementalExport.Compare(Batch(kept, CropJob("b.jpg", "b_new.jpg")), manifest, Profile, Crop, files.Identify);

        Assert.Equal(["b_old.jpg", "c_out.jpg"], changes.Obsolete.Select(o => o.Output));
        Assert.False(changes.IsFresh);
    }

    [Fact]
    public void A_folder_without_a_manifest_and_outputs_is_fresh()
    {
        var job = CropJob();
        var files = new Files();
        files.All[job.SourcePath] = Source;

        var changes = IncrementalExport.Compare(Batch(job), ExportManifest.Empty, Profile, Crop, files.Identify);

        Assert.True(changes.IsFresh);
        Assert.Equal(ExportChangeKind.New, changes.Items[0].Kind);
    }

    [Fact]
    public void Output_names_compare_as_Windows_does()
    {
        var job = CropJob(output: "A_OUT.JPG");
        var files = new Files();
        files.All[job.SourcePath] = Source;
        files.All[OutPath("A_OUT.JPG")] = Written(1);
        var manifest = new ExportManifest([Entry(job, Written(1)) with { Output = "a_out.jpg" }]);

        var changes = IncrementalExport.Compare(Batch(job), manifest, Profile, Crop, files.Identify);

        Assert.Equal(ExportChangeKind.Unchanged, changes.Items[0].Kind);
        Assert.Empty(changes.Obsolete);
    }

    // ---- What is written ----

    private static ExportChangeSet Set(params (ExportJob Job, ExportChangeKind Kind)[] items) =>
        new(Out, items.Select(i => new ExportChange(i.Job, i.Kind, ExportChangeReason.None, Print(i.Job), i.Kind is ExportChangeKind.Unchanged or ExportChangeKind.Changed ? Entry(i.Job, Written(1)) : null)).ToList(), []);

    [Fact]
    public void Only_changes_writes_new_and_changed_images_and_leaves_unchanged_ones()
    {
        var set = Set((CropJob("n.jpg", "n.jpg"), ExportChangeKind.New), (CropJob("c.jpg", "c.jpg"), ExportChangeKind.Changed),
            (CropJob("u.jpg", "u.jpg"), ExportChangeKind.Unchanged), (CropJob("x.jpg", "x.jpg"), ExportChangeKind.Unrecorded));

        var work = IncrementalExport.Decide(set, ExportMode.Changes, replaceUnrecorded: false);

        Assert.Equal(["c.jpg"], work.Replace.Order());
        var unchanged = Assert.Single(work.Unchanged);
        Assert.Equal(("u.jpg", ExportItemStatus.Unchanged, 4000, 2667, OutPath("u.jpg")), (unchanged.Key, unchanged.Value.Status, unchanged.Value.Width, unchanged.Value.Height, unchanged.Value.OutputPath));

        Assert.Equal(["c.jpg", "x.jpg"], IncrementalExport.Decide(set, ExportMode.Changes, replaceUnrecorded: true).Replace.Order());
    }

    [Fact]
    public void Rewrite_all_writes_every_image_and_replaces_only_unrecorded_files_on_a_yes()
    {
        var set = Set((CropJob("n.jpg", "n.jpg"), ExportChangeKind.New), (CropJob("c.jpg", "c.jpg"), ExportChangeKind.Changed),
            (CropJob("u.jpg", "u.jpg"), ExportChangeKind.Unchanged), (CropJob("x.jpg", "x.jpg"), ExportChangeKind.Unrecorded));

        var work = IncrementalExport.Decide(set, ExportMode.RewriteAll, replaceUnrecorded: false);

        Assert.Equal(["c.jpg", "u.jpg"], work.Replace.Order());
        Assert.Empty(work.Unchanged);
    }

    // ---- Recording what was written ----

    [Fact]
    public void The_manifest_records_written_outputs_and_forgets_cleared_and_missing_ones()
    {
        ExportJob written = CropJob("w.jpg", "w.jpg"), failed = CropJob("f.jpg", "f.jpg"), unchanged = CropJob("u.jpg", "u.jpg");
        var files = new Files();
        files.All[OutPath("w.jpg")] = Written(1);
        files.All[OutPath("f.jpg")] = Written(2);
        files.All[OutPath("u.jpg")] = Written(3);
        var old = new ExportManifest(
        [
            Entry(failed, Written(2), fingerprint: "old"),
            Entry(unchanged, Written(3)),
            new ManifestEntry("obsolete.jpg", "o.jpg", "x", 1, 1, 1, T0),
            new ManifestEntry("deleted.jpg", "d.jpg", "x", 1, 1, 1, T0),
        ]);
        files.All[OutPath("obsolete.jpg")] = new FileIdentity(1, T0);
        var set = Set((written, ExportChangeKind.New), (failed, ExportChangeKind.Changed), (unchanged, ExportChangeKind.Unchanged));
        ExportOutcome[] outcomes =
        [
            new("w.jpg", OutPath("w.jpg"), 4000, 2667, ExportItemStatus.Written),
            new("f.jpg", null, 0, 0, ExportItemStatus.Failed, "boom"),
            new("u.jpg", OutPath("u.jpg"), 4000, 2667, ExportItemStatus.Unchanged),
        ];

        var manifest = IncrementalExport.Record(old, set, outcomes, ["obsolete.jpg"], files.Identify);

        Assert.Equal(["f.jpg", "u.jpg", "w.jpg"], manifest.Entries.Select(e => e.Output));
        Assert.Equal(new ManifestEntry("w.jpg", "w.jpg", Print(written), 4000, 2667, Written(1).Size, Written(1).ModifiedUtc), manifest.Find("w.jpg"));
        Assert.Equal("old", manifest.Find("f.jpg")!.Fingerprint);   // tried again next time
        Assert.Equal(old.Find("u.jpg"), manifest.Find("u.jpg"));
    }

    [Fact]
    public void The_manifest_survives_a_round_trip_and_unreadable_ones_are_empty()
    {
        var manifest = new ExportManifest([new ManifestEntry("b.jpg", "sub/b.jpg", "abc", 1500, 1000, 12345, T0), new ManifestEntry("a.jpg", "a.jpg", "def", 1000, 1500, 999, T0.AddHours(1))]);

        manifest.Save(_folder);
        var loaded = ExportManifest.Load(_folder);

        Assert.Equal(manifest.Entries, loaded.Entries);
        Assert.Equal(["a.jpg", "b.jpg"], loaded.Entries.Select(e => e.Output));
        Assert.Contains("\"version\": 1", File.ReadAllText(Path.Combine(_folder, ExportManifest.FileName)), StringComparison.Ordinal);
        Assert.Empty(ExportManifest.FromJson("{ not json").Entries);
        Assert.Empty(ExportManifest.FromJson("""{ "version": 99, "outputs": [ { "output": "a.jpg", "source": "a.jpg", "fingerprint": "x" } ] }""").Entries);
        Assert.Empty(ExportManifest.Load(Path.Combine(_folder, "nowhere")).Entries);
    }

    // ---- Obsolete outputs and the changes folder, on disk ----

    private string Touch(string name, string? folder = null)
    {
        string path = Path.Combine(folder ?? _folder, name);
        File.WriteAllText(path, name);
        return path;
    }

    private static ManifestEntry Recorded(string output) => new(output, output, "x", 1, 1, 1, T0);

    [Fact]
    public void Obsolete_outputs_are_kept_deleted_or_moved()
    {
        Touch("a.jpg");
        Touch("b.jpg");
        var now = new DateTime(2026, 12, 21, 11, 5, 9);

        Assert.Empty(IncrementalExport.ClearObsolete(_folder, [Recorded("a.jpg")], ObsoleteAction.Keep, now).Cleared);
        Assert.True(File.Exists(Path.Combine(_folder, "a.jpg")));

        var moved = IncrementalExport.ClearObsolete(_folder, [Recorded("a.jpg")], ObsoleteAction.Move, now);
        Assert.Equal(["a.jpg"], moved.Cleared);
        Assert.Equal(Path.Combine(_folder, "obsolete-2026-12-21_110509"), moved.Folder);
        Assert.True(File.Exists(Path.Combine(moved.Folder!, "a.jpg")));
        Assert.False(File.Exists(Path.Combine(_folder, "a.jpg")));

        var deleted = IncrementalExport.ClearObsolete(_folder, [Recorded("b.jpg"), Recorded("gone.jpg")], ObsoleteAction.Delete, now);
        Assert.Equal(["b.jpg", "gone.jpg"], deleted.Cleared);   // already gone counts as cleared
        Assert.False(File.Exists(Path.Combine(_folder, "b.jpg")));
    }

    [Fact]
    public void Written_files_are_copied_to_a_dated_changes_folder()
    {
        string a = Touch("a.jpg");
        Touch("u.jpg");
        var now = new DateTime(2026, 12, 21, 11, 5, 9);
        Directory.CreateDirectory(Path.Combine(_folder, "changes-2026-12-21_110509"));   // one in the same second

        string? folder = IncrementalExport.CopyChanges(_folder,
            [new ExportOutcome("a", a, 1, 1, ExportItemStatus.Written), new ExportOutcome("u", Path.Combine(_folder, "u.jpg"), 1, 1, ExportItemStatus.Unchanged)], now);

        Assert.Equal(Path.Combine(_folder, "changes-2026-12-21_110509-2"), folder);
        Assert.Equal(["a.jpg"], Directory.GetFiles(folder!).Select(Path.GetFileName));
        Assert.Null(IncrementalExport.CopyChanges(_folder, [new ExportOutcome("u", "u", 1, 1, ExportItemStatus.Unchanged)], now));
    }

    [Fact]
    public void An_unchanged_pad_trim_is_verified_against_its_recorded_size() =>
        Assert.Equal((1200, 800), ExportVerifier.ExpectedSize(PadJob(FitMode.PadTrim), new ExportOutcome("s.png", null, 1200, 800, ExportItemStatus.Unchanged)));
}
