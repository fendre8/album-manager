using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AlbumManager.Core.Import;
using AlbumManager.Imaging.Decoding;
using ImageMagick;

namespace AlbumManager.Imaging.Thumbnails;

/// <summary>
/// Small JPEG previews of the working image (EXIF orientation and the manual rotation applied)
/// for the review grid, cached on disk per user. The key holds the file's path, size, time and
/// the rotation, so a changed file or a turn makes a new thumbnail; source files are never
/// touched. Safe to use from several threads; at most a few decodes run at once.
/// </summary>
public sealed class ThumbnailCache(IImageReader reader, string folder, int maxConcurrent = 4)
{
    /// <summary>The long side of a thumbnail: sharp in a ~200 px tile on a 150 % display.</summary>
    public const int LongSide = 320;

    private readonly SemaphoreSlim _gate = new(maxConcurrent, maxConcurrent);

    public string Folder { get; } = folder;

    /// <summary>The size of the crop editor's preview.</summary>
    public const int PreviewLongSide = 1600;

    /// <summary>The cached thumbnail's path, made now if needed; null if the image cannot be read.</summary>
    /// <param name="longSide">The long side: <see cref="LongSide"/> for the grid, <see cref="PreviewLongSide"/> for the editor.</param>
    public async Task<string?> GetAsync(string fullPath, FileIdentity identity, int rotation, CancellationToken cancellationToken = default, int longSide = LongSide)
    {
        ArgumentNullException.ThrowIfNull(identity);
        string target = PathFor(fullPath, identity, rotation, longSide);
        if (File.Exists(target))
        {
            return target;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (File.Exists(target))
            {
                return target;
            }
            return await Task.Run(() => Make(fullPath, rotation, target, longSide), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Where the thumbnail for this file version and rotation is stored.</summary>
    public string PathFor(string fullPath, FileIdentity identity, int rotation, int longSide = LongSide)
    {
        ArgumentNullException.ThrowIfNull(identity);
        string key = string.Create(CultureInfo.InvariantCulture,
            $"{Path.GetFullPath(fullPath).Normalize(NormalizationForm.FormC).ToUpperInvariant()}|{identity.Size}|{identity.ModifiedUtc.UtcTicks}|{rotation}|{longSide}");
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
        return Path.Combine(Folder, hash[..2], hash + ".jpg");
    }

    private string? Make(string fullPath, int rotation, string target, int longSide)
    {
        var decoded = reader.Decode(fullPath, longSide);
        if (!decoded.Succeeded)
        {
            return null;
        }

        using var image = decoded.Value!;
        var pixels = image.Image;
        if (rotation % 360 != 0)
        {
            pixels.Rotate(rotation);
        }
        pixels.Strip();
        pixels.Quality = 85;
        pixels.Format = MagickFormat.Jpeg;

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temp = target + "." + Environment.CurrentManagedThreadId.ToString(CultureInfo.InvariantCulture) + ".tmp";
        pixels.Write(temp);
        File.Move(temp, target, overwrite: true);
        return target;
    }
}
