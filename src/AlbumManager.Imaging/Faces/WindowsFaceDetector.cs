using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using AlbumManager.Core.Faces;
using AlbumManager.Imaging.Decoding;
using Windows.Graphics.Imaging;
using Windows.Media.FaceAnalysis;

namespace AlbumManager.Imaging.Faces;

/// <summary>
/// The face detector built into Windows (<c>Windows.Media.FaceAnalysis</c>), as
/// <c>scripts/crop/winfaces.ps1</c>: grayscale, longer side at most 1600 px. It finds fewer
/// faces than YuNet but some that YuNet misses, so it is a second opinion (REQ-CROP-03).
/// It gives no confidence: every box has score 1.
/// </summary>
public sealed class WindowsFaceDetector : IFaceDetector
{
    public const int MaxSide = 1600;

    private readonly FaceDetector _detector;

    // The WinRT detector is not documented as thread-safe: one call at a time.
    private readonly Lock _gate = new();

    private WindowsFaceDetector(FaceDetector detector) => _detector = detector;

    /// <summary>
    /// The detector, or null if this Windows has none (e.g. some N editions or Server) or it
    /// cannot be created; <paramref name="error"/> says why.
    /// </summary>
    public static WindowsFaceDetector? TryCreate(out string? error)
    {
        try
        {
            if (!FaceDetector.IsSupported)
            {
                error = "Windows.Media.FaceAnalysis.FaceDetector is not supported on this system.";
                return null;
            }
            if (!FaceDetector.IsBitmapPixelFormatSupported(BitmapPixelFormat.Gray8))
            {
                error = "The Windows face detector does not accept Gray8 bitmaps.";
                return null;
            }

            error = null;
            return new WindowsFaceDetector(FaceDetector.CreateAsync().AsTask().GetAwaiter().GetResult());
        }
        catch (Exception e) when (e is COMException or TypeLoadException or InvalidOperationException or UnauthorizedAccessException)
        {
            error = e.Message;
            return null;
        }
    }

    public IReadOnlyList<FaceBox> Detect(UprightImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        double s = Math.Min(1.0, MaxSide / (double)Math.Max(image.Width, image.Height));
        int w = Math.Max(1, (int)Math.Round(image.Width * s)), h = Math.Max(1, (int)Math.Round(image.Height * s));
        byte[] gray = image.ToGray8(w, h);

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(gray.AsBuffer(), BitmapPixelFormat.Gray8, w, h);
        IList<DetectedFace> faces;
        lock (_gate)
        {
            faces = _detector.DetectFacesAsync(bitmap).AsTask().GetAwaiter().GetResult();
        }

        return faces
            .Select(f => new FaceBox(f.FaceBox.X / (double)w, f.FaceBox.Y / (double)h, f.FaceBox.Width / (double)w, f.FaceBox.Height / (double)h, 1.0, FaceSource.Windows))
            .ToList();
    }
}
