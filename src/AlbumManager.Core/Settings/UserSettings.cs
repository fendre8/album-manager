using System.Text.Json.Serialization;
using AlbumManager.Core.Export;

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

    /// <summary>The main window's size and state when it was last closed; null before the first close.</summary>
    public WindowState? Window { get; init; }

    /// <summary>Whether the review grid draws the face boxes.</summary>
    public bool ShowFaces { get; init; }

    /// <summary>The user's own export profiles (REQ-EXP-01), next to the built-in presets; a project gets a copy.</summary>
    public IReadOnlyList<ExportProfile> ExportProfiles { get; init; } = [];

    /// <summary>These settings with <paramref name="profile"/> saved, replacing one of the same name (case ignored).</summary>
    public UserSettings WithExportProfile(ExportProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Check() != ExportProfileProblem.None)
        {
            throw new ArgumentException($"The profile is not valid: {profile.Check()}.", nameof(profile));
        }
        var list = ExportProfiles.ToList();
        int at = list.FindIndex(p => SameName(p.Name, profile.Name));
        if (at >= 0)
        {
            list[at] = profile;
        }
        else
        {
            list.Add(profile);
        }
        return this with { ExportProfiles = list };
    }

    /// <summary>These settings without the profile named <paramref name="name"/>.</summary>
    public UserSettings WithoutExportProfile(string name) =>
        this with { ExportProfiles = ExportProfiles.Where(p => !SameName(p.Name, name)).ToList() };

    internal static bool SameName(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.CurrentCultureIgnoreCase);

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

/// <summary>The main window's restored size in physical pixels, and whether it was maximized.</summary>
public sealed record WindowState(int Width, int Height, bool IsMaximized)
{
    /// <summary>Smaller than this is treated as a broken value and ignored.</summary>
    public const int MinimumSide = 320;

    [JsonIgnore]
    public bool IsUsable => Width >= MinimumSide && Height >= MinimumSide;
}
