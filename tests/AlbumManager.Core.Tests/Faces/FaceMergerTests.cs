using AlbumManager.Core.Faces;

namespace AlbumManager.Core.Tests.Faces;

public class FaceMergerTests
{
    private static FaceBox Y(double x, double y, double w, double h) => new(x, y, w, h, 0.9, FaceSource.YuNet);

    private static FaceBox W(double x, double y, double w, double h) => new(x, y, w, h, 1, FaceSource.Windows);

    [Fact]
    public void Overlapping_boxes_keep_the_largest()
    {
        var small = Y(0.10, 0.10, 0.10, 0.10);
        var large = W(0.09, 0.09, 0.12, 0.12);

        Assert.Equal([large], FaceMerger.Merge([small, large]));
    }

    [Fact]
    public void Separate_faces_are_all_kept_largest_first()
    {
        var a = Y(0.1, 0.1, 0.1, 0.1);
        var b = Y(0.5, 0.5, 0.2, 0.2);
        var c = W(0.8, 0.1, 0.05, 0.05);

        Assert.Equal([b, a, c], FaceMerger.Merge([a, b, c]));
    }

    [Theory]
    [InlineData(0.31, 1)]
    [InlineData(0.29, 2)]
    public void Boxes_at_or_above_the_threshold_merge(double iou, int expected)
    {
        // Two 0.1 squares side by side: IoU = o / (0.2 − o) for a horizontal overlap o·0.1.
        double overlap = 0.2 * iou / (1 + iou);
        var a = Y(0, 0, 0.1, 0.1);
        var b = W(0.1 - overlap, 0, 0.1, 0.1);

        Assert.Equal(iou, a.IntersectionOverUnion(b), 9);
        Assert.Equal(expected, FaceMerger.Merge([a, b]).Count);
    }

    [Fact]
    public void Equal_areas_keep_input_order()
    {
        var yunet = Y(0.1, 0.1, 0.1, 0.1);
        var windows = W(0.1, 0.1, 0.1, 0.1);

        Assert.Equal([yunet], FaceMerger.Merge([yunet, windows]));
        Assert.Equal([windows], FaceMerger.Merge([windows, yunet]));
    }

    [Fact]
    public void Two_yunet_passes_and_windows_collapse_to_one_face_per_person()
    {
        FaceBox[] boxes =
        [
            Y(0.445, 0.168, 0.080, 0.128), Y(0.209, 0.342, 0.087, 0.146), // 1280 pass
            Y(0.444, 0.159, 0.077, 0.135), Y(0.210, 0.340, 0.083, 0.148), // 2560 pass
            W(0.440, 0.160, 0.085, 0.110),                                // Windows
        ];

        var merged = FaceMerger.Merge(boxes);

        Assert.Equal(2, merged.Count);
        Assert.Equal(boxes[1], merged[0]);
    }

    [Fact]
    public void Empty_input_gives_no_faces() => Assert.Empty(FaceMerger.Merge([]));
}
