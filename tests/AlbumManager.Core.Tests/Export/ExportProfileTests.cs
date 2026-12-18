using System.Text.Json;
using AlbumManager.Core.Export;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Export;

public class ExportProfileTests
{
    [Fact]
    public void The_default_is_10x15_sRGB_JPEG_95_full_chroma_with_EXIF()
    {
        var d = ExportProfile.Default;

        Assert.Equal((new AspectRatio(3, 2), 300, OutputFormat.Jpeg, 95, ChromaSubsampling.Full, ColorSpaceMode.Srgb, "#000000", true, false),
            (d.Aspect, d.Dpi, d.Format, d.JpegQuality, d.Chroma, d.ColorSpace, d.PadColor, d.KeepExif, d.StripGps));
        Assert.Equal((1772, 1181), d.MinimumPixels);
        Assert.Equal(ProjectSettings.DefaultMinimumPixels, d.MinimumPixels);
        Assert.Equal(ExportProblemNone, d.Check());
    }

    private const ExportProfileProblem ExportProblemNone = ExportProfileProblem.None;

    [Fact]
    public void The_presets_are_10x15_13x18_and_15x20_at_300_dpi()
    {
        Assert.Equal(["10×15", "13×18", "15×20"], ExportPresets.BuiltIn.Select(p => p.Name));
        Assert.Equal([new AspectRatio(3, 2), new AspectRatio(7, 5), new AspectRatio(4, 3)], ExportPresets.BuiltIn.Select(p => p.Aspect));
        Assert.All(ExportPresets.BuiltIn, p => Assert.Equal((300, ExportProfileProblem.None), (p.Dpi, p.Check())));
        Assert.Equal((2126, 1535), ExportPresets.BuiltIn[1].MinimumPixels);
        Assert.Equal((2362, 1772), ExportPresets.BuiltIn[2].MinimumPixels);
    }

    [Fact]
    public void A_preset_is_found_by_its_settings_whatever_the_name()
    {
        var renamed = ExportPresets.BuiltIn[1] with { Name = "lab", PadColor = "#000000" };

        Assert.Same(ExportPresets.BuiltIn[1], ExportPresets.Matching(renamed));
        Assert.Null(ExportPresets.Matching(renamed with { JpegQuality = 90 }));
        Assert.True(ExportProfile.Default.SameSettings(ExportProfile.Default with { PadColor = "#000000", Name = "x" }));
    }

    [Theory]
    [InlineData(150, 100, ExportProfileProblem.None)]
    [InlineData(100, 150, ExportProfileProblem.PrintSizeInvalid)]
    [InlineData(5, 5, ExportProfileProblem.PrintSizeInvalid)]
    [InlineData(3000, 100, ExportProfileProblem.PrintSizeInvalid)]
    public void Print_sizes_are_checked(double longMm, double shortMm, ExportProfileProblem expected) =>
        Assert.Equal(expected, (ExportProfile.Default with { PrintLongMm = longMm, PrintShortMm = shortMm }).Check());

    [Fact]
    public void Other_values_are_checked()
    {
        var d = ExportProfile.Default;

        Assert.Equal(ExportProfileProblem.NameMissing, (d with { Name = " " }).Check());
        Assert.Equal(ExportProfileProblem.DpiOutOfRange, (d with { Dpi = 50 }).Check());
        Assert.Equal(ExportProfileProblem.DpiOutOfRange, (d with { Dpi = 2400 }).Check());
        Assert.Equal(ExportProfileProblem.QualityOutOfRange, (d with { JpegQuality = 0 }).Check());
        Assert.Equal(ExportProfileProblem.QualityOutOfRange, (d with { JpegQuality = 101 }).Check());
        Assert.Equal(ExportProfileProblem.PadColorInvalid, (d with { PadColor = "white" }).Check());
        Assert.Equal(ExportProfileProblem.None, (d with { PadColor = "#ffFFff" }).Check());
    }

    [Theory]
    [InlineData(150, 100, 3, 2)]
    [InlineData(178, 127, 7, 5)]
    [InlineData(180, 130, 7, 5)]
    [InlineData(152, 102, 3, 2)]
    [InlineData(200, 150, 4, 3)]
    [InlineData(100, 100, 1, 1)]
    [InlineData(297, 210, 7, 5)]
    [InlineData(250, 100, 5, 2)]
    public void The_ratio_of_a_print_size_is_found(double longMm, double shortMm, int l, int s) =>
        Assert.Equal(new AspectRatio(l, s), ExportProfile.RatioOf(longMm, shortMm));

    [Fact]
    public void Colors_are_read_from_hex()
    {
        Assert.Equal(((byte)255, (byte)128, (byte)0), ExportProfile.ParseColor("#FF8000"));
        Assert.Null(ExportProfile.ParseColor("#FF80"));
        Assert.Null(ExportProfile.ParseColor(null));
    }

    [Theory]
    [InlineData(OutputFormat.Jpeg, "a.png", FitMode.Pad, ".jpg")]
    [InlineData(OutputFormat.Jpeg, "a.HEIC", FitMode.Pad, ".jpg")]
    [InlineData(OutputFormat.KeepPng, "shot.PNG", FitMode.Pad, ".png")]
    [InlineData(OutputFormat.KeepPng, "shot.png", FitMode.PadTrim, ".png")]
    [InlineData(OutputFormat.KeepPng, "shot.png", FitMode.Crop, ".jpg")]
    [InlineData(OutputFormat.KeepPng, "a.jpeg", FitMode.Pad, ".jpg")]
    public void The_output_extension_follows_the_format(OutputFormat format, string source, FitMode fit, string extension) =>
        Assert.Equal(extension, (ExportProfile.Default with { Format = format }).OutputExtension(source, fit));

