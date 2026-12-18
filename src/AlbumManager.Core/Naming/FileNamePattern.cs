using System.Globalization;
using System.Text.RegularExpressions;
using AlbumManager.Core.Imaging;

namespace AlbumManager.Core.Naming;

/// <summary>
/// A capture date written into a file name (REQ-NAME-02). The regex is matched against the
/// NFC file name and gives the date either through named groups <c>year</c>, <c>month</c>,
/// <c>day</c> and optionally <c>hour</c>, <c>minute</c>, <c>second</c>, or, like the reference
/// <c>plan.py</c>, through two numbered groups <c>YYYYMMDD</c> and <c>hhmmss</c>.
/// </summary>
public sealed class FileNamePattern
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(100);

    private readonly Regex _regex;

    /// <param name="name">Shown as the date source, e.g. "WhatsApp".</param>
    /// <param name="pattern">The regex; invalid ones throw <see cref="ArgumentException"/>.</param>
    public FileNamePattern(string name, string pattern)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Pattern = pattern;
        _regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);
        bool named = _regex.GetGroupNames().Contains("year");
        if (!named && _regex.GetGroupNumbers().Length < 3)
        {
            throw new ArgumentException("The pattern needs named groups year/month/day[/hour/minute/second] or two groups YYYYMMDD and hhmmss.", nameof(pattern));
        }
    }

    public string Name { get; }

    public string Pattern { get; }

    /// <summary>The date in <paramref name="fileName"/>, or null if it does not match or is no valid date.</summary>
    public CaptureDate? Match(string fileName)
    {
        Match m;
        try
        {
            m = _regex.Match(fileName.Normalize(System.Text.NormalizationForm.FormC));
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
        if (!m.Success)
        {
            return null;
        }

        int? Group(string name) => m.Groups[name] is { Success: true } g && int.TryParse(g.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : null;

        int? year, month, day, hour, minute, second;
        if (m.Groups["year"].Success)
        {
            (year, month, day) = (Group("year"), Group("month"), Group("day"));
            (hour, minute, second) = (Group("hour"), Group("minute"), Group("second"));
        }
        else
        {
            string ymd = m.Groups[1].Value, hms = m.Groups[2].Success ? m.Groups[2].Value : "";
            if (ymd.Length != 8 || (hms.Length != 0 && hms.Length != 6))
            {
                return null;
            }
            (year, month, day) = (Int(ymd[..4]), Int(ymd[4..6]), Int(ymd[6..]));
            (hour, minute, second) = hms.Length == 6 ? ((int?)Int(hms[..2]), (int?)Int(hms[2..4]), (int?)Int(hms[4..])) : (null, null, null);
        }

        if (year is not { } y || month is not { } mo || day is not { } d || y is < 1900 or > 2200
            || mo is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo))
        {
            return null;
        }
        if (hour is { } h && (h > 23 || minute is > 59 || second is > 59))
        {
            return null;
        }

        var precision = hour is null ? DatePrecision.Day : second is null ? DatePrecision.Minute : DatePrecision.Second;
        return new CaptureDate(new DateTime(y, mo, d, hour ?? 0, minute ?? 0, second ?? 0, DateTimeKind.Unspecified), null, precision);

        static int Int(string s) => int.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    public override string ToString() => $"{Name}: {Pattern}";

    /// <summary>
    /// Built-in patterns for phone, messenger and screenshot names, most specific first. Names
    /// that carry no date (Messenger's <c>received_…</c>, Facebook's <c>FB_IMG_…</c>, whose
    /// number is a UTC timestamp without a time zone) are left to the metadata.
    /// </summary>
    public static IReadOnlyList<FileNamePattern> BuiltIn { get; } =
    [
        // Screenshot_20250614-183012.png, Screenshot_20250614_183012_Messenger.jpg (Android)
        new("Screenshot", @"^screenshot[_ -](?<year>\d{4})(?<month>\d\d)(?<day>\d\d)[-_](?<hour>\d\d)(?<minute>\d\d)(?<second>\d\d)"),
        // Screenshot_2025-06-14-18-30-12-123_com.app.jpg (Android, newer)
        new("Screenshot", @"^screenshot[_ -](?<year>\d{4})-(?<month>\d\d)-(?<day>\d\d)-(?<hour>\d\d)-(?<minute>\d\d)-(?<second>\d\d)"),
        // Screenshot 2025-06-14 at 18.30.12.png, Screen Shot … (macOS); Képernyőkép 2025-06-14 183012.png (Windows)
        new("Screenshot", @"^(screen ?shot|képernyőkép|képernyőfelvétel|bildschirmfoto)[ _-](?<year>\d{4})-(?<month>\d\d)-(?<day>\d\d)(?:(?: at | um |[ _-])(?<hour>\d\d)[.\-]?(?<minute>\d\d)[.\-]?(?<second>\d\d))?"),
        // IMG-20250614-WA0012.jpg (WhatsApp: day only)
        new("WhatsApp", @"^(?:IMG|VID)-(?<year>\d{4})(?<month>\d\d)(?<day>\d\d)-WA\d+"),
        // photo_2025-06-14_18-30-12.jpg (Telegram)
        new("Telegram", @"^photo_(?<year>\d{4})-(?<month>\d\d)-(?<day>\d\d)_(?<hour>\d\d)-(?<minute>\d\d)-(?<second>\d\d)"),
        // viber_image_2025-06-14_18-30-12.jpg
        new("Viber", @"^viber_image_(?<year>\d{4})-(?<month>\d\d)-(?<day>\d\d)_(?<hour>\d\d)-(?<minute>\d\d)-(?<second>\d\d)"),
        // signal-2025-06-14-183012.jpg
        new("Signal", @"^signal-(?<year>\d{4})-(?<month>\d\d)-(?<day>\d\d)-(?<hour>\d\d)(?<minute>\d\d)(?<second>\d\d)"),
        // IMG_20250614_183012.jpg, PXL_20250614_183012345.jpg, 20250614_183012.jpg (Android cameras, Samsung)
        new("Phone camera", @"^(?:IMG|VID|PXL|MVIMG|PANO|BURST\d*)?_?(?<year>\d{4})(?<month>\d\d)(?<day>\d\d)_(?<hour>\d\d)(?<minute>\d\d)(?<second>\d\d)"),
        // 2025-06-14 18.30.12.jpg (Dropbox, OneDrive camera upload)
        new("Camera upload", @"^(?<year>\d{4})-(?<month>\d\d)-(?<day>\d\d) (?<hour>\d\d)\.(?<minute>\d\d)\.(?<second>\d\d)"),
    ];
}
