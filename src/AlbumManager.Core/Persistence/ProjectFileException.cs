namespace AlbumManager.Core.Persistence;

/// <summary>Why a project file cannot be opened (shown to the user, localized by the app).</summary>
public enum ProjectFileError
{
    NotFound,

    /// <summary>The file exists but cannot be read (access, sharing).</summary>
    Unreadable,

    /// <summary>Not valid JSON or not a project file.</summary>
    Corrupt,

    /// <summary>Saved by a newer version of the app.</summary>
    NewerVersion,
}

public sealed class ProjectFileException : Exception
{
    public ProjectFileException()
    {
    }

    public ProjectFileException(string message)
        : base(message)
    {
    }

    public ProjectFileException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ProjectFileException(ProjectFileError error, string message, Exception? innerException = null)
        : base(message, innerException) => Error = error;

    public ProjectFileError Error { get; } = ProjectFileError.Corrupt;
}
