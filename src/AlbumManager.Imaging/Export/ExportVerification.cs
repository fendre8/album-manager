using AlbumManager.Core.Export;
using AlbumManager.Core.Planning;
using ImageMagick;

namespace AlbumManager.Imaging.Export;

/// <summary>Reads the outputs back and checks them with <see cref="ExportVerifier"/> (REQ-EXP-05).</summary>
public static class ExportVerification
{
    /// <summary>Verifies an export: after a run (with its result) or the folder as it is (null).</summary>
    public static VerifyResult Run(ExportBatch batch, ExportResult? result, CropSettings settings)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var outcomes = result?.Items.ToDictionary(i => i.File, StringComparer.Ordinal);
        return ExportVerifier.Verify(batch, outcomes, settings, Read, FolderImages(batch.OutputFolder));
    }

    /// <summary>The size and EXIF orientation of an output, read from its header; null if it is not there.</summary>
    public static OutputFacts? Read(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            var info = new MagickImageInfo(path);
            return new OutputFacts((int)info.Width, (int)info.Height, (int)info.Orientation);
        }
        catch (MagickException e)
        {
            throw new InvalidDataException(e.Message, e);
        }
    }

    /// <summary>The image files in the output folder (outputs of this or earlier exports).</summary>
    public static IReadOnlyList<string> FolderImages(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }
        return Directory.EnumerateFiles(folder)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(n => Path.GetExtension(n).ToUpperInvariant() is ".JPG" or ".JPEG" or ".PNG")
            .ToList();
    }
}
