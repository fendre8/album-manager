namespace AlbumManager.Core.Imaging;

/// <summary>Why an image could not be read (REQ-IMP-07).</summary>
public enum ImageReadError
{
    None,
    NotFound,
    AccessDenied,

    /// <summary>The extension is not one of the supported formats.</summary>
    Unsupported,

    /// <summary>The file is empty, truncated or not an image.</summary>
    Corrupt,
}

/// <summary>The outcome of reading an image: a value, or an error with a reason. Never throws for bad files.</summary>
public sealed record ImageReadResult<T>
    where T : class
{
    private ImageReadResult(T? value, ImageReadError error, string? message)
    {
        Value = value;
        Error = error;
        Message = message;
    }

    public T? Value { get; }

    public ImageReadError Error { get; }

    /// <summary>A technical description of the error (for logs and reports, not localized).</summary>
    public string? Message { get; }

    public bool Succeeded => Error == ImageReadError.None;

    public static ImageReadResult<T> Success(T value) => new(value ?? throw new ArgumentNullException(nameof(value)), ImageReadError.None, null);

    public static ImageReadResult<T> Failure(ImageReadError error, string message) =>
        error == ImageReadError.None ? throw new ArgumentOutOfRangeException(nameof(error)) : new(null, error, message);
}
