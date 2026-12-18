using AlbumManager.Core.Faces;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Faces;

namespace AlbumManager.Imaging.Tests.Faces;

public sealed class MergedFaceDetectorTests : IClassFixture<YuNetFaceDetectorTests.DetectorFixture>
{
    private readonly YuNetFaceDetector _yuNet;
    private readonly MagickImageReader _reader = new();

    public MergedFaceDetectorTests(YuNetFaceDetectorTests.DetectorFixture fixture) => _yuNet = fixture.Detector;

    [Fact]
    public void Default_detector_gives_one_box_per_face()
    {
        var detector = MergedFaceDetector.CreateDefault(_yuNet);
        using var image = _reader.Decode(Fixtures.Path("faces_apollo11.jpg")).Value!;

        var faces = detector.Detect(image);

        Assert.Equal(3, faces.Count);
        Assert.True(faces.Zip(faces.Skip(1)).All(p => p.First.Area >= p.Second.Area), "largest first");
    }

    [Fact]
    public void A_failing_second_opinion_degrades_to_the_primary()
    {
        var errors = new List<Exception>();
        var detector = new MergedFaceDetector(_yuNet, [new Failing()], (_, e) => errors.Add(e));
        using var image = _reader.Decode(Fixtures.Path("faces_apollo11.jpg")).Value!;

        var faces = detector.Detect(image);

        Assert.Equal(FaceMerger.Merge(_yuNet.Detect(image)), faces);
        Assert.Single(errors);
    }

    [Fact]
    public void Second_opinion_boxes_are_merged_in()
    {
        var extra = new FaceBox(0.02, 0.02, 0.05, 0.05, 1, FaceSource.Windows);
        var detector = new MergedFaceDetector(_yuNet, [new Fixed([extra])]);
        using var image = _reader.Decode(Fixtures.Path("faces_apollo11.jpg")).Value!;

        var faces = detector.Detect(image);

        Assert.Equal(4, faces.Count);
        Assert.Equal(extra, faces[^1]);
    }

    [Fact]
    public void Primary_errors_are_not_hidden()
    {
        var detector = new MergedFaceDetector(new Failing(), []);
        using var image = _reader.Decode(Fixtures.Path("scene_a.jpg")).Value!;

        Assert.Throws<InvalidOperationException>(() => detector.Detect(image));
    }

    private sealed class Failing : IFaceDetector
    {
        public IReadOnlyList<FaceBox> Detect(UprightImage image) => throw new InvalidOperationException("detector broke");
    }

    private sealed class Fixed(IReadOnlyList<FaceBox> boxes) : IFaceDetector
    {
        public IReadOnlyList<FaceBox> Detect(UprightImage image) => boxes;
    }
}
