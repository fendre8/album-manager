using System.Globalization;
using AlbumManager.Core.Export;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;
using ImageMagick;

namespace AlbumManager.Imaging.Export;

/// <summary>What happened to one image of an export.</summary>
public enum ExportItemStatus
{
    Written,

    /// <summary>An output of this name was there and the user did not let it be replaced.</summary>
    KeptExisting,

    Failed,
}

/// <summary>The result for one image.</summary>
/// <param name="File">The image, relative to the source folder.</param>
/// <param name="OutputPath">The file written (or kept), if any.</param>
/// <param name="Width">Output width in pixels (0 if nothing was written).</param>
/// <param name="Height">Output height in pixels.</param>
/// <param name="Status">What happened.</param>
/// <param name="Error">Why it failed.</param>
public sealed record ExportOutcome(string File, string? OutputPath, int Width, int Height, ExportItemStatus Status, string? Error = null);

/// <summary>
/// Writes one output file (REQ-EXP-01..03, REQ-CROP-04): full-resolution decode, EXIF
/// orientation and the manual rotation, crop or pad (with the trim decided from the pixels),
/// sRGB conversion, EXIF with the orientation reset, encode. Never resamples. Writes a temporary
/// file next to the output and renames it into place, so an output is either complete or absent.
/// </summary>
public static class ImageExporter
{
    /// <summary>The temporary files' extension; a leftover (e.g. after a crash) can be deleted.</summary>
    public const string TempExtension = ".albumtmp";

    public static ExportOutcome Export(ExportJob job, ExportProfile profile, CropSettings crop, string outputFolder, bool replaceExisting, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(crop);
        string target = Path.Combine(outputFolder, job.OutputName);
        if (!replaceExisting && File.Exists(target))
        {
            return new ExportOutcome(job.File, target, 0, 0, ExportItemStatus.KeptExisting);
        }

        string temp = Path.Combine(outputFolder, "~" + job.OutputName + "." + Guid.NewGuid().ToString("N")[..8] + TempExtension);
        try
        {
            var source = new FileInfo(job.SourcePath);
            if (!source.Exists)
            {
                return Failed(job, "The photo is no longer in the folder.");
            }
            DateTime modified = source.LastWriteTimeUtc;

            using var image = new MagickImage(job.SourcePath);
            cancellationToken.ThrowIfCancellationRequested();
            Render(image, job, profile, crop);
            cancellationToken.ThrowIfCancellationRequested();
            Encode(image, profile, Path.GetExtension(job.OutputName));
            int width = (int)image.Width, height = (int)image.Height;

            image.Write(temp);
            File.SetLastWriteTimeUtc(temp, modified);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temp, target, overwrite: replaceExisting);
            return new ExportOutcome(job.File, target, width, height, ExportItemStatus.Written);
        }
        catch (IOException) when (!replaceExisting && File.Exists(target))
        {
            // Another output of this name appeared meanwhile: it is kept.
            return new ExportOutcome(job.File, target, 0, 0, ExportItemStatus.KeptExisting);
        }
        catch (Exception e) when (e is MagickException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Failed(job, e.Message);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    // The pixels as they will be printed.
    internal static void Render(MagickImage image, ExportJob job, ExportProfile profile, CropSettings crop)
    {
        var plan = job.Plan;
        image.AutoOrient();
        if (job.Rotation % 360 != 0)
        {
            image.Rotate(job.Rotation);
        }
        image.ResetPage();
        if (image.Width != plan.Width || image.Height != plan.Height)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The photo is {image.Width}×{image.Height} px, the plan expects {plan.Width}×{plan.Height}: it changed since the last scan."));
        }

        var pad = ExportProfile.ParseColor(profile.PadColor) ?? (0, 0, 0);
        var padColor = new MagickColor(pad.R, pad.G, pad.B);
        if (image.HasAlpha)
        {
            // Transparent parts become the padding colour for padded images, white for crops.
            image.BackgroundColor = plan.Fit == FitMode.Crop ? MagickColors.White : padColor;
            image.Alpha(AlphaAction.Remove);
        }

        if (plan.Fit == FitMode.Crop)
        {
            var rect = plan.Crop ?? throw new InvalidDataException("No crop was planned.");
            if (rect != new CropRect(0, 0, plan.Width, plan.Height))
            {
                image.Crop(new MagickGeometry(rect.X, rect.Y, (uint)rect.Width, (uint)rect.Height));
                image.ResetPage();
            }
        }
        else
        {
            var padPlan = plan.Pad ?? throw new InvalidDataException("No padding was planned.");
            if (plan.Fit == FitMode.PadTrim)
            {
                // The trim needs the full pixels: the padding is wherever the image is dark.
                byte[] bgr = image.GetPixels().ToByteArray(PixelMapping.BGR)!;
                padPlan = PadPlanner.Trim(padPlan, bgr, (int)image.Width, (int)image.Height, crop);
            }
            image.BackgroundColor = padColor;
            image.Extent(new MagickGeometry(-padPlan.ImageX, -padPlan.ImageY, (uint)padPlan.CanvasWidth, (uint)padPlan.CanvasHeight));
            image.ResetPage();
            if (padPlan.IsTrimmed)
            {
                var w = padPlan.Window;
                image.Crop(new MagickGeometry(w.X, w.Y, (uint)w.Width, (uint)w.Height));
                image.ResetPage();
            }
        }

        ConvertColor(image, profile);
        WriteMetadata(image, profile);
    }

