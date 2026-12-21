using AlbumManager.Core.Export;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Export;

public sealed class ExportReportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("report-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static readonly ResolvedDate Exif = new(CaptureDate.FromExif("2025:06:14 18:30:12"), DateSource.ExifOriginal);

    private ExportBatch Batch() => new(_folder,
    [
        new ExportJob("b;c.jpg", "", "20250614_183012.jpg", 0,
            new ImagePlan("b;c.jpg", 4000, 3000, FitMode.Crop, new CropRect(0, 166, 4000, 2667), null, CropFlags.NoFace | CropFlags.Manual, Array.Empty<FaceBox>(), true), false, Exif),
        new ExportJob("s.png", "", "s.jpg", 0,
            new ImagePlan("s.png", 1000, 1000, FitMode.Pad, null, new PadPlan(1500, 1000, 250, 0, new CropRect(0, 0, 1500, 1000)), CropFlags.None, Array.Empty<FaceBox>(), true), false),
    ],
    [new ExportSkip("a.jpg", ExportSkipReason.Undated, new ResolvedDate(null, DateSource.None))], ExportFolderProblem.None);

    [Fact]
    public void Every_included_image_has_a_row_with_its_details()
    {
        var outcomes = new Dictionary<string, ExportOutcome> { ["b;c.jpg"] = new("b;c.jpg", "x", 4000, 2667, ExportItemStatus.Written) };
        var verify = new VerifyResult(1, [new VerifyFinding("s.png", VerifyProblem.Missing, "s.jpg")], []);

        string[] lines = ExportReport.ToCsv(Batch(), outcomes, verify, new KeyLocalizer()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Report_Source;Report_Output;Report_Status;Report_SourceSize;Report_OutputSize;Report_Fit;Report_Area;Report_Dpi;Report_Flags;Report_DateSource;Report_Date;Report_Check", lines[0]);
        Assert.Equal("a.jpg;;Report_Skip_Undated;;;;;;;Report_DateSource_None;;", lines[1]);
        Assert.Equal("\"b;c.jpg\";20250614_183012.jpg;Report_Status_Written;4000×3000;4000×2667;Report_Fit_Crop;0,166 4000×2667;677;Report_Flag_NoFace, Report_Flag_Manual;Report_DateSource_ExifOriginal;2025-06-14 18:30:12;Report_CheckOk", lines[2]);
        Assert.Equal("s.png;s.jpg;Report_Status_NotStarted;1000×1000;;Report_Fit_Pad;1500×1000 @ 250,0;254;;;;Verify_Missing (s.jpg)", lines[3]);
        Assert.Equal(4, lines.Length);
    }

    [Fact]
    public void The_file_is_UTF8_with_BOM_in_the_output_folder()
    {
        string path = ExportReport.Write(Batch(), new Dictionary<string, ExportOutcome>(), null, new KeyLocalizer());

        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal(Path.Combine(_folder, ExportReport.FileName), path);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.False(File.Exists(path + ".tmp"));
    }
}
