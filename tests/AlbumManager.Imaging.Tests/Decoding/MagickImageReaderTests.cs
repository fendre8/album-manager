using AlbumManager.Core.Imaging;
using AlbumManager.Imaging.Decoding;

namespace AlbumManager.Imaging.Tests.Decoding;

public class MagickImageReaderTests
{
    private readonly MagickImageReader _reader = new();

    public static TheoryData<int> Orientations => [1, 2, 3, 4, 5, 6, 7, 8];

    [Theory]
    [MemberData(nameof(Orientations))]
    public void Metadata_reports_the_orientation_and_upright_size(int orientation)
    {
        var meta = Read($"orientation_{orientation}.jpg");

        Assert.Equal((ExifOrientation)orientation, meta.Orientation);
        Assert.Equal((60, 40), (meta.UprightWidth, meta.UprightHeight));
        Assert.Equal(orientation >= 5 ? (40, 60) : (60, 40), (meta.StoredWidth, meta.StoredHeight));
    }

    [Theory]
    [MemberData(nameof(Orientations))]
    public void Decode_returns_upright_pixels(int orientation)
    {
        using var image = Decode($"orientation_{orientation}.jpg");

        Assert.Equal((60, 40), (image.Width, image.Height));
        Assert.Equal((60, 40), (image.FullWidth, image.FullHeight));
        AssertCorners(image);
    }

    [Theory]
    [MemberData(nameof(Orientations))]
    public void Decode_to_working_size_keeps_orientation_and_full_size(int orientation)
    {
        using var image = Decode($"orientation_{orientation}.jpg", maxLongSide: 30);

        Assert.Equal((30, 20), (image.Width, image.Height));
        Assert.Equal((60, 40), (image.FullWidth, image.FullHeight));
        Assert.Equal(0.5, image.Scale, 3);
        AssertCorners(image);
    }

    [Fact]
    public void Working_size_never_upscales()
    {
        using var image = Decode("orientation_1.jpg", maxLongSide: 1000);

        Assert.Equal((60, 40), (image.Width, image.Height));
    }

    [Fact]
    public void Camera_metadata_is_read()
    {
        var meta = Read("orientation_1.jpg");

        Assert.Equal("JPEG", meta.Format);
        Assert.Equal("FixtureCam", meta.Make);
        Assert.Equal("Model 1", meta.Model);
        Assert.Equal("generate_fixtures.py", meta.Software);
        Assert.Equal("2025-06-14 18:30:12+02:00", meta.DateTimeOriginal?.ToString());
        Assert.Equal("2025-06-14 18:30:13+02:00", meta.DateTimeDigitized?.ToString());
        Assert.Equal("2025-06-20 09:00:00+02:00", meta.DateTime?.ToString());
        Assert.Null(meta.XmpDateCreated);
        Assert.False(meta.HasAlpha);
    }

