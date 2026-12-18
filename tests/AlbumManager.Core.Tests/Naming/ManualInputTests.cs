using AlbumManager.Core.Imaging;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Tests.Naming;

public class ManualInputTests
{
    [Theory]
    [InlineData("", 0)]
    [InlineData("0", 0)]
    [InlineData("+01:00", 3600)]
    [InlineData("1:00", 3600)]
    [InlineData("-0:30", -1800)]
    [InlineData("−0:30", -1800)]
    [InlineData("+01:02:03", 3723)]
    [InlineData("-2.03:15:00", -((2 * 24 + 3) * 3600 + 15 * 60))]
    [InlineData(" +2 03:15 ", (2 * 24 + 3) * 3600 + 15 * 60)]
    public void Clock_offsets_are_read(string text, int seconds)
    {
        Assert.True(ClockOffsetText.TryParse(text, out var offset));
        Assert.Equal(TimeSpan.FromSeconds(seconds), offset);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("soon")]
    [InlineData("24:00")]
    [InlineData("1:60")]
    [InlineData("1:00:60")]
    [InlineData("1:5")]
    [InlineData("400.00:00")]
    public void Bad_clock_offsets_are_rejected(string text) =>
        Assert.False(ClockOffsetText.TryParse(text, out _));

    [Theory]
    [InlineData(0, "")]
    [InlineData(3600, "+01:00:00")]
    [InlineData(-1800, "-00:30:00")]
    [InlineData(-((2 * 24 + 3) * 3600 + 15 * 60), "-2.03:15:00")]
    public void Clock_offsets_are_formatted_and_read_back(int seconds, string text)
    {
        Assert.Equal(text, ClockOffsetText.Format(TimeSpan.FromSeconds(seconds)));
        Assert.True(ClockOffsetText.TryParse(text, out var back));
        Assert.Equal(TimeSpan.FromSeconds(seconds), back);
    }

    [Theory]
    [InlineData("", "2025-06-14", DatePrecision.Day)]
    [InlineData("  ", "2025-06-14", DatePrecision.Day)]
    [InlineData("18:30", "2025-06-14 18:30", DatePrecision.Minute)]
    [InlineData("9:05", "2025-06-14 09:05", DatePrecision.Minute)]
    [InlineData("18:30:12", "2025-06-14 18:30:12", DatePrecision.Second)]
    [InlineData("18.30", "2025-06-14 18:30", DatePrecision.Minute)]
    [InlineData("183012", "2025-06-14 18:30:12", DatePrecision.Second)]
    public void A_manual_date_is_a_day_with_an_optional_time(string time, string expected, DatePrecision precision)
    {
        Assert.True(ManualDate.TryCreate(new DateOnly(2025, 6, 14), time, out var date));
        Assert.Equal(expected, date!.ToString());
        Assert.Equal(precision, date.Precision);
        Assert.Equal(time.Trim().Length == 0 ? "" : date.Local.ToString(precision == DatePrecision.Second ? "HH:mm:ss" : "HH:mm"), ManualDate.TimeText(date));
    }

    [Theory]
    [InlineData("25:00")]
    [InlineData("noon")]
    [InlineData("18:3")]
    public void A_bad_time_is_rejected(string time)
    {
        Assert.False(ManualDate.TryCreate(new DateOnly(2025, 6, 14), time, out var date));
        Assert.Null(date);
    }

    [Fact]
    public void A_day_only_date_names_the_file_at_midnight()
    {
        ManualDate.TryCreate(new DateOnly(2025, 6, 14), null, out var date);

        Assert.Equal("20250614_000000", NamePlanner.BaseName(date!));
    }

    [Fact]
    public void A_suggestion_is_cut_to_the_second()
    {
        var date = ManualDate.FromSuggestion(new DateTime(2025, 6, 14, 18, 30, 12, 750, DateTimeKind.Local));

        Assert.Equal("2025-06-14 18:30:12", date.ToString());
        Assert.Equal(DateTimeKind.Unspecified, date.Local.Kind);
    }
}
