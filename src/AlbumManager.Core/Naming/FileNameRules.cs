namespace AlbumManager.Core.Naming;

/// <summary>Why a file name is not allowed on Windows.</summary>
public enum FileNameProblem
{
    None,
    Empty,
    InvalidCharacter,
    ReservedName,
    EndsWithDotOrSpace,
    TooLong,
}

/// <summary>Windows file-name rules for names the user types (REQ-NAME-05).</summary>
public static class FileNameRules
{
    public const int MaxLength = 255;

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    /// <summary>Checks a file name (with extension, without folder).</summary>
    public static FileNameProblem Check(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return FileNameProblem.Empty;
        }
        if (name.Length > MaxLength)
        {
            return FileNameProblem.TooLong;
        }
        if (name.Any(c => c < 32 || c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*'))
        {
            return FileNameProblem.InvalidCharacter;
        }
        if (name.EndsWith('.') || name.EndsWith(' '))
        {
            return FileNameProblem.EndsWithDotOrSpace;
        }
        // "NUL.jpg" and "con .txt" are reserved too: the part before the first dot, trimmed.
        string stem = name.Split('.')[0].TrimEnd();
        return Reserved.Contains(stem) ? FileNameProblem.ReservedName : FileNameProblem.None;
    }
}
