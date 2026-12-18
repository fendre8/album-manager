namespace AlbumManager.Core.Settings;

/// <summary>Per-user application settings (not per project).</summary>
public sealed record UserSettings
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>How many recent projects are remembered.</summary>
    public const int MaxRecentProjects = 10;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>UI language override as a shipped BCP-47 tag; null follows the Windows display language.</summary>
    public string? Language { get; init; }

    /// <summary>Project files opened lately, most recent first (full paths).</summary>
    public IReadOnlyList<string> RecentProjects { get; init; } = [];

    public static UserSettings Default { get; } = new();

    /// <summary>These settings with <paramref name="projectPath"/> moved to the top of the recent list.</summary>
    public UserSettings WithRecentProject(string projectPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        string full = Path.GetFullPath(projectPath);
        return this with { RecentProjects = [full, .. RecentProjects.Where(p => !SamePath(p, full)).Take(MaxRecentProjects - 1)] };
    }

    /// <summary>These settings without <paramref name="projectPath"/> in the recent list.</summary>
    public UserSettings WithoutRecentProject(string projectPath) =>
        this with { RecentProjects = RecentProjects.Where(p => !SamePath(p, projectPath)).ToList() };

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}
