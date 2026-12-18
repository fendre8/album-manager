using ImageMagick;

namespace AlbumManager.Imaging.Decoding;

/// <summary>
/// Decoded pixels in upright orientation, 8 bits per channel, no alpha. Dispose it: the
/// pixels live in native memory.
/// </summary>
public sealed class UprightImage : IDisposable
{
    internal UprightImage(MagickImage image, int fullWidth, int fullHeight)
    {
        Image = image;
        FullWidth = fullWidth;
        FullHeight = fullHeight;
    }

    public int Width => (int)Image.Width;

    public int Height => (int)Image.Height;

    /// <summary>The upright size of the full-resolution image this was decoded from.</summary>
    public int FullWidth { get; }

    public int FullHeight { get; }

    /// <summary>Width / FullWidth: 1 at full resolution, less for a working-size decode.</summary>
    public double Scale => Width / (double)FullWidth;

    internal MagickImage Image { get; }

    /// <summary>Pixels as B, G, R bytes, row by row (the layout OpenCV and YuNet expect).</summary>
    public byte[] ToBgr24() => Image.GetPixels().ToByteArray(PixelMapping.BGR)!;

    /// <summary>
    /// Pixels as B, G, R bytes at another size (Triangle filter, the equivalent of Pillow's
    /// antialiased bilinear used by the reference scripts).
    /// </summary>
    public byte[] ToBgr24(int width, int height)
    {
        if (width == Width && height == Height)
        {
            return ToBgr24();
        }

        using var resized = (MagickImage)Image.Clone();
        resized.FilterType = FilterType.Triangle;
        resized.Resize(new MagickGeometry((uint)width, (uint)height) { IgnoreAspectRatio = true });
        return resized.GetPixels().ToByteArray(PixelMapping.BGR)!;
    }

    /// <summary>Pixels as one luminance byte each, row by row.</summary>
    public byte[] ToGray8()
    {
        using var gray = (MagickImage)Image.Clone();
        gray.Grayscale();
        return gray.GetPixels().ToByteArray("R")!;
    }

    /// <summary>Pixels as one luminance byte each at another size (Triangle filter).</summary>
    public byte[] ToGray8(int width, int height)
    {
        using var gray = (MagickImage)Image.Clone();
        if (width != Width || height != Height)
        {
            gray.FilterType = FilterType.Triangle;
            gray.Resize(new MagickGeometry((uint)width, (uint)height) { IgnoreAspectRatio = true });
        }
        gray.Grayscale();
        return gray.GetPixels().ToByteArray("R")!;
    }

    public void Dispose() => Image.Dispose();
}
