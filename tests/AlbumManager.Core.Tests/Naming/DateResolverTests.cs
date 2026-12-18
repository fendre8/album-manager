using AlbumManager.Core.Imaging;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Tests.Naming;

public class DateResolverTests
{
    private static readonly CaptureDate Original = CaptureDate.FromExif("2025:06:14 18:30:12", "+02:00")!;
    private static readonly CaptureDate Digitized = CaptureDate.FromExif("2025:06:14 18:30:13")!;
    private static readonly CaptureDate Xmp = CaptureDate.FromIso("2024-12-24T17:45:00+01:00")!;
    private static readonly CaptureDate Edited = CaptureDate.FromExif("2026:01:05 10:00:00")!;

    private static ImageMetadata Meta(CaptureDate? original = null, CaptureDate? digitized = null, CaptureDate? xmp = null, CaptureDate? dateTime = null, string? make = null, string? model = null) =>
        new() { Format = "JPEG", StoredWidth = 1, StoredHeight = 1, DateTimeOriginal = original, DateTimeDigitized = digitized, XmpDateCreated = xmp, DateTime = dateTime, Make = make, Model = model };

    [Fact]
    public void Manual_wins_over_everything()
    {
        var manual = CaptureDate.FromExif("2020:01:01")!;

        var resolved = DateResolver.Resolve("IMG_20250614_183012.jpg", Meta(Original, Digitized, Xmp), manual);

        Assert.Equal((manual, DateSource.Manual), (resolved.Date, resolved.Source));
    }

    [Fact]
    public void File_name_wins_over_exif()
    {
        var resolved = DateResolver.Resolve("Screenshot_20250101-120000.png", Meta(Original));

        Assert.Equal(("2025-01-01 12:00:00", DateSource.FileName, "Screenshot"), (resolved.Date?.ToString(), resolved.Source, resolved.Detail));
    }

    [Fact]
    public void Exif_original_then_digitized_then_xmp()
    {
        Assert.Equal(DateSource.ExifOriginal, DateResolver.Resolve("a.jpg", Meta(Original, Digitized, Xmp)).Source);
        Assert.Equal(DateSource.ExifDigitized, DateResolver.Resolve("a.jpg", Meta(null, Digitized, Xmp)).Source);
        Assert.Equal(DateSource.Xmp, DateResolver.Resolve("a.jpg", Meta(null, null, Xmp)).Source);
    }

    [Fact]
    public void Exif_datetime_alone_is_not_a_capture_date()
    {
        var modified = new DateTime(2026, 1, 5, 10, 0, 0);

        var resolved = DateResolver.Resolve("a.jpg", Meta(dateTime: Edited), fileModified: modified);

        Assert.False(resolved.HasDate);
        Assert.Equal(DateSource.None, resolved.Source);
        Assert.Equal(modified, resolved.Suggestion);
    }

    [Fact]
    public void Camera_clock_offset_applies_to_automatic_dates_only()
    {
        var settings = new NamingSettings { ClockOffsets = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase) { ["Canon EOS 600D"] = TimeSpan.FromHours(-1) } };
        var meta = Meta(Original, make: "Canon", model: "Canon EOS 600D");

        var automatic = DateResolver.Resolve("IMG_0001.JPG", meta, settings: settings);
        var manual = DateResolver.Resolve("IMG_0001.JPG", meta, Original, settings: settings);
        var other = DateResolver.Resolve("IMG_0001.JPG", Meta(Original, make: "Apple", model: "iPhone 13"), settings: settings);

        Assert.Equal(("2025-06-14 17:30:12+02:00", TimeSpan.FromHours(-1)), (automatic.Date?.ToString(), automatic.ClockOffset));
        Assert.Equal(Original, manual.Date);
        Assert.Equal(Original, other.Date);
    }

    [Theory]
    [InlineData("Apple", "iPhone 13", "Apple iPhone 13")]
    [InlineData("Canon", "Canon EOS 600D", "Canon EOS 600D")]
    [InlineData(" NIKON CORPORATION ", " NIKON D750 ", "NIKON CORPORATION NIKON D750")]
    [InlineData(null, "SM-S911B", "SM-S911B")]
    [InlineData("Apple", null, "Apple")]
    [InlineData(null, null, null)]
    public void Camera_keys(string? make, string? model, string? key) =>
        Assert.Equal(key, DateResolver.CameraKey(make, model));
}
