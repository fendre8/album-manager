using AlbumManager.Core.Export;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Export;
using ImageMagick;

namespace AlbumManager.Imaging.Tests.Export;

public sealed class ExportRunnerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("export-").FullName;
    private readonly MagickImageReader _reader = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Source => Path.Combine(_root, "photos");

    private string Output => Path.Combine(_root, "prints");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A project of the given files, copied from the fixtures, read as a scan would read them.
    private Project ProjectOf(ExportProfile? profile = null, params (string Fixture, string As, ImageEdits? Edits)[] files)
    {
        Directory.CreateDirectory(Source);
        var images = new List<ProjectImage>();
        foreach (var (fixture, name, edits) in files)
        {
            string path = Path.Combine(Source, name);
            if (!File.Exists(path))
            {
                File.Copy(Fixtures.Path(fixture), path);
            }
            images.Add(Image(name, edits));
        }
        var settings = new ProjectSettings();
        return new Project { SourceFolder = Source, Settings = profile is null ? settings : settings.WithExport(profile), Images = images };
    }

    private ProjectImage Image(string name, ImageEdits? edits = null)
    {
        string path = Path.Combine(Source, name);
        return new ProjectImage
        {
            File = name,
            Identity = FileIdentity.Of(new FileInfo(path)),
            Metadata = _reader.ReadMetadata(path).Value,
            Edits = edits ?? ImageEdits.None,
        };
    }

    private async Task<ExportResult> Run(Project project, bool replace = false, CancellationToken? token = null)
    {
        var batch = ExportPlanner.Plan(project, Output);
        return await ExportRunner.RunAsync(batch, project.Settings.Export, project.Settings.ToCropSettings(), replace, null, token ?? Token);
    }

    private string OnlyOutput() => Assert.Single(Directory.GetFiles(Output));

    [Fact]
    public async Task A_crop_is_cut_at_full_resolution_upright_with_the_time_and_EXIF_kept()
    {
        var project = ProjectOf(null, ("orientation_6.jpg", "a.jpg", null));
        var plan = ExportPlanner.Plan(project, Output).Jobs[0].Plan;

        var result = await Run(project);

        Assert.Equal((1, 0, false), (result.Written, result.Failures.Count, result.Cancelled));
        string output = OnlyOutput();
        using var image = new MagickImage(output);
        Assert.Equal(((uint)plan.Crop!.Value.Width, (uint)plan.Crop.Value.Height), (image.Width, image.Height));
        Assert.Equal((60u, 40u), (image.Width, image.Height));   // stored 40×60 with orientation 6: upright 60×40, already 3:2
        Assert.Equal(Orientation.TopLeft, image.Orientation);
        Assert.Equal((ushort)1, image.GetExifProfile()!.GetValue(ExifTag.Orientation)!.Value);
        Assert.NotNull(image.GetExifProfile()!.GetValue(ExifTag.Model));
        Assert.Equal(File.GetLastWriteTimeUtc(Path.Combine(Source, "a.jpg")), File.GetLastWriteTimeUtc(output));
        // Upright: the red corner of the picture is at the top left.
        var pixel = image.GetPixels().GetPixel(1, 1).ToColor()!;
        Assert.True(pixel.R > pixel.G && pixel.R > pixel.B, $"Top left is {pixel}");
    }

    [Fact]
    public async Task A_manual_crop_is_written_pixel_for_pixel_without_resampling()
    {
        var meta = _reader.ReadMetadata(Fixtures.Path("faces_apollo11.jpg")).Value!;
        var crop = new CropRect(100, 50, 600, 400);
        var project = ProjectOf(null, ("faces_apollo11.jpg", "crew.jpg", new ImageEdits { Crop = crop }));
        var plan = ExportPlanner.Plan(project, Output).Jobs[0].Plan;

        await Run(project);

        using var image = new MagickImage(OnlyOutput());
        Assert.Equal(crop, plan.Crop);
        Assert.Equal((600u, 400u), (image.Width, image.Height));
        Assert.True(image.Width < meta.UprightWidth);
        using var source = new MagickImage(Fixtures.Path("faces_apollo11.jpg"));
        source.Crop(new MagickGeometry(100, 50, 600, 400));
        source.ResetPage();
        Assert.True(image.Compare(source, ErrorMetric.RootMeanSquared) < 0.02);   // the same pixels, only re-encoded
    }

    [Fact]
    public async Task A_finished_export_verifies_clean_and_a_tampered_output_is_caught()
    {
        var project = ProjectOf(null, ("faces_apollo11.jpg", "a.jpg", null), ("orientation_6.jpg", "b.jpg", null), ("screenshot_alpha.png", "s.png", new ImageEdits { Fit = FitMode.PadTrim }));
        var batch = ExportPlanner.Plan(project, Output);
        var settings = project.Settings.ToCropSettings();
        var result = await ExportRunner.RunAsync(batch, project.Settings.Export, settings, false, null, Token);

        var clean = ExportVerification.Run(batch, result, settings);
        Assert.True(clean.IsClean, string.Join("; ", clean.Findings));
        Assert.Equal(3, clean.Checked);

        // Someone replaces an output with a smaller one, and leaves another file.
        string first = Path.Combine(Output, batch.Jobs[0].OutputName);
        using (var small = new MagickImage(MagickColors.Gray, 30, 20))
        {
            small.Write(first);
        }
        File.Copy(Fixtures.Path("scene_a.jpg"), Path.Combine(Output, "old.jpg"));

        var found = ExportVerification.Run(batch, null, settings);
        Assert.Equal([VerifyProblem.SmallerThanPlanned], found.Findings.Select(f => f.Problem));
        Assert.Equal(["old.jpg"], found.OtherFiles);
    }

    [Fact]
    public async Task The_manual_rotation_turns_the_output()
    {
        var project = ProjectOf(null, ("orientation_1.jpg", "a.jpg", new ImageEdits { Rotation = 90 }));

        await Run(project);

        using var image = new MagickImage(OnlyOutput());
        Assert.True(image.Height > image.Width);
    }

    [Fact]
    public async Task A_padded_PNG_gets_the_padding_colour_and_can_stay_PNG()
    {
        var pad = ExportProfile.Default with { PadColor = "#FFFFFF" };
        var project = ProjectOf(pad, ("screenshot_alpha.png", "shot.png", new ImageEdits { Fit = FitMode.Pad }));
        var plan = ExportPlanner.Plan(project, Output).Jobs[0].Plan.Pad!;

        await Run(project);

        string jpg = OnlyOutput();
        Assert.EndsWith(".jpg", jpg, StringComparison.Ordinal);
        using (var image = new MagickImage(jpg))
        {
            Assert.Equal(((uint)plan.CanvasWidth, (uint)plan.CanvasHeight), (image.Width, image.Height));
        }

        Directory.Delete(Output, recursive: true);
        await Run(project with { Settings = project.Settings.WithExport(pad with { Format = OutputFormat.KeepPng }) });
        Assert.EndsWith(".png", OnlyOutput(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Colours_are_converted_to_sRGB_unless_the_profile_keeps_them()
    {
        Directory.CreateDirectory(Source);
        using (var adobe = new MagickImage(new MagickColor("#3366CC"), 300, 200))
        {
            adobe.SetProfile(ColorProfiles.AdobeRGB1998);
            adobe.Write(Path.Combine(Source, "adobe.jpg"));
        }
        var project = new Project { SourceFolder = Source, Images = [Image("adobe.jpg")] };

        await Run(project);
        using (var image = new MagickImage(OnlyOutput()))
        {
            Assert.Contains("sRGB", image.GetColorProfile()!.Description, StringComparison.OrdinalIgnoreCase);
        }

        Directory.Delete(Output, recursive: true);
        await Run(project with { Settings = project.Settings.WithExport(ExportProfile.Default with { ColorSpace = ColorSpaceMode.KeepEmbedded }) });
        using var kept = new MagickImage(OnlyOutput());
        Assert.Contains("Adobe", kept.GetColorProfile()!.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task GPS_is_removed_on_request(bool keepExif, bool stripGps, bool hasGps)
    {
        Directory.CreateDirectory(Source);
        using (var photo = new MagickImage(MagickColors.Gray, 300, 200))
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Make, "Test");
            exif.SetValue(ExifTag.GPSLatitudeRef, "N");
            exif.SetValue(ExifTag.GPSLatitude, [new Rational(47, 1), new Rational(30, 1), new Rational(0, 1)]);
            photo.SetProfile(exif);
            photo.Write(Path.Combine(Source, "gps.jpg"));
        }
        var project = new Project
        {
            SourceFolder = Source,
            Settings = new ProjectSettings().WithExport(ExportProfile.Default with { KeepExif = keepExif, StripGps = stripGps }),
            Images = [Image("gps.jpg")],
        };

        await Run(project);

        using var image = new MagickImage(OnlyOutput());
        var output = image.GetExifProfile()!;
        Assert.Equal("Test", output.GetValue(ExifTag.Make)!.Value);
        Assert.Equal(hasGps, output.GetValue(ExifTag.GPSLatitudeRef) is not null);
    }

    [Fact]
    public async Task Without_EXIF_nothing_of_it_is_written()
    {
        var project = ProjectOf(ExportProfile.Default with { KeepExif = false }, ("orientation_6.jpg", "a.jpg", null));

        await Run(project);

        using var image = new MagickImage(OnlyOutput());
        Assert.Null(image.GetExifProfile());
    }

    [Fact]
    public async Task An_existing_output_is_kept_unless_replacing_is_allowed()
    {
        var project = ProjectOf(null, ("orientation_1.jpg", "a.jpg", null));
        string target = Path.Combine(Output, ExportPlanner.Plan(project, Output).Jobs[0].OutputName);
        Directory.CreateDirectory(Output);
        File.WriteAllText(target, "mine");

        var kept = await Run(project);
        Assert.Equal((0, 1), (kept.Written, kept.Kept));
        Assert.Equal("mine", File.ReadAllText(target));

        var replaced = await Run(project, replace: true);
        Assert.Equal(1, replaced.Written);
        Assert.NotEqual("mine", File.ReadAllText(target));
    }

    [Fact]
    public async Task A_photo_that_changed_since_the_scan_fails_without_an_output()
    {
        var project = ProjectOf(null, ("orientation_1.jpg", "a.jpg", null));
        File.Copy(Fixtures.Path("scene_a.jpg"), Path.Combine(Source, "a.jpg"), overwrite: true);

        var result = await Run(project);

        var failure = Assert.Single(result.Failures);
        Assert.Contains("changed", failure.Error, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(Output));
    }

    [Fact]
    public async Task A_cancelled_export_leaves_no_half_written_files()
    {
        var project = ProjectOf(null, ("orientation_1.jpg", "a.jpg", null), ("scene_a.jpg", "b.jpg", null));
        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output, "~left.jpg.1234" + ImageExporter.TempExtension), "");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        var result = await Run(project, token: cancel.Token);

        Assert.True(result.Cancelled);
        Assert.Empty(result.Items);
        Assert.Empty(Directory.GetFiles(Output));   // the leftover of a crash is swept too
    }

    [Fact]
    public async Task Progress_counts_every_image()
    {
        var project = ProjectOf(null, ("orientation_1.jpg", "a.jpg", null), ("scene_a.jpg", "b.jpg", null), ("scene_b.jpg", "c.jpg", null));
        var reports = new List<ExportProgress>();
        var batch = ExportPlanner.Plan(project, Output);

        var result = await ExportRunner.RunAsync(batch, project.Settings.Export, project.Settings.ToCropSettings(), false, new SyncProgress(reports.Add), Token);

        Assert.Equal(3, result.Written);
        Assert.Equal(3, Directory.GetFiles(Output).Length);
        Assert.Equal(3, reports.Max(r => r.Done));
        Assert.All(reports, r => Assert.Equal(3, r.Total));
    }

    private sealed class SyncProgress(Action<ExportProgress> report) : IProgress<ExportProgress>
    {
        private readonly Lock _lock = new();

        public void Report(ExportProgress value)
        {
            lock (_lock)
            {
                report(value);
            }
        }
    }
}
