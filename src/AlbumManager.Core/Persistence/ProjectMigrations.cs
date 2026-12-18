using System.Text.Json.Nodes;

namespace AlbumManager.Core.Persistence;

/// <summary>
/// Upgrades older project files step by step on the JSON tree before it is read, so the
/// model only knows the current schema. To change the schema: raise <see cref="CurrentVersion"/>
/// and add a step from the old version to <see cref="Steps"/>, with a test file of the old version.
/// </summary>
public static class ProjectMigrations
{
    public const int CurrentVersion = 1;

    /// <summary>Step from version <c>key</c> to <c>key + 1</c>.</summary>
    public static IReadOnlyDictionary<int, Func<JsonObject, JsonObject>> Steps { get; } = new Dictionary<int, Func<JsonObject, JsonObject>>();

    /// <summary>Runs the steps from the file's <c>schemaVersion</c> up to <paramref name="target"/>.</summary>
    public static JsonObject Upgrade(JsonObject root, IReadOnlyDictionary<int, Func<JsonObject, JsonObject>>? steps = null, int target = CurrentVersion)
    {
        ArgumentNullException.ThrowIfNull(root);
        steps ??= Steps;
        int version = ReadVersion(root);
        if (version > target)
        {
            throw new ProjectFileException(ProjectFileError.NewerVersion, $"The project file has schema version {version}; this app reads up to {target}.");
        }
        while (version < target)
        {
            if (!steps.TryGetValue(version, out var step))
            {
                throw new ProjectFileException(ProjectFileError.Corrupt, $"No migration from schema version {version}.");
            }
            root = step(root);
            root["schemaVersion"] = ++version;
        }
        return root;
    }

    private static int ReadVersion(JsonObject root)
    {
        try
        {
            return root["schemaVersion"]?.GetValue<int>() is { } v and >= 1
                ? v
                : throw new ProjectFileException(ProjectFileError.Corrupt, "The file has no valid schemaVersion: not a project file.");
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        {
            throw new ProjectFileException(ProjectFileError.Corrupt, "The schemaVersion is not a number.", e);
        }
    }
}
