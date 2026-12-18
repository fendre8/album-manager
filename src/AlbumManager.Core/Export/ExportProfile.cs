using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AlbumManager.Core.Model;

namespace AlbumManager.Core.Export;

/// <summary>The file format of the exported images.</summary>
public enum OutputFormat
{
    /// <summary>Everything as JPEG (ADR-0006).</summary>
    Jpeg,

    /// <summary>JPEG, but PNG sources (screenshots, graphics) that are padded stay PNG.</summary>
    KeepPng,
}

/// <summary>JPEG chroma subsampling.</summary>
public enum ChromaSubsampling
{
    /// <summary>4:4:4, no subsampling (the default: prints show fine colour edges).</summary>
    Full,

    /// <summary>4:2:0, smaller files.</summary>
    Half,
}

/// <summary>What happens to the colour profile of a source.</summary>
public enum ColorSpaceMode
{
    /// <summary>Converted to sRGB, which labs expect (the default).</summary>
    Srgb,

    /// <summary>The embedded profile (e.g. Display P3) is kept.</summary>
    KeepEmbedded,
}

/// <summary>Why a profile cannot be used.</summary>
public enum ExportProfileProblem
{
    None,
    NameMissing,
    PrintSizeInvalid,
    DpiOutOfRange,
    QualityOutOfRange,
    PadColorInvalid,
}

/// <summary>
/// The export settings (REQ-EXP-01, ADR-0006): the print ratio and size, which drive the crop
/// and the low-resolution warning, the output format and colour handling, the padding colour
/// and the metadata. A project holds a copy; users keep their own profiles next to the
/// built-in presets. Saved in the shape documented in ARCHITECTURE.md ("Export profile").
/// </summary>
[JsonConverter(typeof(ExportProfileConverter))]
public sealed partial record ExportProfile
{
    public const int MinDpi = 72;
    public const int MaxDpi = 1200;
    public const double MinSideMm = 10;
    public const double MaxSideMm = 2000;

    public string Name { get; init; } = "10×15";

    /// <summary>The print ratio, long side : short side, applied per image orientation.</summary>
    public AspectRatio Aspect { get; init; } = AspectRatio.Default;

    /// <summary>The long side of the print in millimetres.</summary>
    public double PrintLongMm { get; init; } = 150;

    /// <summary>The short side of the print in millimetres.</summary>
    public double PrintShortMm { get; init; } = 100;

    public int Dpi { get; init; } = 300;

    public OutputFormat Format { get; init; } = OutputFormat.Jpeg;

    /// <summary>JPEG quality, 1–100.</summary>
    public int JpegQuality { get; init; } = 95;

    public ChromaSubsampling Chroma { get; init; } = ChromaSubsampling.Full;

    public ColorSpaceMode ColorSpace { get; init; } = ColorSpaceMode.Srgb;

    /// <summary>The colour of the padding as <c>#RRGGBB</c>.</summary>
    public string PadColor { get; init; } = "#000000";

    /// <summary>EXIF is kept (with the orientation reset to normal); otherwise it is dropped.</summary>
    public bool KeepExif { get; init; } = true;

    /// <summary>The GPS position is removed from the kept EXIF.</summary>
    public bool StripGps { get; init; }

    /// <summary>The default profile: 10×15 cm at 300 DPI, sRGB JPEG quality 95, 4:4:4.</summary>
    public static ExportProfile Default { get; } = new();

    /// <summary>
    /// Pixels the print needs as (long side, short side): the print size at the DPI, e.g.
    /// (1772, 1181) for 150×100 mm at 300 DPI. Drives the low-resolution warning.
    /// </summary>
    public (int LongSide, int ShortSide) MinimumPixels =>
        ((int)Math.Round(PrintLongMm / 25.4 * Dpi), (int)Math.Round(PrintShortMm / 25.4 * Dpi));

    /// <summary>The first thing that makes the profile unusable, or <see cref="ExportProfileProblem.None"/>.</summary>
    public ExportProfileProblem Check()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            return ExportProfileProblem.NameMissing;
        }
        if (!(PrintLongMm is >= MinSideMm and <= MaxSideMm) || !(PrintShortMm is >= MinSideMm and <= MaxSideMm) || PrintShortMm > PrintLongMm)
        {
            return ExportProfileProblem.PrintSizeInvalid;
        }
        if (Dpi is < MinDpi or > MaxDpi)
        {
            return ExportProfileProblem.DpiOutOfRange;
        }
        if (JpegQuality is < 1 or > 100)
        {
            return ExportProfileProblem.QualityOutOfRange;
        }
        return ParseColor(PadColor) is null ? ExportProfileProblem.PadColorInvalid : ExportProfileProblem.None;
    }

    /// <summary>
    /// The output extension of a source: <c>.png</c> for a padded PNG with
    /// <see cref="OutputFormat.KeepPng"/> (ADR-0006), else <c>.jpg</c>.
    /// </summary>
    public string OutputExtension(string sourceFile, FitMode fit) =>
        Format == OutputFormat.KeepPng && fit != FitMode.Crop
        && string.Equals(Path.GetExtension(sourceFile), ".png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";

    /// <summary>Whether two profiles export the same way (the name aside).</summary>
    public bool SameSettings(ExportProfile other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return this with { Name = "", PadColor = PadColor.ToUpperInvariant() } == other with { Name = "", PadColor = other.PadColor.ToUpperInvariant() };
    }

    /// <summary>
    /// The ratio of a print size in small whole numbers, e.g. 150×100 → 3:2, 180×130 → 7:5,
    /// within 2 % (what a lab trims anyway); otherwise the millimetres themselves.
    /// </summary>
    public static AspectRatio RatioOf(double longMm, double shortMm)
    {
        if (!(longMm > 0) || !(shortMm > 0) || shortMm > longMm)
        {
            return AspectRatio.Default;
        }
        double target = longMm / shortMm;
        for (int s = 1; s <= 20; s++)
        {
            int l = (int)Math.Round(target * s);
            if (l >= s && Math.Abs(l / (double)s - target) / target <= 0.02)
            {
                return new AspectRatio(l, s);
            }
        }
        return new AspectRatio((int)Math.Round(longMm), (int)Math.Round(shortMm));
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();

    /// <summary>The red, green and blue of <c>#RRGGBB</c>, or null.</summary>
    public static (byte R, byte G, byte B)? ParseColor(string? text)
    {
        if (text is null || !HexColor().IsMatch(text.Trim()))
        {
            return null;
        }
        int v = int.Parse(text.Trim().AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }
}

/// <summary>The built-in profiles (ADR-0006), all at 300 DPI.</summary>
public static class ExportPresets
{
    public static IReadOnlyList<ExportProfile> BuiltIn { get; } =
    [
        ExportProfile.Default,
        new() { Name = "13×18", Aspect = new(7, 5), PrintLongMm = 180, PrintShortMm = 130 },
        new() { Name = "15×20", Aspect = new(4, 3), PrintLongMm = 200, PrintShortMm = 150 },
    ];

    /// <summary>The built-in preset with these settings, if any.</summary>
    public static ExportProfile? Matching(ExportProfile profile) => BuiltIn.FirstOrDefault(p => p.SameSettings(profile));
}
