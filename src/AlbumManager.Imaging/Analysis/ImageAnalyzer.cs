using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Model;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Faces;
using AlbumManager.Imaging.Hashing;

namespace AlbumManager.Imaging.Analysis;

/// <summary>The analysis of one file, or why it could not be read.</summary>
public sealed record AnalysisOutcome(ImageAnalysis? Analysis, ImageReadError Error = ImageReadError.None, string? Message = null)
{
    public bool Succeeded => Analysis is not null;
}

/// <summary>Analyses one image. Implementations are safe to call from several threads.</summary>
public interface IImageAnalyzer
{
    AnalysisOutcome Analyze(string path, CancellationToken cancellationToken = default);
}

/// <summary>
/// Decodes an image once at full resolution (what YuNet is measured with, ARCHITECTURE.md
/// Faces) and computes from it the faces and the perceptual hash (from a 256 px grey copy, as
/// <see cref="ImageHasher"/> does).
/// </summary>
public sealed class ImageAnalyzer(IImageReader reader, IFaceDetector faces) : IImageAnalyzer
{
    public AnalysisOutcome Analyze(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var decoded = reader.Decode(path);
        if (!decoded.Succeeded)
        {
            return new AnalysisOutcome(null, decoded.Error, decoded.Message);
        }

        using var image = decoded.Value!;
        cancellationToken.ThrowIfCancellationRequested();
        var boxes = faces.Detect(image);

        double scale = Math.Min(1.0, (double)ImageHasher.WorkingSize / Math.Max(image.Width, image.Height));
        int w = Math.Max(1, (int)Math.Round(image.Width * scale)), h = Math.Max(1, (int)Math.Round(image.Height * scale));
        var hash = PerceptualHash.Compute(image.ToGray8(w, h), w, h);

        return new AnalysisOutcome(new ImageAnalysis(boxes, hash));
    }
}
