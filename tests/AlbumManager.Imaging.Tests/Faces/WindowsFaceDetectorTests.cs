using AlbumManager.Core.Faces;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Faces;

namespace AlbumManager.Imaging.Tests.Faces;

public class WindowsFaceDetectorTests
{
    private readonly MagickImageReader _reader = new();

    private static WindowsFaceDetector Detector()
    {
        var detector = WindowsFaceDetector.TryCreate(out string? error);
        Assert.SkipWhen(detector is null, $"No Windows face detector here: {error}");
        return detector!;
    }

    [Fact]
    public void Finds_the_faces_in_upright_fractions()
    {
        var detector = Detector();
        using var image = _reader.Decode(Fixtures.Path("faces_apollo11.jpg")).Value!;

        var faces = detector.Detect(image);

        Assert.Equal(3, faces.Count);
        Assert.All(faces, f =>
        {
            Assert.Equal(FaceSource.Windows, f.Source);
            Assert.Equal(1.0, f.Score);
            Assert.InRange(f.Width, 0.03, 0.2);
        });
        // The three crew members, left to right: same places as the YuNet reference.
        double[] centres = [.. faces.Select(f => f.X + (f.Width / 2)).Order()];
        Assert.Equal([0.25, 0.48, 0.72], centres, new ToleranceComparer(0.03));
    }

    [Fact]
    public void No_faces_where_there_are_none()
    {
        var detector = Detector();
        using var image = _reader.Decode(Fixtures.Path("scene_a.jpg")).Value!;

        Assert.Empty(detector.Detect(image));
    }

    [Fact]
    public void Calls_from_several_threads_are_serialized_safely()
    {
        var detector = Detector();
        using var image = _reader.Decode(Fixtures.Path("faces_apollo11.jpg")).Value!;

        var counts = Enumerable.Range(0, 4).AsParallel().Select(_ => detector.Detect(image).Count).ToList();

        Assert.All(counts, c => Assert.Equal(3, c));
    }

    private sealed class ToleranceComparer(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance;

        public int GetHashCode(double obj) => 0;
    }
}
