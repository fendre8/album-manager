using System.Globalization;
using System.Text.RegularExpressions;

namespace AlbumManager.Core.Naming;

/// <summary>
/// The text form of a camera clock correction (REQ-NAME-03): <c>+01:00</c>, <c>-0:30</c>,
/// <c>+2.03:15:00</c> (days for a camera set to the wrong day). The sign is optional
/// (plus), seconds are optional, and an empty text or <c>0</c> means no correction.
/// </summary>
public static partial class ClockOffsetText
{
    /// <summary>The largest correction accepted: a camera a year off is a typo, not a clock.</summary>
    public static readonly TimeSpan Max = TimeSpan.FromDays(366);

    [GeneratedRegex(@"^(?<sign>[+\-−])?\s*(?:(?<days>\d{1,3})[.\s])?(?<hours>\d{1,2}):(?<minutes>\d{2})(?::(?<seconds>\d{2}))?$")]
    private static partial Regex Format();

    public static bool TryParse(string? text, out TimeSpan offset)
    {
        offset = TimeSpan.Zero;
        string t = text?.Trim() ?? "";
        if (t.Length == 0 || t == "0")
        {
            return true;
        }

        var m = Format().Match(t);
        if (!m.Success)
        {
            return false;
        }
        int days = m.Groups["days"].Success ? int.Parse(m.Groups["days"].Value, CultureInfo.InvariantCulture) : 0;
        int hours = int.Parse(m.Groups["hours"].Value, CultureInfo.InvariantCulture);
        int minutes = int.Parse(m.Groups["minutes"].Value, CultureInfo.InvariantCulture);
        int seconds = m.Groups["seconds"].Success ? int.Parse(m.Groups["seconds"].Value, CultureInfo.InvariantCulture) : 0;
        if (hours > 23 || minutes > 59 || seconds > 59)
        {
            return false;
        }

        var value = new TimeSpan(days, hours, minutes, seconds);
        if (value > Max)
        {
            return false;
        }
        offset = m.Groups["sign"].Value is "-" or "−" ? -value : value;
        return true;
    }

    /// <summary><c>+01:00:00</c>, <c>-00:30:00</c>, <c>+2.03:15:00</c>; zero is an empty string.</summary>
    public static string Format(TimeSpan offset)
    {
        if (offset == TimeSpan.Zero)
        {
            return "";
        }
        var d = offset.Duration();
        string text = d.Days > 0
            ? d.ToString(@"d\.hh\:mm\:ss", CultureInfo.InvariantCulture)
            : d.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        return (offset < TimeSpan.Zero ? "-" : "+") + text;
    }
}
