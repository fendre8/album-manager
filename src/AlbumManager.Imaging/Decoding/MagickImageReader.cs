using AlbumManager.Core.Imaging;
using ImageMagick;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Icc;
using MetadataExtractor.Formats.Xmp;
using Directory = MetadataExtractor.Directory;

namespace AlbumManager.Imaging.Decoding;

/// <summary>
/// <see cref="IImageReader"/> with Magick.NET (pixels, sizes, orientation) and
/// MetadataExtractor (EXIF, XMP, ICC names), as decided in ADR-0004.
/// </summary>
public sealed partial class MagickImageReader : IImageReader
{
    // XMP capture dates, most specific first.
    private static readonly string[] XmpDateProperties = ["exif:DateTimeOriginal", "photoshop:DateCreated", "xmp:CreateDate"];

    public ImageReadResult<ImageMetadata> ReadMetadata(string path)
    {
        if (Check(path) is { } failure)
        {
            return ImageReadResult<ImageMetadata>.Failure(failure.Error, failure.Message);
        }

        try
        {
            using var ping = new MagickImage();
            ping.Ping(path);
            var directories = ReadDirectories(path);
            return ImageReadResult<ImageMetadata>.Success(BuildMetadata(ping, directories));
        }
        catch (Exception e) when (Classify(e) is { } error)
        {
            return ImageReadResult<ImageMetadata>.Failure(error, e.Message);
        }
    }