    // sRGB, which labs expect (ADR-0006), unless the profile keeps the embedded one.
    private static void ConvertColor(MagickImage image, ExportProfile profile)
    {
        if (profile.ColorSpace != ColorSpaceMode.Srgb)
        {
            return;
        }
        var icc = image.GetColorProfile();
        bool isSrgb = icc?.Description?.Contains("sRGB", StringComparison.OrdinalIgnoreCase) == true;
        if (icc is not null && !isSrgb)
        {
            image.TransformColorSpace(ColorProfiles.SRGB);
        }
        else if (image.ColorSpace == ColorSpace.CMYK)
        {
            image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
        }
    }

    // EXIF kept with the orientation reset (the pixels are upright now), the new size and no
    // thumbnail; GPS removed on request. XMP is dropped: it can repeat the orientation and the position.
    private static void WriteMetadata(MagickImage image, ExportProfile profile)
    {
        image.RemoveProfile("xmp");
        image.Orientation = Orientation.TopLeft;
        var exif = image.GetExifProfile();
        if (exif is null)
        {
            return;
        }
        if (!profile.KeepExif)
        {
            image.RemoveProfile("exif");
            return;
        }
        exif.SetValue(ExifTag.Orientation, (ushort)1);
        // The embedded thumbnail still shows the uncut photo.
        exif.RemoveThumbnail();
        exif.SetValue(ExifTag.PixelXDimension, new Number(image.Width));
        exif.SetValue(ExifTag.PixelYDimension, new Number(image.Height));
        if (profile.StripGps)
        {
            // The GPS directory's tags; the camera and the dates stay.
            foreach (var value in exif.Values.Where(v => v.Tag.ToString().StartsWith("GPS", StringComparison.Ordinal)).ToList())
            {
                exif.RemoveValue(value.Tag);
            }
        }
        image.SetProfile(exif);
    }

    private static void Encode(MagickImage image, ExportProfile profile, string extension)
    {
        image.Depth = 8;
        if (string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase))
        {
            image.Format = MagickFormat.Png;
            return;
        }
        image.Format = MagickFormat.Jpeg;
        image.Quality = (uint)profile.JpegQuality;
        image.Settings.SetDefine(MagickFormat.Jpeg, "sampling-factor",
            profile.Chroma == ChromaSubsampling.Full ? "1x1,1x1,1x1" : "2x2,1x1,1x1");
    }

    private static ExportOutcome Failed(ExportJob job, string message) =>
        new(job.File, null, 0, 0, ExportItemStatus.Failed, message);

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left for the next export's sweep.
        }
    }
}
