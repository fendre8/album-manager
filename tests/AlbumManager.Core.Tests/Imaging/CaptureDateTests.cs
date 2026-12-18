using AlbumManager.Core.Imaging;

namespace AlbumManager.Core.Tests.Imaging;

public class CaptureDateTests
{
    [Theory]
    [InlineData("2025:06:14 18:30:12", null, "2025-06-14 18:30:12")]
    [InlineData("2025:06:14 18:30:12", "+02:00", "2025-06-14 18:30:12+02:00")]
    [InlineData("2025:06:14 18:30:12", "-05:30", "2025-06-14 18:30:12-05:30")]
    [InlineData("2025-06-14 18:30:12", null, "2025-06-14 18:30:12")]
    [InlineData(" 2025:06:14 18:30:12\0", null, "2025-06-14 18:30:12")]
    [InlineData("2025:06:14", null, "2025-06-14")]
    [InlineData("2025:06:14 18:30:12", "garbage", "2025-06-14 18:30:12")]
    public void Exif_dates_are_parsed(string value, string? offset, string expected) =>
        Assert.Equal(expected, CaptureDate.FromExif(value, offset)!.ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    :  :     :  :  ")]
    [InlineData("0000:00:00 00:00:00")]
    [InlineData("2025:13:40 25:00:00")]
    public void Blank_or_invalid_exif_dates_give_null(string? value) =>
        Assert.Null(CaptureDate.FromExif(value));

    [Theory]
    [InlineData("2025-06-14T18:30:12+02:00", "2025-06-14 18:30:12+02:00")]
    [InlineData("2025-06-14T18:30:12.345+02:00", "2025-06-14 18:30:12+02:00")]
    [InlineData("2025-06-14T16:30:12Z", "2025-06-14 16:30:12+00:00")]
    [InlineData("2025-06-14T18:30:12", "2025-06-14 18:30:12")]
    [InlineData("2025-06-14T18:30", "2025-06-14 18:30")]
    [InlineData("2025-06-14", "2025-06-14")]
    public void Iso_dates_are_parsed(string value, string expected) =>
        Assert.Equal(expected, CaptureDate.FromIso(value)!.ToString());

    [Fact]
    public void Precision_is_reported()
    {
        Assert.Equal(DatePrecision.Second, CaptureDate.FromExif("2025:06:14 18:30:12")!.Precision);
        Assert.Equal(DatePrecision.Day, CaptureDate.FromExif("2025:06:14")!.Precision);
        Assert.Equal(DatePrecision.Minute, CaptureDate.FromIso("2025-06-14T18:30")!.Precision);
    }

    [Fact]
    public void Local_time_is_kept_unspecified()
    {
        var date = CaptureDate.FromIso("2025-06-14T18:30:12+02:00")!;

        Assert.Equal(new DateTime(2025, 6, 14, 18, 30, 12), date.Local);
        Assert.Equal(DateTimeKind.Unspecified, date.Local.Kind);
        Assert.Equal(TimeSpan.FromHours(2), date.Offset);
    }
}