    [Fact]
    public void A_profile_round_trips_in_the_documented_shape()
    {
        var profile = new ExportProfile
        {
            Name = "Lab 13×18", Aspect = new(7, 5), PrintLongMm = 178, PrintShortMm = 127, Dpi = 254,
            Format = OutputFormat.KeepPng, JpegQuality = 90, Chroma = ChromaSubsampling.Half,
            ColorSpace = ColorSpaceMode.KeepEmbedded, PadColor = "#FFFFFF", KeepExif = true, StripGps = true,
        };

        string json = JsonSerializer.Serialize(profile);
        var back = JsonSerializer.Deserialize<ExportProfile>(json);

        Assert.Equal(profile, back);
        Assert.Contains("\"aspect\":[7,5]", json, StringComparison.Ordinal);
        Assert.Contains("\"printSize\":{\"longMm\":178,\"shortMm\":127}", json, StringComparison.Ordinal);
        Assert.Contains("\"chroma\":\"420\"", json, StringComparison.Ordinal);
        Assert.Contains("\"metadata\":{\"keepExif\":true,\"stripGps\":true}", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hand_edited_profile_still_loads_with_safe_values()
    {
        var p = JsonSerializer.Deserialize<ExportProfile>("""
            { "name": "", "aspect": "wide", "printSize": { "longMm": "180", "shortMm": 130 }, "dpi": 5000,
              "format": "tiff", "jpegQuality": 0, "chroma": 7, "padColor": "red", "metadata": { "keepExif": "yes" } }
            """)!;

        Assert.Equal("10×15", p.Name);
        Assert.Equal((180d, 130d), (p.PrintLongMm, p.PrintShortMm));
        Assert.Equal(ExportProfile.RatioOf(180, 130), p.Aspect);
        Assert.Equal((ExportProfile.MaxDpi, 1, OutputFormat.Jpeg, ChromaSubsampling.Full, "#000000", true), (p.Dpi, p.JpegQuality, p.Format, p.Chroma, p.PadColor, p.KeepExif));
        Assert.Equal(ExportProfileProblem.None, p.Check());
    }

    private static ProjectImage Image(string file, CropRect? crop = null, ImageStatus status = ImageStatus.Present) => new()
    {
        File = file,
        Identity = new FileIdentity(1, DateTimeOffset.UnixEpoch),
        Status = status,
        Metadata = new ImageMetadata { Format = "JPEG", StoredWidth = 4000, StoredHeight = 3000, DateTimeOriginal = CaptureDate.FromExif("2025:06:14 18:30:12") },
        Edits = new ImageEdits { Crop = crop },
    };

    [Fact]
    public void A_new_ratio_names_the_manual_crops_it_refits()
    {
        var project = new Project
        {
            SourceFolder = @"C:\photos",
            Images = [Image("b.jpg", new CropRect(0, 0, 3000, 2000)), Image("a.jpg"), Image("c.jpg", new CropRect(100, 0, 3000, 2000)), Image("x.jpg", new CropRect(0, 0, 30, 20), ImageStatus.Unreadable)],
        };

        Assert.Empty(ExportProfileChange.AffectedManualCrops(project, ExportProfile.Default with { Dpi = 600 }));
        Assert.Equal(["b.jpg", "c.jpg"], ExportProfileChange.AffectedManualCrops(project, ExportPresets.BuiltIn[2]));
    }

    [Fact]
    public void Applying_a_profile_replans_and_can_reset_the_manual_crops()
    {
        var project = new Project { SourceFolder = @"C:\photos", Images = [Image("a.jpg", new CropRect(0, 0, 3000, 2000)), Image("b.jpg")] };
        var fifteen = ExportPresets.BuiltIn[2];

        var kept = ExportProfileChange.Apply(project, fifteen, resetManualCrops: false);
        var reset = ExportProfileChange.Apply(project, fifteen, resetManualCrops: true);

        Assert.Equal((new AspectRatio(4, 3), fifteen.MinimumPixels), (kept.Settings.Aspect, kept.Settings.MinimumPixels!.Value));
        Assert.Same(fifteen, kept.Settings.Export);
        Assert.NotNull(kept.Find("a.jpg")!.Edits.Crop);
        Assert.Null(reset.Find("a.jpg")!.Edits.Crop);

        // The automatic crop follows the new ratio; the kept manual one is refitted to it.
        var auto = ImagePlanner.Plan(kept.Find("b.jpg")!, kept.Settings)!.Crop!.Value;
        var manual = ImagePlanner.Plan(kept.Find("a.jpg")!, kept.Settings)!.Crop!.Value;
        Assert.Equal(4 / 3.0, auto.Width / (double)auto.Height, 2);
        Assert.Equal(4 / 3.0, manual.Width / (double)manual.Height, 2);
    }

    [Fact]
    public void Names_follow_the_format_of_the_profile()
    {
        var project = new Project
        {
            SourceFolder = @"C:\photos",
            Images =
            [
                Image("a.jpg"),
                Image("shot.png") with { Metadata = Image("x").Metadata! with { DateTimeOriginal = CaptureDate.FromExif("2025:06:14 18:30:13") }, Edits = new ImageEdits { Fit = FitMode.Pad } },
            ],
        };

        Assert.Equal(["20250614_183012.jpg", "20250614_183013.jpg"], ProjectNaming.Plan(project).Select(r => r.Name.OutputName));
        project = project with { Settings = project.Settings.WithExport(ExportProfile.Default with { Format = OutputFormat.KeepPng }) };
        Assert.Equal(["20250614_183012.jpg", "20250614_183013.png"], ProjectNaming.Plan(project).Select(r => r.Name.OutputName));
    }
}
