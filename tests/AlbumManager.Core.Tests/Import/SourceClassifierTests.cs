using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;

namespace AlbumManager.Core.Tests.Import;

public class SourceClassifierTests
{
    private static readonly CaptureDate Date = CaptureDate.FromExif("2025:06:14 18:30:12")!;

    private static ImageMetadata Meta(string format = "JPEG", string? make = null, string? model = null, CaptureDate? original = null, CaptureDate? xmp = null) =>
        new() { Format = format, StoredWidth = 4032, StoredHeight = 3024, Make = make, Model = model, DateTimeOriginal = original, XmpDateCreated = xmp };

    [Theory]
    [InlineData("IMG_1261.HEIC", "HEIC", "Apple", "iPhone 13")]
    [InlineData("DSC_0042.JPG", "JPEG", "NIKON CORPORATION", null)]
    [InlineData("20250614_183012.jpg", "JPEG", null, "SM-S911B")]
    [InlineData("received_123456789012345.jpg", "JPEG", "Apple", "iPhone 13")]
    public void Camera_metadata_means_camera(string name, string format, string? make, string? model) =>
        Assert.Equal(SourceCategory.Camera, SourceClassifier.Classify(name, Meta(format, make, model, Date)).Category);

    [Theory]
    [InlineData("Screenshot_20250614-183012.png")]
    [InlineData("Screenshot_20250614-183012_Messenger.jpg")]
    [InlineData("Screenshot 2025-06-14 at 18.30.12.png")]
    [InlineData("Screen Shot 2025-06-14 at 18.30.12.png")]
    [InlineData("Képernyőkép 2025-06-14 183012.png")]
    [InlineData("Képernyőfelvétel (12).png")]
    [InlineData("Bildschirmfoto 2025-06-14 um 18.30.12.png")]
    [InlineData("SCREENSHOT.JPG")]
    public void Screenshot_names_win_even_with_camera_metadata(string name) =>
        Assert.Equal(new SourceClassification(SourceCategory.Screenshot, "screenshot-name"),
            SourceClassifier.Classify(name, Meta("JPEG", "Apple", "iPhone 13", Date)));

    [Fact]
    public void Nfd_screenshot_name_is_recognized()
    {
        string nfd = "Képernyőkép 2025-06-14.png".Normalize(System.Text.NormalizationForm.FormD);

        Assert.Equal(SourceCategory.Screenshot, SourceClassifier.Classify(nfd, Meta("PNG")).Category);
    }

    [Fact]
    public void Png_without_camera_is_a_screenshot() =>
        Assert.Equal(new SourceClassification(SourceCategory.Screenshot, "png-without-camera"),
            SourceClassifier.Classify("IMG_0001.PNG", Meta("PNG")));

    [Theory]
    [InlineData("received_123456789012345.jpeg")]
    [InlineData("FB_IMG_1718383812345.jpg")]
    [InlineData("IMG-20250614-WA0012.jpg")]
    [InlineData("photo_2025-06-14_18-30-12.jpg")]
    [InlineData("viber_image_2025-06-14_18-30-12.jpg")]
    [InlineData("signal-2025-06-14-183012.jpg")]
    [InlineData("449812345_1234567890123456_123456789012345678_n.jpg")]
    [InlineData("3f2a9c0d8e7b6a5f4e3d2c1b0a998877.jpg")]
    [InlineData("1718383812345.jpg")]
    public void Messaging_names_without_camera_are_downloaded(string name) =>
        Assert.Equal(new SourceClassification(SourceCategory.Downloaded, "messaging-name"),
            SourceClassifier.Classify(name, Meta(original: Date)));

    [Fact]
    public void No_camera_and_no_date_is_downloaded() =>
        Assert.Equal(new SourceClassification(SourceCategory.Downloaded, "no-camera-no-date"),
            SourceClassifier.Classify("holiday.jpg", Meta()));

    [Fact]
    public void Dates_without_camera_are_unknown()
    {
        Assert.Equal(new SourceClassification(SourceCategory.Unknown, "no-rule"),
            SourceClassifier.Classify("edited.jpg", Meta(original: Date)));
        Assert.Equal(SourceCategory.Unknown, SourceClassifier.Classify("edited.jpg", Meta(xmp: Date)).Category);
    }

    [Theory]
    [InlineData("IMG_20250614_183012.jpg")]
    [InlineData("PXL_20250614_183012345.jpg")]
    [InlineData("2025-06-14 18.30.12.jpg")]
    public void Ordinary_camera_names_are_not_messaging_names(string name) =>
        Assert.Equal(SourceCategory.Unknown, SourceClassifier.Classify(name, Meta(original: Date)).Category);
}