    [Fact]
    public void Icc_profile_name_is_read()
    {
        var meta = Read("camera_srgb_icc.jpg");

        Assert.True(meta.HasIccProfile);
        Assert.Contains("sRGB", meta.IccProfileName, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Image_without_metadata_has_none()
    {
        var meta = Read("no_metadata.jpg");

        Assert.Equal(ExifOrientation.Normal, meta.Orientation);
        Assert.Null(meta.Make);
        Assert.Null(meta.DateTimeOriginal);
        Assert.Null(meta.XmpDateCreated);
        Assert.False(meta.HasIccProfile);
        Assert.Null(meta.IccProfileName);
    }

    [Fact]
    public void Xmp_date_is_read_when_there_is_no_exif()
    {
        var meta = Read("xmp_only.jpg");

        Assert.Null(meta.DateTimeOriginal);
        Assert.Equal("2024-12-24 17:45:00+01:00", meta.XmpDateCreated?.ToString());
    }

    [Fact]
    public void Heic_is_read_and_decoded()
    {
        var meta = Read("camera.heic");
        using var image = Decode("camera.heic");

        Assert.Equal("HEIC", meta.Format);
        Assert.Equal(ExifOrientation.Normal, meta.Orientation);
        Assert.Equal((60, 40), (meta.UprightWidth, meta.UprightHeight));
        Assert.Equal("FixtureCam", meta.Make);
        Assert.Equal("2025-06-14 18:30:12+02:00", meta.DateTimeOriginal?.ToString());
        Assert.Equal((60, 40), (image.Width, image.Height));
        AssertCorners(image);
    }

    [Fact]
    public void Png_transparency_is_flattened_onto_white()
    {
        var meta = Read("screenshot_alpha.png");
        using var image = Decode("screenshot_alpha.png");

        Assert.Equal("PNG", meta.Format);
        Assert.True(meta.HasAlpha);
        Assert.Equal((255, 255, 255), Pixel(image, 30, 20));
        AssertCorners(image);
    }

    [Fact]
    public void Format_comes_from_the_content_not_the_extension()
    {
        var meta = Read("png_named_jpg.jpg");

        Assert.Equal("PNG", meta.Format);
    }

    [Fact]
    public void Gray_and_bgr_buffers_have_the_right_length()
    {
        using var image = Decode("orientation_6.jpg");

        Assert.Equal(60 * 40 * 3, image.ToBgr24().Length);
        Assert.Equal(60 * 40, image.ToGray8().Length);
    }

    [Theory]
    [InlineData("empty.jpg", ImageReadError.Corrupt)]
    [InlineData("not_an_image.jpg", ImageReadError.Corrupt)]
    [InlineData("notes.txt", ImageReadError.Unsupported)]
    [InlineData("does_not_exist.jpg", ImageReadError.NotFound)]
    public void Unreadable_files_give_a_reason(string name, ImageReadError expected)
    {
        var meta = _reader.ReadMetadata(Fixtures.Path(name));
        var decoded = _reader.Decode(Fixtures.Path(name));

        Assert.Equal(expected, meta.Error);
        Assert.Equal(expected, decoded.Error);
        Assert.False(string.IsNullOrWhiteSpace(meta.Message));
        Assert.Null(meta.Value);
        Assert.Null(decoded.Value);
    }

    private ImageMetadata Read(string name)
    {
        var result = _reader.ReadMetadata(Fixtures.Path(name));
        Assert.True(result.Succeeded, result.Message);
        return result.Value!;
    }

    private UprightImage Decode(string name, int? maxLongSide = null)
    {
        var result = _reader.Decode(Fixtures.Path(name), maxLongSide);
        Assert.True(result.Succeeded, result.Message);
        return result.Value!;
    }

    // The fixtures' upright picture: red top-left, green top-right, blue bottom-left.
    private static void AssertCorners(UprightImage image)
    {
        int w = image.Width, h = image.Height;
        Assert.Equal('R', Dominant(Pixel(image, w / 12, h / 12)));
        Assert.Equal('G', Dominant(Pixel(image, w - 1 - (w / 12), h / 12)));
        Assert.Equal('B', Dominant(Pixel(image, w / 12, h - 1 - (h / 12))));
        Assert.Equal('W', Dominant(Pixel(image, w - 1 - (w / 12), h - 1 - (h / 12))));
    }

    private static (int R, int G, int B) Pixel(UprightImage image, int x, int y)
    {
        byte[] bgr = image.ToBgr24();
        int i = ((y * image.Width) + x) * 3;
        return (bgr[i + 2], bgr[i + 1], bgr[i]);
    }

    private static char Dominant((int R, int G, int B) p) => p switch
    {
        _ when p.R > 200 && p.G > 200 && p.B > 200 => 'W',
        _ when p.R > 2 * p.G && p.R > 2 * p.B => 'R',
        _ when p.G > 2 * p.R && p.G > 2 * p.B => 'G',
        _ when p.B > 2 * p.R && p.B > 2 * p.G => 'B',
        _ => '?',
    };
}
