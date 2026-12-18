using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AlbumManager.Core.Model;

namespace AlbumManager.Core.Export;

/// <summary>
/// Reads and writes an <see cref="ExportProfile"/> in the documented shape:
/// <code>
/// { "name": "10×15", "aspect": [3, 2], "printSize": { "longMm": 150, "shortMm": 100 }, "dpi": 300,
///   "format": "jpeg", "jpegQuality": 95, "chroma": "444", "colorSpace": "srgb",
///   "padColor": "#000000", "metadata": { "keepExif": true, "stripGps": false } }
/// </code>
/// Hand edits are tolerated: a missing or unreadable value takes the default, and numbers are
/// kept in range, so a profile always loads (works trimmed: no reflection).
/// </summary>
public sealed class ExportProfileConverter : JsonConverter<ExportProfile>
{
    public override ExportProfile? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (JsonNode.Parse(ref reader) is not JsonObject o)
        {
            return null;
        }
        var d = ExportProfile.Default;
        double longMm = Number(o["printSize"]?["longMm"]) ?? d.PrintLongMm;
        double shortMm = Number(o["printSize"]?["shortMm"]) ?? d.PrintShortMm;
        longMm = Math.Clamp(longMm, ExportProfile.MinSideMm, ExportProfile.MaxSideMm);
        shortMm = Math.Clamp(shortMm, ExportProfile.MinSideMm, longMm);

        var aspect = o["aspect"] is JsonArray { Count: 2 } a && Int(a[0]) is int l && Int(a[1]) is int s && l >= s && s > 0
            ? new AspectRatio(l, s)
            : ExportProfile.RatioOf(longMm, shortMm);

        string? name = Text(o["name"]);
        string? pad = Text(o["padColor"]);
        return new ExportProfile
        {
            Name = string.IsNullOrWhiteSpace(name) ? d.Name : name.Trim(),
            Aspect = aspect,
            PrintLongMm = longMm,
            PrintShortMm = shortMm,
            Dpi = Math.Clamp(Int(o["dpi"]) ?? d.Dpi, ExportProfile.MinDpi, ExportProfile.MaxDpi),
            Format = Text(o["format"]) is "keepPng" ? OutputFormat.KeepPng : OutputFormat.Jpeg,
            JpegQuality = Math.Clamp(Int(o["jpegQuality"]) ?? d.JpegQuality, 1, 100),
            Chroma = Text(o["chroma"]) is "420" ? ChromaSubsampling.Half : ChromaSubsampling.Full,
            ColorSpace = Text(o["colorSpace"]) is "keepEmbedded" ? ColorSpaceMode.KeepEmbedded : ColorSpaceMode.Srgb,
            PadColor = ExportProfile.ParseColor(pad) is not null ? pad!.Trim().ToUpperInvariant() : d.PadColor,
            KeepExif = Bool(o["metadata"]?["keepExif"]) ?? d.KeepExif,
            StripGps = Bool(o["metadata"]?["stripGps"]) ?? d.StripGps,
        };
    }

    public override void Write(Utf8JsonWriter writer, ExportProfile value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("name", value.Name);
        writer.WriteStartArray("aspect");
        writer.WriteNumberValue(value.Aspect.LongSide);
        writer.WriteNumberValue(value.Aspect.ShortSide);
        writer.WriteEndArray();
        writer.WriteStartObject("printSize");
        writer.WriteNumber("longMm", value.PrintLongMm);
        writer.WriteNumber("shortMm", value.PrintShortMm);
        writer.WriteEndObject();
        writer.WriteNumber("dpi", value.Dpi);
        writer.WriteString("format", value.Format == OutputFormat.KeepPng ? "keepPng" : "jpeg");
        writer.WriteNumber("jpegQuality", value.JpegQuality);
        writer.WriteString("chroma", value.Chroma == ChromaSubsampling.Half ? "420" : "444");
        writer.WriteString("colorSpace", value.ColorSpace == ColorSpaceMode.KeepEmbedded ? "keepEmbedded" : "srgb");
        writer.WriteString("padColor", value.PadColor);
        writer.WriteStartObject("metadata");
        writer.WriteBoolean("keepExif", value.KeepExif);
        writer.WriteBoolean("stripGps", value.StripGps);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    private static double? Number(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue(out double d) && double.IsFinite(d) ? d
        : Text(node) is { } s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double p) ? p : null;

    private static int? Int(JsonNode? node) => Number(node) is { } d && d is >= int.MinValue and <= int.MaxValue ? (int)Math.Round(d) : null;

    private static bool? Bool(JsonNode? node) => node is JsonValue v && v.TryGetValue(out bool b) ? b : null;
}
