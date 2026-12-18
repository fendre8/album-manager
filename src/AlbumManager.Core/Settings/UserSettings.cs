namespace AlbumManager.Core.Settings;

/// <summary>Per-user application settings (not per project).</summary>
public sealed record UserSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>UI language override as a shipped BCP-47 tag; null follows the Windows display language.</summary>
    public string? Language { get; init; }

    public static UserSettings Default { get; } = new();
}
