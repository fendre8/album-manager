using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Tests.Naming;

public class FileNamePatternTests
{
    private static string? Builtin(string name) =>
        FileNamePattern.BuiltIn.Select(p => p.Match(name) is { } d ? $"{p.Name}: {d}" : null).FirstOrDefault(s => s is not null);

    [Theory]
    [InlineData("IMG_20250614_183012.jpg", "Phone camera: 2025-06-14 18:30:12")]
    [InlineData("PXL_20250614_183012345.jpg", "Phone camera: 2025-06-14 18:30:12")]
    [InlineData("20250614_183012.jpg", "Phone camera: 2025-06-14 18:30:12")]
    [InlineData("20250614_183012(0).jpg", "Phone camera: 2025-06-14 18:30:12")]
    [InlineData("IMG-20250614-WA0012.jpg", "WhatsApp: 2025-06-14")]
    [InlineData("Screenshot_20250614-183012.png", "Screenshot: 2025-06-14 18:30:12")]
    [InlineData("Screenshot_20250614_183012_Messenger.jpg", "Screenshot: 2025-06-14 18:30:12")]
    [InlineData("Screenshot_2025-06-14-18-30-12-123_com.facebook.orca.jpg", "Screenshot: 2025-06-14 18:30:12")]
    [InlineData("Screenshot 2025-06-14 at 18.30.12.png", "Screenshot: 2025-06-14 18:30:12")]
    [InlineData("Screen Shot 2025-06-14 at 18.30.12.png", "Screenshot: 2025-06-14 18:30:12")]
    [InlineData("Képernyőkép 2025-06-14 183012.png", "Screenshot: 2025-06-14 18:30:12")]
    [InlineData("Képernyőkép 2025-06-14.png", "Screenshot: 2025-06-14")]
    [InlineData("photo_2025-06-14_18-30-12.jpg", "Telegram: 2025-06-14 18:30:12")]
    [InlineData("viber_image_2025-06-14_18-30-12.jpg", "Viber: 2025-06-14 18:30:12")]
    [InlineData("signal-2025-06-14-183012.jpg", "Signal: 2025-06-14 18:30:12")]
    [InlineData("2025-06-14 18.30.12.jpg", "Camera upload: 2025-06-14 18:30:12")]
    public void Built_in_patterns_read_common_names(string name, string expected) =>
        Assert.Equal(expected, Builtin(name));

    [Theory]
    [InlineData("received_123456789012345.jpeg")]
    [InlineData("FB_IMG_1718383812345.jpg")]
    [InlineData("IMG_1261.HEIC")]
    [InlineData("DSC_0042.JPG")]
    [InlineData("IMG_20251314_183012.jpg")]   // month 13
    [InlineData("IMG_20250230_183012.jpg")]   // 30 February
    [InlineData("IMG_20250614_253012.jpg")]   // hour 25
    public void Names_without_a_valid_date_do_not_match(string name) =>
        Assert.Null(Builtin(name));

    [Fact]
    public void Nfd_names_match()
    {
        string nfd = "Képernyőkép 2025-06-14 183012.png".Normalize(System.Text.NormalizationForm.FormD);

        Assert.Equal("Screenshot: 2025-06-14 18:30:12", Builtin(nfd));
    }

    [Fact]
    public void User_patterns_may_use_named_groups_or_two_groups()
    {
        var named = new FileNamePattern("Mine", @"^trip_(?<day>\d\d)\.(?<month>\d\d)\.(?<year>\d{4})");
        var legacy = new FileNamePattern("plan.py", @"(\d{8})_(\d{6})");

        Assert.Equal("2025-06-14", named.Match("trip_14.06.2025_beach.jpg")?.ToString());
        Assert.Equal("2025-06-14 18:30:12", legacy.Match("anything 20250614_183012.jpg")?.ToString());
    }

    [Theory]
    [InlineData(@"(\d+)")]
    [InlineData(@"([")]
    public void Unusable_user_patterns_are_rejected(string pattern) =>
        Assert.ThrowsAny<ArgumentException>(() => new FileNamePattern("bad", pattern));
}
