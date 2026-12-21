using System.Text.Json;
using System.Text.Json.Serialization;
using AlbumManager.Core.Import;

namespace AlbumManager.Core.Export;

/// <summary>One output the app wrote, as recorded in the folder's manifest after the export.</summary>
/// <param name="Output">The output file name.</param>
/// <param name="Source">The image it was made from, relative to the source folder.</param>
/// <param name="Fingerprint">The inputs it was made from (<see cref="ExportFingerprint"/>).</param>
/// <param name="Width">Its width in pixels.</param>
/// <param name="Height">Its height in pixels.</param>
/// <param name="Size">Its length in bytes when it was written.</param>
/// <param name="ModifiedUtc">Its last write time when it was written, in whole seconds.</param>
public sealed record ManifestEntry(string Output, string Source, string Fingerprint, int Width, int Height, long Size, DateTimeOffset ModifiedUtc)
{
    /// <summary>The written file as size and time, to tell whether it was changed by hand since.</summary>
    public FileIdentity Identity => new(Size, ModifiedUtc);
}

/// <summary>
/// What the app wrote into an output folder (#64): one entry per output, with the fingerprint of
/// its inputs and the file as it was written. The next export into the same folder compares
/// against it, so only new and changed images are written again. Kept as
/// <c>export-manifest.json</c> in the output folder; a missing or unreadable manifest is empty,
/// so every output there counts as unrecorded and is never replaced without a yes.
/// </summary>
public sealed partial record ExportManifest
{
    /// <summary>The manifest's file name, in the output folder.</summary>
    public const string FileName = "export-manifest.json";

    public const int CurrentVersion = 1;

    public ExportManifest(IEnumerable<ManifestEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        // The last entry of a name wins; names compare as Windows does.
        var byName = new Dictionary<string, ManifestEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            byName[entry.Output] = entry;
        }
        Entries = byName.Values.OrderBy(e => e.Output, StringComparer.OrdinalIgnoreCase).ToList();
        _byName = byName;
    }

    private readonly Dictionary<string, ManifestEntry> _byName;

    public static ExportManifest Empty { get; } = new([]);

    /// <summary>The entries, by output name.</summary>
    public IReadOnlyList<ManifestEntry> Entries { get; }

    /// <summary>The entry of an output name, if it was recorded.</summary>
    public ManifestEntry? Find(string output) => _byName.GetValueOrDefault(output);

    /// <summary>This manifest with <paramref name="add"/> recorded (replacing entries of the same name) and <paramref name="remove"/> forgotten.</summary>
    public ExportManifest With(IEnumerable<ManifestEntry> add, IEnumerable<string>? remove = null)
    {
        ArgumentNullException.ThrowIfNull(add);
        var removed = (remove ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new ExportManifest(Entries.Where(e => !removed.Contains(e.Output)).Concat(add));
    }

    /// <summary>The manifest of <paramref name="folder"/>; empty when there is none or it cannot be read.</summary>
    public static ExportManifest Load(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        string path = Path.Combine(folder, FileName);
        try
        {
            if (!File.Exists(path))
            {
                return Empty;
            }
            return FromJson(File.ReadAllText(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Empty;
        }
    }

    /// <summary>Reads the JSON shape; anything that cannot be read gives an empty manifest.</summary>
    public static ExportManifest FromJson(string json)
    {
        try
        {
            var dto = JsonSerializer.Deserialize(json, ManifestJsonContext.Default.ManifestDto);
            if (dto?.Outputs is null || dto.Version > CurrentVersion)
            {
                return Empty;
            }
            return new ExportManifest(dto.Outputs
                .Where(o => !string.IsNullOrWhiteSpace(o.Output) && o.Source is not null && o.Fingerprint is not null)
                .Select(o => new ManifestEntry(o.Output!, o.Source!, o.Fingerprint!, o.Width, o.Height, o.Size, o.ModifiedUtc)));
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    public string ToJson() => JsonSerializer.Serialize(
        new ManifestDto
        {
            Version = CurrentVersion,
            Outputs = Entries.Select(e => new EntryDto
            {
                Output = e.Output,
                Source = e.Source,
                Fingerprint = e.Fingerprint,
                Width = e.Width,
                Height = e.Height,
                Size = e.Size,
                ModifiedUtc = e.ModifiedUtc,
            }).ToList(),
        },
        ManifestJsonContext.Default.ManifestDto);

    /// <summary>Writes the manifest into <paramref name="folder"/> (temporary file, then replace).</summary>
    public void Save(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        string path = Path.Combine(folder, FileName);
        string temp = path + ".tmp";
        File.WriteAllText(temp, ToJson());
        File.Move(temp, path, overwrite: true);
    }

    [JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
    [JsonSerializable(typeof(ManifestDto))]
    internal sealed partial class ManifestJsonContext : JsonSerializerContext;

    internal sealed class ManifestDto
    {
        public int Version { get; set; }

        public List<EntryDto>? Outputs { get; set; }
    }

    internal sealed class EntryDto
    {
        public string? Output { get; set; }

        public string? Source { get; set; }

        public string? Fingerprint { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }

        public long Size { get; set; }

        public DateTimeOffset ModifiedUtc { get; set; }
    }
}
