using System.Text.RegularExpressions;
using AlbumManager.Core.Imaging;

namespace AlbumManager.Core.Import;

/// <summary>
/// Assigns a <see cref="SourceCategory"/> from the file name and metadata (REQ-IMP-04). The
/// rules come from sorting real mixed folders with the reference scripts: camera metadata is
/// the strongest signal, then screenshot names, then messaging names and missing metadata.
/// </summary>
public static partial class SourceClassifier
{
    /// <summary>Classifies one image. <paramref name="fileName"/> may be a path; only the name is used.</summary>
    public static SourceClassification Classify(string fileName, ImageMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        string name = Path.GetFileNameWithoutExtension(fileName);
        bool hasCamera = metadata.Make is not null || metadata.Model is not null;

        // A screenshot name wins over camera metadata: iOS and Android screenshots carry the
        // phone's make and model.
        if (ScreenshotName().IsMatch(name))
        {
            return new(SourceCategory.Screenshot, "screenshot-name");
        }
        if (hasCamera)
        {
            return new(SourceCategory.Camera, "camera-metadata");
        }
        if (metadata.Format == "PNG")
        {
            return new(SourceCategory.Screenshot, "png-without-camera");
        }
        if (MessagingName().IsMatch(name))
        {
            return new(SourceCategory.Downloaded, "messaging-name");
        }
        if (metadata.DateTimeOriginal is null && metadata.DateTimeDigitized is null && metadata.XmpDateCreated is null)
        {
            return new(SourceCategory.Downloaded, "no-camera-no-date");
        }
        return new(SourceCategory.Unknown, "no-rule");
    }

    // Screenshot_20250614-183012, Screenshot 2025-06-14 at 18.30.12, Screen Shot ...,
    // Képernyőkép 2025-06-14 183012 (Windows, Hungarian), Képernyőfelvétel, Bildschirmfoto,
    // Capture d'écran, Schermafbeelding.
    [GeneratedRegex(@"^(screenshot|screen[ _-]?shot|scr_|képernyőkép|képernyőfelvétel|bildschirmfoto|capture d.écran|schermafbeelding)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ScreenshotName();

    // received_123456789012345 (Messenger), FB_IMG_1718383812345 (Facebook),
    // IMG-20250614-WA0012 (WhatsApp), photo_2025-06-14_18-30-12 (Telegram),
    // viber_image_2025-06-14_18-30-12, signal-2025-06-14-183012, and long hex/digit names
    // (Messenger/web downloads such as 449812345_1234567890123456_123456789012345678_n).
    [GeneratedRegex(@"^(received_\d+|fb_img_\d+|img-\d{8}-wa\d+|photo_\d{4}-\d{2}-\d{2}_|viber_image_|signal-\d{4}-|\d+_\d+_\d+_[no]$|[0-9a-f]{24,}$|\d{12,}$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MessagingName();
}
