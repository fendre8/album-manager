using AlbumManager.Core.Duplicates;

namespace AlbumManager.Core.Tests.Duplicates;

public class DuplicateFinderTests
{
    private static DuplicateCandidate C(string id, string? sha = null, ulong? hash = null) =>
        new(id, sha, hash is { } h ? new PerceptualHash(h) : null);

    [Fact]
    public void Identical_files_group_by_sha()
    {
        var groups = DuplicateFinder.Find([C("a", "x", 0b1), C("b", "y", ulong.MaxValue), C("c", "X", 0b1)]);

        var group = Assert.Single(groups);
        Assert.Equal(DuplicateKind.Identical, group.Kind);
        Assert.Equal(["a", "c"], group.Ids);
        Assert.Equal(0, group.MaxDistance);
    }

    [Fact]
    public void Close_hashes_group_as_similar()
    {
        var groups = DuplicateFinder.Find([C("a", "1", 0), C("b", "2", 0b111), C("c", "3", ulong.MaxValue)]);

        var group = Assert.Single(groups);
        Assert.Equal(DuplicateKind.Similar, group.Kind);
        Assert.Equal(["a", "b"], group.Ids);
        Assert.Equal(3, group.MaxDistance);
    }

    [Fact]
    public void Threshold_is_inclusive()
    {
        DuplicateCandidate[] items = [C("a", hash: 0), C("b", hash: 0b11111)];

        Assert.Single(DuplicateFinder.Find(items, threshold: 5));
        Assert.Empty(DuplicateFinder.Find(items, threshold: 4));
    }

    [Fact]
    public void Groups_are_transitive_and_ordered_by_first_member()
    {
        var groups = DuplicateFinder.Find(
            [C("x", hash: 0xFFFF_0000_0000_0000), C("a", hash: 0), C("b", hash: 0xFF), C("y", hash: 0xFFFF_0000_0000_00FF), C("c", hash: 0xFFFF)],
            threshold: 8);

        Assert.Equal(2, groups.Count);
        Assert.Equal(["x", "y"], groups[0].Ids);
        Assert.Equal(["a", "b", "c"], groups[1].Ids);
        Assert.Equal(16, groups[1].MaxDistance);
    }

    [Fact]
    public void A_mixed_group_is_similar()
    {
        var group = Assert.Single(DuplicateFinder.Find([C("a", "x", 0), C("b", "x", 0), C("c", "y", 1)]));

        Assert.Equal(DuplicateKind.Similar, group.Kind);
        Assert.Equal(["a", "b", "c"], group.Ids);
    }

    [Fact]
    public void Missing_hashes_never_link()
    {
        Assert.Empty(DuplicateFinder.Find([C("a"), C("b"), C("c", hash: 0)]));
        Assert.Empty(DuplicateFinder.Find([]));
    }

    [Fact]
    public void Invalid_threshold_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DuplicateFinder.Find([], -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => DuplicateFinder.Find([], 65));
    }

    [Fact]
    public void Pairs_marked_not_duplicates_are_not_linked()
    {
        DuplicateCandidate[] items = [C("a", "x", 0), C("b", "x", 0), C("c", "y", 0), C("d", "z", ulong.MaxValue)];

        Assert.Empty(DuplicateFinder.Find(items, notDuplicates: new NotDuplicates([["a", "b", "c"]])));
        Assert.Equal(["a", "c"], Assert.Single(DuplicateFinder.Find(items, notDuplicates: new NotDuplicates([["a", "b"], ["b", "c"]]))).Ids);
    }

    [Fact]
    public void Identical_copies_are_linked_past_a_separated_pair()
    {
        // a and b are separated, but c is the same file as both: one group through c.
        var group = Assert.Single(DuplicateFinder.Find([C("a", "x"), C("b", "x"), C("c", "x")], notDuplicates: new NotDuplicates([["a", "b"]])));

        Assert.Equal(["a", "b", "c"], group.Ids);
    }

    [Fact]
    public void Not_duplicates_uses_the_given_comparer()
    {
        var marks = new NotDuplicates([["Sub/A.jpg", "b.jpg"]], StringComparer.OrdinalIgnoreCase);

        Assert.True(marks.Separates("sub/a.jpg", "B.JPG"));
        Assert.False(marks.Separates("sub/a.jpg", "sub/a.jpg"));
        Assert.False(marks.Separates("sub/a.jpg", "c.jpg"));
    }
}
