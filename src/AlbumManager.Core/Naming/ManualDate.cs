using System.Globalization;
using AlbumManager.Core.Imaging;

namespace AlbumManager.Core.Naming;

/// <summary>
/// A capture date the user types (REQ-NAME-04): a day, and optionally a time. A day alone
/// gives <see cref="DatePrecision.Day"/>, so the name ends in <c>_000000</c>.
/// </summary>
public static class ManualDate
{
    private static readonly string[] TimeFormats = ["H:mm:ss", "H:mm", "H.mm.ss", "H.mm", "HHmmss", "HHmm"];

    /// <summary>The date of <paramref name="day"/> at <paramref name="time"/> (empty: the day only); false if the time cannot be read.</summary>
    public static bool TryCreate(DateOnly day, string? time, out CaptureDate? date)
    {
        date = null;
        string t = time?.Trim() ?? "";
        if (t.Length == 0)
        {
            date = new CaptureDate(day.ToDateTime(TimeOnly.MinValue), null, DatePrecision.Day);
            return true;
        }

        foreach (string format in TimeFormats)
        {
            if (TimeOnly.TryParseExact(t, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                var precision = format.Contains("ss", StringComparison.Ordinal) ? DatePrecision.Second : DatePrecision.Minute;
                date = new CaptureDate(day.ToDateTime(parsed), null, precision);
                return true;
            }
        }
        return false;
    }

    /// <summary>The time part as <see cref="TryCreate"/> reads it back: empty for a day, else <c>HH:mm</c> or <c>HH:mm:ss</c>.</summary>
    public static string TimeText(CaptureDate date)
    {
        ArgumentNullException.ThrowIfNull(date);
        return date.Precision switch
        {
            DatePrecision.Day => "",
            DatePrecision.Minute => date.Local.ToString("HH:mm", CultureInfo.InvariantCulture),
            _ => date.Local.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// A suggestion from the file's modification time, to the second; offered for undated
    /// images, never used without the user choosing it.
    /// </summary>
    public static CaptureDate FromSuggestion(DateTime local) =>
        new(DateTime.SpecifyKind(local.AddTicks(-(local.Ticks % TimeSpan.TicksPerSecond)), DateTimeKind.Unspecified), null, DatePrecision.Second);
}
