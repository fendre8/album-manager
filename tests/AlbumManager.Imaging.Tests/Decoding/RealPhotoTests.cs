using System.Diagnostics;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Import;

namespace AlbumManager.Imaging.Tests.Decoding;

/// <summary>
/// Opt-in check against a local folder of real photos, which are never committed. Set
/// ALBUMMANAGER_REAL_PHOTOS to a folder path to run it; otherwise it is skipped (as on CI).
/// </summary>
public class RealPhotoTests(ITestOutputHelper output)
{
    private const string Variable = "ALBUMMANAGER_REAL_PHOTOS";

    [Fact]
    public void Every_photo_reads_and_metadata_matches_the_decoded_image()
    {
        string? folder = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(folder), $"Set {Variable} to a photo folder to run this test.");

        var reader = new MagickImageReader();
        var files = Directory.EnumerateFiles(folder!).Where(SupportedFormats.IsSupported).ToList();
        Assert.NotEmpty(files);

        var problems = new List<string>();
        var metaTime = new Stopwatch();
        var decodeTime = new Stopwatch();
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            metaTime.Start();
            var meta = reader.ReadMetadata(file);
            metaTime.Stop();
            decodeTime.Start();
            var decoded = reader.Decode(file, maxLongSide: 1280);
            decodeTime.Stop();
            using var image = decoded.Value;

            if (!meta.Succeeded || !decoded.Succeeded)
            {
                problems.Add($"{name}: {meta.Error} {meta.Message} / {decoded.Error} {decoded.Message}");
                continue;
            }

            var m = meta.Value!;
            if ((m.UprightWidth, m.UprightHeight) != (image!.FullWidth, image.FullHeight))
            {
                problems.Add($"{name} ({m.Format}, {m.Orientation}): metadata {m.UprightWidth}x{m.UprightHeight}, decoded {image.FullWidth}x{image.FullHeight}");
            }
            if (Math.Max(image.Width, image.Height) != Math.Min(1280, Math.Max(image.FullWidth, image.FullHeight)))
            {
                problems.Add($"{name}: working size {image.Width}x{image.Height}");
            }
        }

        output.WriteLine($"{files.Count} files; metadata {metaTime.ElapsedMilliseconds / files.Count} ms/file, decode to 1280 px {decodeTime.ElapsedMilliseconds / files.Count} ms/file");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public async Task Folder_scan_reads_every_photo_and_reports_categories()
    {
        string? folder = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(folder), $"Set {Variable} to a photo folder to run this test.");

        var result = await new FolderScanner(new MagickImageReader()).ScanAsync(folder!, cancellationToken: TestContext.Current.CancellationToken);

        foreach (var group in result.Images.GroupBy(i => (i.Classification!.Category, i.Classification.Rule)).OrderBy(g => g.Key.Category))
        {
            output.WriteLine($"{group.Key.Category,-11} {group.Key.Rule,-20} {group.Count(),4}  e.g. {string.Join(", ", group.Take(3).Select(i => Path.GetExtension(i.RelativePath)))}");
        }
        foreach (var skipped in result.Skipped)
        {
            output.WriteLine($"skipped: {Path.GetExtension(skipped.RelativePath)} {skipped.Error}");
        }
        Assert.NotEmpty(result.Images);
        Assert.DoesNotContain(result.Skipped, s => SupportedFormats.IsSupported(s.RelativePath));
    }
}