    public ImageReadResult<UprightImage> Decode(string path, int? maxLongSide = null)
    {
        if (maxLongSide is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLongSide));
        }
        if (Check(path) is { } failure)
        {
            return ImageReadResult<UprightImage>.Failure(failure.Error, failure.Message);
        }

        MagickImage? image = null;
        try
        {
            var settings = new MagickReadSettings();
            if (maxLongSide is { } limit)
            {
                using var ping = new MagickImage();
                ping.Ping(path);
                // Lets libjpeg decode at 1/2, 1/4 or 1/8 directly: much faster for working sizes.
                double s = Math.Min(1.0, limit / (double)Math.Max(ping.Width, ping.Height));
                settings.SetDefine(MagickFormat.Jpeg, "size", $"{Math.Ceiling(ping.Width * s)}x{Math.Ceiling(ping.Height * s)}");
            }

            image = new MagickImage(path, settings);
            image.AutoOrient();
            int fullWidth = (int)image.Width, fullHeight = (int)image.Height;
            if (settings.GetDefine(MagickFormat.Jpeg, "size") is not null)
            {
                // A reduced JPEG decode: the full size is the pinged one, oriented.
                using var ping = new MagickImage();
                ping.Ping(path);
                (fullWidth, fullHeight) = OrientationOf(ping).UprightSize((int)ping.Width, (int)ping.Height);
            }

            if (image.HasAlpha)
            {
                image.BackgroundColor = MagickColors.White;
                image.Alpha(AlphaAction.Remove);
            }

            if (maxLongSide is { } max && Math.Max(image.Width, image.Height) > max)
            {
                double s = max / (double)Math.Max(fullWidth, fullHeight);
                uint w = (uint)Math.Max(1, Math.Round(fullWidth * s)), h = (uint)Math.Max(1, Math.Round(fullHeight * s));
                image.FilterType = FilterType.Triangle;
                image.Resize(new MagickGeometry(w, h) { IgnoreAspectRatio = true });
            }

            var result = new UprightImage(image, fullWidth, fullHeight);
            image = null;
            return ImageReadResult<UprightImage>.Success(result);
        }
        catch (Exception e) when (Classify(e) is { } error)
        {
            return ImageReadResult<UprightImage>.Failure(error, e.Message);
        }
        finally
        {
            image?.Dispose();
        }
    }

    private static (ImageReadError Error, string Message)? Check(string path)
    {
        if (!File.Exists(path))
        {
            return (ImageReadError.NotFound, $"File not found: {path}");
        }
        if (!SupportedFormats.IsSupported(path))
        {
            return (ImageReadError.Unsupported, $"Unsupported file type: {Path.GetExtension(path)}");
        }
        if (new FileInfo(path).Length == 0)
        {
            return (ImageReadError.Corrupt, "The file is empty.");
        }
        return null;
    }

    private static ImageReadError? Classify(Exception e) => e switch
    {
        UnauthorizedAccessException => ImageReadError.AccessDenied,
        FileNotFoundException or DirectoryNotFoundException => ImageReadError.NotFound,
        MagickException or IOException or ImageProcessingException => ImageReadError.Corrupt,
        _ => null,
    };

    private static IReadOnlyList<Directory> ReadDirectories(string path)
    {
        try
        {
            return ImageMetadataReader.ReadMetadata(path);
        }
        catch (Exception e) when (e is ImageProcessingException or IOException)
        {
            // Pixels readable, metadata not: the image is still usable, just without dates.
            return [];
        }
    }

    // HEIF containers carry their own rotation (irot/imir), applied by the decoder; their EXIF
    // orientation must be ignored or the image would be turned twice.
    private static ExifOrientation OrientationOf(MagickImage ping) =>
        ping.Format is MagickFormat.Heic or MagickFormat.Heif or MagickFormat.Avif
            ? ExifOrientation.Normal
            : ExifOrientationExtensions.FromTag((int)ping.Orientation);

    // ICC v2 'desc' reads as plain text; v4 'mluc' (e.g. Apple's Display P3) as
    // "<count> <lang>(<text>) ...": take the first text.
    private static string? IccName(IccDirectory? icc)
    {
        string? description = icc?.GetDescription(IccDirectory.TagTagDesc)?.Trim();
        if (string.IsNullOrEmpty(description))
        {
            return null;
        }

        var mluc = MlucDescription().Match(description);
        return mluc.Success ? mluc.Groups[1].Value.Trim() : description;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\d+ [a-zA-Z]{4}\((.*?)\)")]
    private static partial System.Text.RegularExpressions.Regex MlucDescription();

    private static ImageMetadata BuildMetadata(MagickImage ping, IReadOnlyList<Directory> directories)
    {
        var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
        var sub = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
        var icc = directories.OfType<IccDirectory>().FirstOrDefault();
        var xmp = directories.OfType<XmpDirectory>().FirstOrDefault()?.GetXmpProperties();

        string? Text(Directory? d, int tag) => d?.GetString(tag)?.Trim().TrimEnd('\0') is { Length: > 0 } s ? s : null;

        return new ImageMetadata
        {
            Format = ping.Format.ToString().ToUpperInvariant(),
            StoredWidth = (int)ping.Width,
            StoredHeight = (int)ping.Height,
            Orientation = OrientationOf(ping),
            Make = Text(ifd0, ExifDirectoryBase.TagMake),
            Model = Text(ifd0, ExifDirectoryBase.TagModel),
            Software = Text(ifd0, ExifDirectoryBase.TagSoftware),
            DateTimeOriginal = CaptureDate.FromExif(Text(sub, ExifDirectoryBase.TagDateTimeOriginal), Text(sub, ExifDirectoryBase.TagTimeZoneOriginal)),
            DateTimeDigitized = CaptureDate.FromExif(Text(sub, ExifDirectoryBase.TagDateTimeDigitized), Text(sub, ExifDirectoryBase.TagTimeZoneDigitized)),
            DateTime = CaptureDate.FromExif(Text(ifd0, ExifDirectoryBase.TagDateTime), Text(sub, ExifDirectoryBase.TagTimeZone)),
            XmpDateCreated = xmp is null ? null : XmpDateProperties
                .Select(p => xmp.TryGetValue(p, out string? v) ? CaptureDate.FromIso(v) : null)
                .FirstOrDefault(d => d is not null),
            HasIccProfile = icc is not null,
            IccProfileName = IccName(icc),
            HasAlpha = ping.HasAlpha,
        };
    }
}
