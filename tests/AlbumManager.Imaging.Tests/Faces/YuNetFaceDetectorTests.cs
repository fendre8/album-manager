using System.Globalization;
using AlbumManager.Core.Faces;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Faces;
using ImageMagick;

namespace AlbumManager.Imaging.Tests.Faces;

public sealed class YuNetFaceDetectorTests : IClassFixture<YuNetFaceDetectorTests.DetectorFixture>, IDisposable
{
    private readonly YuNetFaceDetector _detector;
    private readonly MagickImageReader _reader = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("faces-").FullName;

    public YuNetFaceDetectorTests(DetectorFixture fixture) => _detector = fixture.Detector;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Boxes_match_the_python_reference()
    {
        var expected = ReadReference("faces_apollo11.yunet-python.csv");
        var actual = Detect(Fixtures.Path("faces_apollo11.jpg"));

        Assert.Equal(expected.Count, actual.Count);
        foreach (var e in expected)
        {
            var best = actual.MaxBy(a => a.IntersectionOverUnion(e))!;
            Assert.True(best.IntersectionOverUnion(e) > 0.95, $"IoU {best.IntersectionOverUnion(e):0.###} for {e}");
            Assert.InRange(Math.Abs(best.X - e.X), 0, 0.005);
            Assert.InRange(Math.Abs(best.Y - e.Y), 0, 0.005);
            Assert.InRange(Math.Abs(best.Score - e.Score), 0, 0.02);
            Assert.Equal(FaceSource.YuNet, best.Source);
        }
    }

    [Fact]
    public void Boxes_are_in_upright_fractions_whatever_the_stored_orientation()
    {
        var upright = Detect(Fixtures.Path("faces_apollo11.jpg"));
        var rotated = Detect(WriteStoredRotated());

        Assert.Equal(upright.Count, rotated.Count);
        foreach (var u in upright)
        {
            Assert.Contains(rotated, r => r.IntersectionOverUnion(u) > 0.9);
        }
        Assert.All(rotated, b => Assert.True(b.X is >= -0.05 and <= 1 && b.Y is >= -0.05 and <= 1 && b.Width < 0.5));
    }

    [Fact]
    public void A_working_size_decode_gives_the_same_faces()
    {
        var full = Detect(Fixtures.Path("faces_apollo11.jpg"));
        using var image = _reader.Decode(Fixtures.Path("faces_apollo11.jpg"), maxLongSide: 1280).Value!;

        var small = _detector.Detect(image);

        // The second pass cannot upscale, so it repeats the first: same faces, found twice.
        Assert.Equal(full.Count, small.Count);
        foreach (var f in small)
        {
            Assert.Contains(full, b => b.IntersectionOverUnion(f) > 0.9);
        }
    }

    [Theory]
    [InlineData("scene_a.jpg")]
    [InlineData("orientation_1.jpg")]
    [InlineData("screenshot_alpha.png")]
    public void No_faces_where_there_are_none(string name) =>
        Assert.Empty(Detect(Fixtures.Path(name)));

    [Fact]
    public void Detection_is_safe_in_parallel()
    {
        using var image = _reader.Decode(Fixtures.Path("faces_apollo11.jpg")).Value!;
        int expected = _detector.Detect(image).Count;

        var counts = Enumerable.Range(0, 4).AsParallel().Select(_ => _detector.Detect(image).Count).ToList();

        Assert.All(counts, c => Assert.Equal(expected, c));
    }

    [Fact]
    public void A_missing_model_is_reported() =>
        Assert.Throws<FileNotFoundException>(() => new YuNetFaceDetector(Path.Combine(_folder, "missing.onnx")));

    private List<FaceBox> Detect(string path)
    {
        using var image = _reader.Decode(path).Value!;
        return [.. _detector.Detect(image)];
    }

    private string WriteStoredRotated()
    {
        using var image = new MagickImage(Fixtures.Path("faces_apollo11.jpg"));
        image.Rotate(-90);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, (ushort)6);
        image.SetProfile(exif);
        image.Orientation = ImageMagick.Orientation.RightTop;
        string path = Path.Combine(_folder, "rotated.jpg");
        image.Write(path);
        return path;
    }

    private static List<FaceBox> ReadReference(string name) =>
        File.ReadAllLines(Fixtures.Path(name))[1].Split(';')[3].Split('|')
            .Select(b => b.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray())
            .Select(v => new FaceBox(v[0], v[1], v[2], v[3], v[4], FaceSource.YuNet))
            .ToList();

    public sealed class DetectorFixture : IDisposable
    {
        public YuNetFaceDetector Detector { get; } = new();

        public void Dispose() => Detector.Dispose();
    }
}
