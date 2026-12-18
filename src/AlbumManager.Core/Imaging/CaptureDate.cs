using System.Globalization;

namespace AlbumManager.Core.Imaging;

/// <summary>How much of a <see cref="CaptureDate"/> is known.</summary>
public enum DatePrecision
{
    /// <summary>Only the day; the time is 00:00:00.</summary>
    Day,
    Minute,
    Second,
}

/// <summary>
/// A capture date as cameras write it: a local wall-clock time, optionally with the UTC
/// offset it was taken in (EXIF OffsetTime*, XMP time zone).
/// </summary>
/// <param name="Local">Local wall-clock time (<see cref="DateTimeKind.Unspecified"/>).</param>
/// <param name="Offset">UTC offset if known.</param>
/// <param name="Precision">How much of the value is real.</param>
public sealed record CaptureDate(DateTime Local, TimeSpan? Offset, DatePrecision Precision)
{
    private static readonly string[] ExifFormats = ["yyyy:MM:dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss", "yyyy:MM:dd HH:mm", "yyyy:MM:dd"];

    private static readonly string[] IsoFormats =
    [
        "yyyy-MM-ddTHH:mm:ss.FFFFFFFK", "yyyy-MM-ddTHH:mm:ssK", "yyyy-MM-ddTHH:mmK",
        "yyyy-MM-ddTHH:mm:ss.FFFFFFF", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm", "yyyy-MM-dd",
    ];

    /// <summary>
    /// Parses an EXIF date (<c>yyyy:MM:dd HH:mm:ss</c> and common variants) with an optional
    /// EXIF offset (<c>+01:00</c>). Blank, zero or out-of-range values (e.g.
    /// <c>0000:00:00 00:00:00</c>, which some cameras write) give null.
    /// </summary>
    public static CaptureDate? FromExif(string? value, string? offset = null)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string v = value.Trim().TrimEnd('\0');
        foreach (string format in ExifFormats)
        {
            if (DateTime.TryParseExact(v, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) && IsPlausible(local))
            {
                var precision = format.EndsWith("ss", StringComparison.Ordinal) ? DatePrecision.Second
                    : format.EndsWith("mm", StringComparison.Ordinal) ? DatePrecision.Minute : DatePrecision.Day;
                return new CaptureDate(local, ParseOffset(offset), precision);
            }
        }
        return null;
    }

    /// <summary>
    /// Parses an XMP / ISO 8601 date (<c>2025-06-14T18:30:12+02:00</c>, with or without
    /// fractions, seconds, time or zone).
    /// </summary>
    public static CaptureDate? FromIso(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string v = value.Trim();
        foreach (string format in IsoFormats)
        {
            if (format.EndsWith('K'))
            {
                if (DateTimeOffset.TryParseExact(v, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var withZone)
                    && v.Length > 16 && (v.EndsWith('Z') || v[^6] is '+' or '-'))
                {
                    var precision = format.Contains("ss", StringComparison.Ordinal) ? DatePrecision.Second : DatePrecision.Minute;
                    // Fractions of a second are dropped: names and ordering work in whole seconds.
                    var local = DateTime.SpecifyKind(withZone.DateTime.AddTicks(-(withZone.DateTime.Ticks % TimeSpan.TicksPerSecond)), DateTimeKind.Unspecified);
                    return IsPlausible(local) ? new CaptureDate(local, withZone.Offset, precision) : null;
                }
            }
            else if (DateTime.TryParseExact(v, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) && IsPlausible(local))
            {
                var precision = format.Contains("ss", StringComparison.Ordinal) ? DatePrecision.Second
                    : format.Contains("HH", StringComparison.Ordinal) ? DatePrecision.Minute : DatePrecision.Day;
                return new CaptureDate(DateTime.SpecifyKind(local.AddTicks(-(local.Ticks % TimeSpan.TicksPerSecond)), DateTimeKind.Unspecified), null, precision);
            }
        }
        return null;
    }

    /// <summary>Parses an EXIF OffsetTime value such as <c>+01:00</c> or <c>-05:30</c>.</summary>
    public static TimeSpan? ParseOffset(string? offset)
    {
        if (string.IsNullOrWhiteSpace(offset))
        {
            return null;
        }

        string o = offset.Trim().TrimEnd('\0');
        if (o.Length == 6 && o[0] is '+' or '-' && o[3] == ':'
            && int.TryParse(o.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int h)
            && int.TryParse(o.AsSpan(4, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int m)
            && h <= 14 && m < 60)
        {
            var span = new TimeSpan(h, m, 0);
            return o[0] == '-' ? -span : span;
        }
        return null;
    }

    // Rejects the zero dates some cameras write; old years stay possible for scans.
    private static bool IsPlausible(DateTime local) => local.Year is >= 1900 and <= 2200;

    /// <summary>
    /// The ISO 8601 form <see cref="FromIso"/> reads back with the same precision and offset:
    /// <c>2025-06-14</c>, <c>2025-06-14T18:30</c>, <c>2025-06-14T18:30:12+02:00</c>.
    /// </summary>
    public string ToIso() =>
        Local.ToString(Precision switch
        {
            DatePrecision.Day => "yyyy-MM-dd",
            DatePrecision.Minute => "yyyy-MM-ddTHH:mm",
            _ => "yyyy-MM-ddTHH:mm:ss",
        }, CultureInfo.InvariantCulture) + (Offset is { } off && Precision != DatePrecision.Day ? (off < TimeSpan.Zero ? "-" : "+") + off.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : "");

    public override string ToString() =>
        Local.ToString(Precision switch
        {
            DatePrecision.Day => "yyyy-MM-dd",
            DatePrecision.Minute => "yyyy-MM-dd HH:mm",
            _ => "yyyy-MM-dd HH:mm:ss",
        }, CultureInfo.InvariantCulture) + (Offset is { } off ? (off < TimeSpan.Zero ? "-" : "+") + off.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : "");
}
