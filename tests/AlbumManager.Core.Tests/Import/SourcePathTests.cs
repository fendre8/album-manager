using System.Text;
using AlbumManager.Core.Import;

namespace AlbumManager.Core.Tests.Import;

public class SourcePathTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "src");

    [Fact]
    public void Relative_paths_are_nfc_with_forward_slashes()
    {
        string nfd = "Nyár".Normalize(NormalizationForm.FormD);
        string full = Path.Combine(Root, nfd, "kép.jpg".Normalize(NormalizationForm.FormD));

        string relative = SourcePath.ToRelative(Root, full);

        Assert.Equal("Nyár/kép.jpg", relative);
        Assert.True(relative.IsNormalized(NormalizationForm.FormC));
    }

    [Fact]
    public void Paths_outside_the_root_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => SourcePath.ToRelative(Root, Path.Combine(Path.GetTempPath(), "other", "a.jpg")));
        Assert.Throws<ArgumentException>(() => SourcePath.ToRelative(Root, Root));
    }

    [Fact]
    public void Comparer_ignores_normalization_form_and_case()
    {
        string nfc = "Árvíztűrő.JPG";
        string nfd = "árvíztűrő.jpg".Normalize(NormalizationForm.FormD);

        Assert.True(SourcePath.Comparer.Equals(nfc, nfd));
        Assert.Equal(SourcePath.Comparer.GetHashCode(nfc), SourcePath.Comparer.GetHashCode(nfd));
        Assert.False(SourcePath.Comparer.Equals("a.jpg", "b.jpg"));
    }
}
