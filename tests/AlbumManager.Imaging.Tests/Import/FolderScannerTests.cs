using System.Text;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Import;

namespace AlbumManager.Imaging.Tests.Import;

public sealed class FolderScannerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scan-").FullName;
    private readonly FolderScanner _scanner = new(new MagickImageReader());

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Images_are_classified_and_bad_files_listed_with_reasons()
    {
        Copy("orientation_6.jpg", "IMG_1261.jpg");
        Copy("no_metadata.jpg", "received_123456789012345.jpg");
        Copy("screenshot_alpha.png", "Screenshot_20250614-183012.png");
        Copy("xmp_only.jpg", "edited.jpg");
        Copy("camera.heic", "IMG_2000.HEIC");
        Copy("empty.jpg", "broken.jpg");
        Copy("notes.txt", "notes.txt");
        File.WriteAllText(Path.Combine(_folder, "Thumbs.db"), "x");
        File.WriteAllText(Path.Combine(_folder, "._IMG_1261.jpg"), "x");

        var result = await Scan();

        Assert.Equal(
            ["edited.jpg", "IMG_1261.jpg", "IMG_2000.HEIC", "received_123456789012345.jpg", "Screenshot_20250614-183012.png"],
            result.Images.Select(i => i.RelativePath));
        Assert.Equal(
            [SourceCategory.Unknown, SourceCategory.Camera, SourceCategory.Camera, SourceCategory.Downloaded, SourceCategory.Screenshot],
            result.Images.Select(i => i.Classification!.Category));
        Assert.All(result.Images, i => Assert.NotNull(i.Metadata));
        Assert.Equal(
            [("broken.jpg", ImageReadError.Corrupt), ("notes.txt", ImageReadError.Unsupported)],
            result.Skipped.Select(s => (s.RelativePath, s.Error)));
        Assert.All(result.Skipped, s => Assert.False(string.IsNullOrWhiteSpace(s.ErrorMessage)));
    }

    [Fact]
    public async Task Identity_is_recorded()
    {
        string path = Copy("orientation_1.jpg", "a.jpg");
        File.SetLastWriteTimeUtc(path, new DateTime(2025, 6, 14, 16, 30, 12, DateTimeKind.Utc));

        var image = Assert.Single((await Scan()).Images);

        Assert.Equal(new FileInfo(path).Length, image.Identity.Size);
        Assert.Equal(new DateTimeOffset(2025, 6, 14, 16, 30, 12, TimeSpan.Zero), image.Identity.ModifiedUtc);
    }

    [Fact]
    public async Task Nfd_file_names_come_back_as_nfc()
    {
        Copy("orientation_1.jpg", "Nyári kép.jpg".Normalize(NormalizationForm.FormD));

        var image = Assert.Single((await Scan()).Images);

        Assert.Equal("Nyári kép.jpg", image.RelativePath);
        Assert.True(image.RelativePath.IsNormalized(NormalizationForm.FormC));
    }

    [Fact]
    public async Task Subfolders_are_scanned_only_when_asked()
    {
        Copy("orientation_1.jpg", "top.jpg");
        Directory.CreateDirectory(Path.Combine(_folder, "sub"));
        Copy("orientation_1.jpg", Path.Combine("sub", "inner.jpg"));

        Assert.Equal(["top.jpg"], (await Scan()).Images.Select(i => i.RelativePath));
        Assert.Equal(["sub/inner.jpg", "top.jpg"], (await Scan(new ScanOptions { IncludeSubfolders = true })).Images.Select(i => i.RelativePath));
    }

    [Fact]
    public async Task The_project_folder_is_never_scanned()
    {
        Copy("orientation_1.jpg", "top.jpg");
        Directory.CreateDirectory(Path.Combine(_folder, "_album-manager", "export"));
        Copy("orientation_1.jpg", Path.Combine("_album-manager", "export", "20250614_183012.jpg"));

        Assert.Equal(["top.jpg"], (await Scan(new ScanOptions { IncludeSubfolders = true })).Images.Select(i => i.RelativePath));
    }

    [Fact]
    public async Task Progress_reaches_the_total()
    {
        for (int i = 0; i < 5; i++)
        {
            Copy("orientation_1.jpg", $"{i}.jpg");
        }
        var reports = new List<ScanProgress>();
        var progress = new SynchronousProgress(reports);

        await _scanner.ScanAsync(_folder, progress: progress, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new ScanProgress(0, 5), reports[0]);
        Assert.Contains(new ScanProgress(5, 5), reports);
    }

    [Fact]
    public async Task Cancellation_stops_the_scan()
    {
        Copy("orientation_1.jpg", "a.jpg");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _scanner.ScanAsync(_folder, cancellationToken: cts.Token));
    }

    [Fact]
    public async Task The_source_folder_is_not_changed()
    {
        Copy("orientation_6.jpg", "a.jpg");
        Copy("empty.jpg", "b.jpg");
        var before = Snapshot();

        await Scan();

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task Missing_folder_throws() =>
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => _scanner.ScanAsync(Path.Combine(_folder, "nope"), cancellationToken: TestContext.Current.CancellationToken));

    private Task<ScanResult> Scan(ScanOptions? options = null) =>
        _scanner.ScanAsync(_folder, options, cancellationToken: TestContext.Current.CancellationToken);

    private string Copy(string fixture, string name)
    {
        string target = Path.Combine(_folder, name);
        File.Copy(Fixtures.Path(fixture), target);
        return target;
    }

    private string Snapshot() => string.Join('\n', Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(f => $"{f}|{new FileInfo(f).Length}|{File.GetLastWriteTimeUtc(f).Ticks}|{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))}"));

    private sealed class SynchronousProgress(List<ScanProgress> reports) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value)
        {
            lock (reports)
            {
                reports.Add(value);
            }
        }
    }
}
