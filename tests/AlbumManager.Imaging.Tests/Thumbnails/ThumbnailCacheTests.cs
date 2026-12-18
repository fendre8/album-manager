using AlbumManager.Core.Import;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Thumbnails;

namespace AlbumManager.Imaging.Tests.Thumbnails;

public sealed class ThumbnailCacheTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("thumbs-").FullName;
    private readonly MagickImageReader _reader = new();
    private readonly ThumbnailCache _cache;

    public ThumbnailCacheTests() => _cache = new ThumbnailCache(_reader, _folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static FileIdentity Id(string fixture) => FileIdentity.Of(new FileInfo(Fixtures.Path(fixture)));

    private (int W, int H) Size(string path)
    {
        var meta = _reader.ReadMetadata(path).Value!;
        return (meta.UprightWidth, meta.UprightHeight);
    }

    [Fact]
    public async Task Thumbnails_are_upright_small_and_cached()
    {
        string source = Fixtures.Path("orientation_6.jpg");
        var upright = Size(source);

        string? first = await _cache.GetAsync(source, Id("orientation_6.jpg"), 0, TestContext.Current.CancellationToken);
        var written = File.GetLastWriteTimeUtc(first!);
        string? again = await _cache.GetAsync(source, Id("orientation_6.jpg"), 0, TestContext.Current.CancellationToken);

        Assert.Equal(first, again);
        Assert.Equal(written, File.GetLastWriteTimeUtc(again!));
        Assert.StartsWith(_folder, first, StringComparison.OrdinalIgnoreCase);
        var thumb = Size(first!);
        Assert.True(Math.Max(thumb.W, thumb.H) <= ThumbnailCache.LongSide);
        Assert.Equal(upright.W > upright.H, thumb.W > thumb.H);
    }

    [Fact]
    public async Task A_quarter_turn_makes_another_thumbnail()
    {
        string source = Fixtures.Path("faces_apollo11.jpg");

        string? upright = await _cache.GetAsync(source, Id("faces_apollo11.jpg"), 0, TestContext.Current.CancellationToken);
        string? turned = await _cache.GetAsync(source, Id("faces_apollo11.jpg"), 90, TestContext.Current.CancellationToken);

        Assert.NotEqual(upright, turned);
        Assert.Equal(Size(upright!), (Size(turned!).H, Size(turned!).W));
    }

    [Fact]
    public async Task The_editor_preview_is_a_separate_larger_image()
    {
        string source = Fixtures.Path("faces_apollo11.jpg");

        string? grid = await _cache.GetAsync(source, Id("faces_apollo11.jpg"), 0, TestContext.Current.CancellationToken);
        string? preview = await _cache.GetAsync(source, Id("faces_apollo11.jpg"), 0, TestContext.Current.CancellationToken, ThumbnailCache.PreviewLongSide);

        Assert.NotEqual(grid, preview);
        Assert.Equal(1600, Math.Max(Size(preview!).W, Size(preview!).H));   // the fixture is 1600 px: not upscaled
        Assert.Equal(ThumbnailCache.LongSide, Math.Max(Size(grid!).W, Size(grid!).H));
    }

    [Fact]
    public void A_changed_file_gets_a_new_key()
    {
        var id = Id("scene_a.jpg");

        Assert.NotEqual(_cache.PathFor("x.jpg", id, 0), _cache.PathFor("x.jpg", id with { Size = id.Size + 1 }, 0));
        Assert.Equal(_cache.PathFor(@"C:\A\x.jpg", id, 0), _cache.PathFor(@"c:\a\X.JPG", id, 0));
    }

    [Fact]
    public async Task Unreadable_files_give_no_thumbnail() =>
        Assert.Null(await _cache.GetAsync(Fixtures.Path("not_an_image.jpg"), Id("not_an_image.jpg"), 0, TestContext.Current.CancellationToken));

    [Fact]
    public async Task The_source_is_not_touched()
    {
        string source = Path.Combine(_folder, "src.jpg");
        File.Copy(Fixtures.Path("scene_b.jpg"), source);
        byte[] before = File.ReadAllBytes(source);
        var time = File.GetLastWriteTimeUtc(source);

        await _cache.GetAsync(source, FileIdentity.Of(new FileInfo(source)), 270, TestContext.Current.CancellationToken);

        Assert.Equal(before, File.ReadAllBytes(source));
        Assert.Equal(time, File.GetLastWriteTimeUtc(source));
    }
}
