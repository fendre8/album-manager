using System.Text.Json;
using AlbumManager.Core.Localization;

namespace AlbumManager.Core.Settings;

/// <summary>
/// Loads and saves <see cref="UserSettings"/> as JSON. A missing or unreadable file never
/// stops the app: it falls back to the defaults. Saving writes a temporary file first and
/// then replaces the old one, so a crash cannot leave half a file behind.
/// </summary>
public sealed class UserSettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly Lock _gate = new();

    public string Path { get; } = path;

    public UserSettings Load()
    {
        try
        {
            if (!File.Exists(Path))
            {
                return UserSettings.Default;
            }

            var loaded = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(Path), Options);
            return loaded is null ? UserSettings.Default : Sanitize(loaded);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return UserSettings.Default;
        }
    }

    public void Save(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string? folder = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        string temp = Path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(Sanitize(settings) with { SchemaVersion = UserSettings.CurrentSchemaVersion }, Options));
        File.Move(temp, Path, overwrite: true);
    }

    /// <summary>Loads, changes and saves in one step, so separate parts of the app do not overwrite each other's settings.</summary>
    public UserSettings Update(Func<UserSettings, UserSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_gate)
        {
            var updated = change(Load());
            Save(updated);
            return updated;
        }
    }

    private static UserSettings Sanitize(UserSettings settings) =>
        settings with
        {
            Language = AppLanguages.Normalize(settings.Language),
            RecentProjects = (settings.RecentProjects ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Take(UserSettings.MaxRecentProjects).ToList(),
            Window = settings.Window is { IsUsable: true } window ? window : null,
            // Broken or repeated profiles from a hand edit are left out; the first of a name wins.
            ExportProfiles = (settings.ExportProfiles ?? [])
                .Where(p => p is not null && p.Check() == Export.ExportProfileProblem.None)
                .DistinctBy(p => p.Name.Trim().ToUpperInvariant())
                .ToList(),
        };
}
