using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Imaging;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Hashing;
using ImageMagick;
using PerceptualHash = AlbumManager.Core.Duplicates.PerceptualHash;

namespace AlbumManager.Imaging.Tests.Hashing;

/// <summary>
/// Copies of scene_a.jpg made the way phones, messaging apps and editors make them must stay
/// within <see cref="DuplicateFinder.DefaultThreshold"/>; scene_b.jpg must not.
/// </summary>
public sealed class ImageHasherTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("hash-").FullName;
    private readonly ImageHasher _hasher = new(new MagickImageReader());

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    public static TheoryData<string> Variants =>
    [
        "recompressed-q50", "resized-50-q75", "messenger-like", "png", "brighter", "stored-rotated", "gray",
    ];

    [Theory]
    [MemberData(nameof(Variants))]
    public void Copies_of_the_same_picture_are_within_the_threshold(string variant)
    {
        var original = Hash(Fixtures.Path("scene_a.jpg"));
        var copy = Hash(MakeVariant(variant));

        int distance = original.DistanceTo(copy);
        output.WriteLine($"{variant}: {distance}");
        Assert.True(distance <= DuplicateFinder.DefaultThreshold, $"{variant}: distance {distance}");
    }

    [Fact]
    public void Different_pictures_are_beyond_the_threshold()
    {
        int distance = Hash(Fixtures.Path("scene_a.jpg")).DistanceTo(Hash(Fixtures.Path("scene_b.jpg")));

        output.WriteLine($"scene_a vs scene_b: {distance}");
        Assert.True(distance > 2 * DuplicateFinder.DefaultThreshold, $"distance {distance}");
    }

    [Fact]
    public void Finder_groups_the_copies_and_leaves_the_other_picture_alone()
    {
        string[] files = [Fixtures.Path("scene_a.jpg"), Fixtures.Path("scene_b.jpg"), MakeVariant("messenger-like"), MakeVariant("stored-rotated")];

        var groups = DuplicateFinder.Find(files.Select(f => new DuplicateCandidate(Path.GetFileName(f), null, Hash(f))).ToList());

        var group = Assert.Single(groups);
        Assert.Equal(DuplicateKind.Similar, group.Kind);
        Assert.Equal(["scene_a.jpg", "messenger-like.jpg", "stored-rotated.jpg"], group.Ids);
    }

    [Fact]
    public void Unreadable_file_returns_the_error()
    {
        var (hash, error, message) = _hasher.Compute(Fixtures.Path("empty.jpg"));

        Assert.Null(hash);
        Assert.Equal(ImageReadError.Corrupt, error);
        Assert.NotNull(message);
    }

    private PerceptualHash Hash(string path)
    {
        var (hash, error, message) = _hasher.Compute(path);
        Assert.True(error == ImageReadError.None, message);
        return hash!.Value;
    }

    private string MakeVariant(string variant)
    {
        using var image = new MagickImage(Fixtures.Path("scene_a.jpg"));
        string ext = "jpg";
        switch (variant)
        {
            case "recompressed-q50":
                image.Quality = 50;
                break;
            case "resized-50-q75":
                image.Resize(new Percentage(50));
                image.Quality = 75;
                break;
            case "messenger-like":
                // Smaller, low quality, metadata gone.
                image.Resize(new Percentage(70));
                image.Strip();
                image.Quality = 60;
                break;
            case "png":
                ext = "png";
                break;
            case "brighter":
                image.BrightnessContrast(new Percentage(10), new Percentage(5));
                image.Quality = 90;
                break;
            case "stored-rotated":
                // Pixels stored turned 90° with EXIF orientation 6, as phones do.
                // ImageMagick writes the orientation only into an existing EXIF profile.
                image.Rotate(-90);
                var exif = new ExifProfile();
                exif.SetValue(ExifTag.Orientation, (ushort)6);
                image.SetProfile(exif);
                image.Orientation = ImageMagick.Orientation.RightTop;
                image.Quality = 90;
                break;
            case "gray":
                image.Grayscale();
                image.Quality = 90;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(variant));
        }
        string path = Path.Combine(_folder, $"{variant}.{ext}");
        image.Write(path);
        if (variant == "stored-rotated")
        {
            Assert.Equal(ExifOrientation.Rotate90, new MagickImageReader().ReadMetadata(path).Value!.Orientation);
        }
        return path;
    }
}
