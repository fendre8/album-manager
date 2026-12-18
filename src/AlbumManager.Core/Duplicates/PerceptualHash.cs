using System.Globalization;
using System.Numerics;

namespace AlbumManager.Core.Duplicates;

/// <summary>
/// A 64-bit perceptual hash (pHash): the signs of the lowest 8×8 DCT frequencies of a 32×32
/// grayscale thumbnail, compared to their median. Re-compression, resizing and mild colour
/// changes keep it almost unchanged; a different picture changes about half the bits.
/// </summary>
public readonly record struct PerceptualHash(ulong Bits)
{
    private const int Size = 32;
    private const int LowFrequencies = 8;

    // DCT-II basis, cos[(2x+1)uπ / 2N], shared by rows and columns.
    private static readonly double[,] Cosines = BuildCosines();

    /// <summary>Bits that differ: 0 = same picture, about 32 = unrelated pictures.</summary>
    public int DistanceTo(PerceptualHash other) => BitOperations.PopCount(Bits ^ other.Bits);

    /// <summary>
    /// Computes the hash of an 8-bit grayscale image (one byte per pixel, row by row), which
    /// should be the upright image at any working size of at least 32×32.
    /// </summary>
    public static PerceptualHash Compute(ReadOnlySpan<byte> gray, int width, int height)
    {
        if (width <= 0 || height <= 0 || gray.Length < width * height)
        {
            throw new ArgumentException("The buffer does not match the size.", nameof(gray));
        }

        double[,] thumbnail = AreaResize(gray, width, height);
        double[,] dct = Dct2D(thumbnail);

        // The DC term (0,0) is the mean brightness: leave it out of the median.
        Span<double> coefficients = stackalloc double[LowFrequencies * LowFrequencies];
        for (int v = 0; v < LowFrequencies; v++)
        {
            for (int u = 0; u < LowFrequencies; u++)
            {
                coefficients[(v * LowFrequencies) + u] = dct[v, u];
            }
        }
        Span<double> sorted = stackalloc double[coefficients.Length - 1];
        coefficients[1..].CopyTo(sorted);
        sorted.Sort();
        double median = (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;

        ulong bits = 0;
        for (int i = 0; i < coefficients.Length; i++)
        {
            if (coefficients[i] > median)
            {
                bits |= 1UL << i;
            }
        }
        return new PerceptualHash(bits);
    }

    /// <summary>16 lower-case hex digits, as stored in the project file.</summary>
    public override string ToString() => Bits.ToString("x16", CultureInfo.InvariantCulture);

    public static PerceptualHash Parse(string hex) => new(ulong.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    // Box filter: every source pixel counts towards the thumbnail cell it falls in, weighted
    // by overlap. Any input size works, upscaling included.
    private static double[,] AreaResize(ReadOnlySpan<byte> gray, int width, int height)
    {
        var sum = new double[Size, Size];
        var weight = new double[Size, Size];
        double sx = Size / (double)width, sy = Size / (double)height;
        for (int y = 0; y < height; y++)
        {
            double y0 = y * sy, y1 = (y + 1) * sy;
            for (int cy = (int)y0; cy < Size && cy < y1; cy++)
            {
                double wy = Math.Min(y1, cy + 1) - Math.Max(y0, cy);
                if (wy <= 0)
                {
                    continue;
                }
                for (int x = 0; x < width; x++)
                {
                    double x0 = x * sx, x1 = (x + 1) * sx;
                    byte value = gray[(y * width) + x];
                    for (int cx = (int)x0; cx < Size && cx < x1; cx++)
                    {
                        double w = wy * (Math.Min(x1, cx + 1) - Math.Max(x0, cx));
                        if (w > 0)
                        {
                            sum[cy, cx] += w * value;
                            weight[cy, cx] += w;
                        }
                    }
                }
            }
        }

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                sum[y, x] /= weight[y, x];
            }
        }
        return sum;
    }

    // Only the low 8×8 block is needed: a separable DCT over rows, then columns.
    private static double[,] Dct2D(double[,] input)
    {
        var rows = new double[Size, LowFrequencies];
        for (int y = 0; y < Size; y++)
        {
            for (int u = 0; u < LowFrequencies; u++)
            {
                double s = 0;
                for (int x = 0; x < Size; x++)
                {
                    s += input[y, x] * Cosines[u, x];
                }
                rows[y, u] = s;
            }
        }

        var result = new double[LowFrequencies, LowFrequencies];
        for (int v = 0; v < LowFrequencies; v++)
        {
            for (int u = 0; u < LowFrequencies; u++)
            {
                double s = 0;
                for (int y = 0; y < Size; y++)
                {
                    s += rows[y, u] * Cosines[v, y];
                }
                result[v, u] = s;
            }
        }
        return result;
    }

    private static double[,] BuildCosines()
    {
        var c = new double[LowFrequencies, Size];
        for (int u = 0; u < LowFrequencies; u++)
        {
            for (int x = 0; x < Size; x++)
            {
                c[u, x] = Math.Cos(((2 * x) + 1) * u * Math.PI / (2 * Size));
            }
        }
        return c;
    }
}
