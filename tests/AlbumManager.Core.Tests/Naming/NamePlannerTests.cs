using AlbumManager.Core.Imaging;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Tests.Naming;

public class NamePlannerTests
{
    private static ResolvedDate D(string exif) => new(CaptureDate.FromExif(exif), DateSource.ExifOriginal);

    private static readonly ResolvedDate None = new(null, DateSource.None);

    private static NameRequest R(string name, ResolvedDate date, string ext = ".jpg", string? manual = null) => new(name, name, ext, date, manual);

    private static string?[] Names(IReadOnlyList<NameResult> results) => results.Select(r => r.OutputName).ToArray();

    [Fact]
    public void Dated_images_get_the_capture_second()
    {
        var results = NamePlanner.Plan([R("IMG_1.HEIC", D("2025:06:14 18:30:12"))]);

        Assert.Equal(["20250614_183012.jpg"], Names(results));
        Assert.Equal(NameKind.Dated, results[0].Kind);
    }

    [Fact]
    public void Date_only_gives_zero_time() =>
        Assert.Equal(["20250614_000000.jpg"], Names(NamePlanner.Plan([R("a.jpg", D("2025:06:14"))])));

    [Fact]
    public void Same_second_gets_suffixes_by_source_name()
    {
        var results = NamePlanner.Plan([R("IMG_3.jpg", D("2025:06:14 18:30:12")), R("IMG_1.jpg", D("2025:06:14 18:30:12")), R("IMG_2.jpg", D("2025:06:14 18:30:12"))]);

        Assert.Equal(["20250614_183012_3.jpg", "20250614_183012.jpg", "20250614_183012_2.jpg"], Names(results));
    }

    [Fact]
    public void A_source_already_named_like_the_base_keeps_the_plain_name()
    {
        var results = NamePlanner.Plan([R("IMG_1.jpg", D("2025:06:14 18:30:12")), R("20250614_183012.jpg", D("2025:06:14 18:30:12"))]);

        Assert.Equal(["20250614_183012_2.jpg", "20250614_183012.jpg"], Names(results));
    }

    [Fact]
    public void Uniqueness_ignores_case_and_covers_other_extensions_not()
    {
        // .jpg and .png outputs of the same second do not clash; JPG vs jpg would.
        var results = NamePlanner.Plan([R("a.jpg", D("2025:06:14 18:30:12")), R("b.png", D("2025:06:14 18:30:12"), ".png"), R("c.JPG", D("2025:06:14 18:30:12"), ".JPG")]);

        Assert.Equal(["20250614_183012.jpg", "20250614_183012_2.png", "20250614_183012_3.JPG"], Names(results));
    }

    [Fact]
    public void Undated_images_keep_their_name_or_are_excluded()
    {
        NameRequest[] requests = [R("received_1.jpg", None), R("IMG_9.HEIC", None)];

        Assert.Equal(["received_1.jpg", "IMG_9.jpg"], Names(NamePlanner.Plan(requests)));
        Assert.All(NamePlanner.Plan(requests, UndatedPolicy.Exclude), r => Assert.Equal((null, NameKind.Excluded), (r.OutputName, r.Kind)));
    }

    [Fact]
    public void Generated_names_skip_names_already_taken()
    {
        // An undated file literally called like the base, and a manual name: both reserved first.
        var results = NamePlanner.Plan(
        [
            R("IMG_1.jpg", D("2025:06:14 18:30:12")),
            R("20250614_183012.jpg", None),
            R("IMG_2.jpg", D("2025:06:14 18:30:12")),
            R("x.jpg", D("2024:01:01 00:00:00"), manual: "20250614_183012_2"),
        ]);

        Assert.Equal(["20250614_183012_3.jpg", "20250614_183012.jpg", "20250614_183012_4.jpg", "20250614_183012_2.jpg"], Names(results));
        Assert.Equal(NameKind.Manual, results[3].Kind);
    }

    [Fact]
    public void Undated_names_that_clash_get_a_suffix()
    {
        var results = NamePlanner.Plan([R("photo.HEIC", None), R("photo.jpg", None)]);

        Assert.Equal(["photo.jpg", "photo_2.jpg"], Names(results));
    }

    [Theory]
    [InlineData("", FileNameProblem.Empty)]
    [InlineData(".jpg", FileNameProblem.Empty)]
    [InlineData("a:b", FileNameProblem.InvalidCharacter)]
    [InlineData("what?", FileNameProblem.InvalidCharacter)]
    [InlineData("NUL", FileNameProblem.ReservedName)]
    [InlineData("com1", FileNameProblem.ReservedName)]
    [InlineData("summer ", FileNameProblem.None)]          // trimmed, then ".jpg" added
    public void Manual_names_are_validated(string manual, FileNameProblem problem)
    {
        var result = NamePlanner.Plan([R("a.jpg", D("2025:06:14 18:30:12"), manual: manual)])[0];

        Assert.Equal(problem, result.Problem);
        Assert.Equal(problem == FileNameProblem.None, result.IsValid);
    }

    [Fact]
    public void Duplicate_manual_names_are_reported_not_renamed()
    {
        var results = NamePlanner.Plan([R("a.jpg", None, manual: "Summer.jpg"), R("b.jpg", None, manual: "summer")]);

        Assert.True(results[0].IsValid);
        Assert.Equal(("summer.jpg", "a.jpg"), (results[1].OutputName, results[1].ConflictsWith));
        Assert.False(results[1].IsValid);
    }

    [Fact]
    public void Random_exports_never_produce_duplicate_names()
    {
        var rnd = new Random(11);
        for (int run = 0; run < 300; run++)
        {
            var requests = Enumerable.Range(0, rnd.Next(1, 40)).Select(i =>
            {
                var date = rnd.Next(4) == 0 ? None : D($"2025:06:14 18:30:{rnd.Next(0, 3):00}");
                string name = rnd.Next(5) == 0 ? $"20250614_1830{rnd.Next(0, 3):00}{(rnd.Next(2) == 0 ? "" : "_2")}.jpg" : $"IMG_{i}.{(rnd.Next(2) == 0 ? "jpg" : "HEIC")}";
                return new NameRequest($"{i}", name, rnd.Next(3) == 0 ? ".png" : ".jpg", date, rnd.Next(10) == 0 ? $"m{rnd.Next(3)}" : null);
            }).ToList();

            var names = NamePlanner.Plan(requests).Where(r => r.IsValid && r.OutputName is not null).Select(r => r.OutputName!).ToList();

            Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }
}
