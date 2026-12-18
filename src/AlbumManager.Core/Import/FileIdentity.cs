using System.Security.Cryptography;

namespace AlbumManager.Core.Import;

/// <summary>
/// Tells whether a file is still the one the project analysed: size and last-write time,
/// plus a SHA-256 computed only when needed (duplicates, a changed time with the same size).
/// </summary>
/// <param name="Size">Length in bytes.</param>
/// <param name="ModifiedUtc">Last write time, UTC, truncated to whole seconds (FAT, zip and sync tools round it).</param>
/// <param name="Sha256">Lower-case hex, or null if not computed.</param>
public sealed record FileIdentity(long Size, DateTimeOffset ModifiedUtc, string? Sha256 = null)
{
    public static FileIdentity Of(FileInfo file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var modified = file.LastWriteTimeUtc;
        return new(file.Length, new DateTimeOffset(modified.AddTicks(-(modified.Ticks % TimeSpan.TicksPerSecond)), TimeSpan.Zero));
    }

    /// <summary>
    /// Same file as far as size and time can tell; if both sides have a hash, the hash decides.
    /// </summary>
    public bool Matches(FileIdentity other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (Sha256 is not null && other.Sha256 is not null)
        {
            return string.Equals(Sha256, other.Sha256, StringComparison.OrdinalIgnoreCase) && Size == other.Size;
        }
        return Size == other.Size && ModifiedUtc == other.ModifiedUtc;
    }

    /// <summary>This identity with the file's SHA-256 filled in.</summary>
    public async Task<FileIdentity> WithHashAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return this with { Sha256 = Convert.ToHexStringLower(hash) };
    }
}
