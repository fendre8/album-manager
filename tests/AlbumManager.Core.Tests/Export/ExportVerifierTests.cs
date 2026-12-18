using AlbumManager.Core.Export;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Export;

public class ExportVerifierTests
{
    private static readonly CropSettings Settings = CropSettings.Default;

    private static ExportJob CropJob(int w = 4000, int h = 3000, CropRect? crop = null) =>
        new("a.jpg", @"C:\p\a.jpg", "x.jpg", 0,
            new ImagePlan("a.jpg", w, h, FitMode.Crop, crop ?? new CropRect(0, 166, 4000, 2667), null, CropFlags.None, Array.Empty<FaceBox>(), true), false);

    private static ExportJob PadJob(FitMode fit = FitMode.Pad) =>
        new("s.png", @"C:\p\s.png", "s.jpg", 0,
            new ImagePlan("s.png", 1000, 1000, fit, null, new PadPlan(1500, 1000, 250, 0, new CropRect(0, 0, 1500, 1000)), CropFlags.None, Array.Empty<FaceBox>(), true), false);

    private static ExportOutcome Written(int w, int h, string file = "a.jpg") => new(file, "x", w, h, ExportItemStatus.Written);

    [Theory]
    [InlineData(1500, 1000, true)]
    [InlineData(1000, 1500, true)]
    [InlineData(1600, 1067, true)]    // the planner rounds 1066.7 up: within one pixel
    [InlineData(1599, 1066, true)]
    [InlineData(1600, 1070, false)]
    [InlineData(1600, 1200, false)]
    public void The_ratio_allows_one_pixel_of_rounding(int w, int h, bool ok) =>
        Assert.Equal(ok, ExportVerifier.HasRatio(w, h, new AspectRatio(3, 2)));

    [Fact]
    public void Ratios_are_reduced_first() =>
        Assert.True(ExportVerifier.HasRatio(2000, 1000, new AspectRatio(4, 2)));

    [Fact]
    public void A_good_output_has_no_findings() =>
        Assert.Empty(ExportVerifier.Check(CropJob(), Written(4000, 2667), new OutputFacts(4000, 2667, 1), Settings));

    [Fact]
    public void Every_problem_is_found()
    {
        var job = CropJob();

        Assert.Equal([VerifyProblem.Missing], ExportVerifier.Check(job, Written(4000, 2667), null, Settings).Select(f => f.Problem));
        Assert.Equal([VerifyProblem.NoOutput], ExportVerifier.Check(job, new ExportOutcome("a.jpg", null, 0, 0, ExportItemStatus.Failed, "boom"), null, Settings).Select(f => f.Problem));
        Assert.Equal([VerifyProblem.NotUpright], ExportVerifier.Check(job, null, new OutputFacts(4000, 2667, 6), Settings).Select(f => f.Problem));
        Assert.Equal([VerifyProblem.WrongOrientation, VerifyProblem.WrongSize], ExportVerifier.Check(job, null, new OutputFacts(2667, 4000, 1), Settings).Select(f => f.Problem));
        Assert.Equal([VerifyProblem.SmallerThanPlanned], ExportVerifier.Check(job, null, new OutputFacts(3000, 2000, 0), Settings).Select(f => f.Problem));
        Assert.Equal([VerifyProblem.WrongRatio, VerifyProblem.SmallerThanPlanned], ExportVerifier.Check(job, null, new OutputFacts(4000, 2000, 0), Settings).Select(f => f.Problem));
    }

    [Fact]
    public void Pads_are_checked_against_the_canvas_and_trims_against_what_was_written()
    {
        Assert.Equal((1500, 1000), ExportVerifier.ExpectedSize(PadJob(), null));
        Assert.Null(ExportVerifier.ExpectedSize(PadJob(FitMode.PadTrim), null));
        Assert.Equal((1200, 800), ExportVerifier.ExpectedSize(PadJob(FitMode.PadTrim), Written(1200, 800, "s.png")));
        Assert.Empty(ExportVerifier.Check(PadJob(FitMode.PadTrim), null, new OutputFacts(1200, 800, 0), Settings));
    }

    [Fact]
    public void A_whole_export_lists_missing_outputs_unusable_names_and_other_files()
    {
        var good = CropJob() with { File = "a.jpg", OutputName = "a_out.jpg" };
        var gone = CropJob() with { File = "b.jpg", OutputName = "b_out.jpg" };
        var broken = CropJob() with { File = "c.jpg", OutputName = "c_out.jpg" };
        var batch = new ExportBatch(@"D:\out", [good, gone, broken],
            [new ExportSkip("d.jpg", ExportSkipReason.InvalidName), new ExportSkip("e.jpg", ExportSkipReason.Undated)], ExportFolderProblem.None);
        OutputFacts? Read(string path) => Path.GetFileName(path) switch
        {
            "a_out.jpg" => new OutputFacts(4000, 2667, 1),
            "c_out.jpg" => throw new InvalidDataException("not an image"),
            _ => null,
        };

        var result = ExportVerifier.Verify(batch, null, Settings, Read, ["a_out.jpg", "c_out.jpg", "old.jpg"]);

        Assert.Equal(1, result.Checked);
        Assert.Equal(
            [("b.jpg", VerifyProblem.Missing), ("c.jpg", VerifyProblem.Unreadable), ("d.jpg", VerifyProblem.NoOutput)],
            result.Findings.Select(f => (f.File, f.Problem)));
        Assert.Equal(["old.jpg"], result.OtherFiles);
        Assert.False(result.IsClean);
    }
}
