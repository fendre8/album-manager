using AlbumManager.Core.Imaging;

namespace AlbumManager.Core.Tests.Imaging;

public class CaptureDateIsoTests
{
    [Theory]
    [InlineData("2025:06:14", null, "2025-06-14")]
    [InlineData("2025:06:14 18:30", null, "2025-06-14T18:30")]
    [InlineData("2025:06:14 18:30", "+02:00", "2025-06-14T18:30+02:00")]
    [InlineData("2025:06:14 18:30:12", null, "2025-06-14T18:30:12")]
    [InlineData("2025:06:14 18:30:12", "-05:30", "2025-06-14T18:30:12-05:30")]
    [InlineData("2025:06:14 18:30:12", "+00:00", "2025-06-14T18:30:12+00:00")]
    public void Iso_form_reads_back_the_same(string exif, string? offset, string iso)
    {
        var date = CaptureDate.FromExif(exif, offset)!;

        Assert.Equal(iso, date.ToIso());
        Assert.Equal(date, CaptureDate.FromIso(iso));
    }
}
