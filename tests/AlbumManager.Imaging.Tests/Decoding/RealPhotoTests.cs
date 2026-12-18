using System.Diagnostics;
using AlbumManager.Imaging.Decoding;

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
}
