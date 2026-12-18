using AlbumManager.Core.Model;

namespace AlbumManager.Core.Planning;

/// <summary>
/// The pad fit mode (REQ-CROP-05): the whole image centred on a canvas of the exact ratio.
/// <see cref="Window"/> is the part of the canvas that is exported: the whole canvas, or a
/// smaller exact-ratio window after <see cref="PadPlanner.Trim"/>.
/// </summary>
/// <param name="CanvasWidth">Canvas width: the image plus padding.</param>
/// <param name="CanvasHeight">Canvas height.</param>
/// <param name="ImageX">Where the image's left edge sits on the canvas.</param>
/// <param name="ImageY">Where the image's top edge sits on the canvas.</param>
/// <param name="Window">The exported part of the canvas, in canvas pixels.</param>
public sealed record PadPlan(int CanvasWidth, int CanvasHeight, int ImageX, int ImageY, CropRect Window)
{
    public bool IsTrimmed => Window != new CropRect(0, 0, CanvasWidth, CanvasHeight);
}

/// <summary>
/// Pad and trim, ported from <c>scripts/crop/pad23.py</c> (<c>canvas_size</c>, <c>fix_exact</c>)
/// and <c>scripts/crop/trim23.py</c> (<c>content_box</c>, <c>ratio_window</c>), generalised from
/// 2:3 to any aspect ratio. See docs/algorithms/crop.md, section 6.
/// </summary>
public static class PadPlanner
{
    /// <summary>A pixel brighter than this in any channel is content.</summary>
    public const byte DarkThreshold = 24;

    /// <summary>A canvas row or column is content if at least this share of it is bright.</summary>
    public const double MinContentFraction = 0.004;

    /// <summary>Padding counts only if it is more than this share of the canvas side.</summary>
    public const double TrimTolerance = 0.01;

    /// <summary>
    /// The smallest canvas of the exact target ratio that holds the image, with the image
    /// centred (rounded down, as the reference does).
    /// </summary>
    public static PadPlan Plan(int width, int height, CropSettings? settings = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var (unitW, unitH) = Units(width, height, settings ?? CropSettings.Default);

        // The reference computes ceil(h·ratio) and then grows the canvas 1 px at a time until
        // the ratio is exact; that ends at the smallest multiple of the reduced ratio.
        long k = Math.Max(CeilDiv(width, unitW), CeilDiv(height, unitH));
        int cw = checked((int)(unitW * k)), ch = checked((int)(unitH * k));
        return new PadPlan(cw, ch, (cw - width) / 2, (ch - height) / 2, new CropRect(0, 0, cw, ch));
    }

    /// <summary>
    /// Trims surplus padding: if the canvas content (the image's non-dark pixels) leaves
    /// padding of more than 1 % on both axes, the window becomes the smallest exact-ratio
    /// window around the content, centred on it. Otherwise the plan is returned unchanged.
    /// </summary>
    /// <param name="pad">The plan from <see cref="Plan"/> for this image.</param>
    /// <param name="bgr">The full-resolution upright image as B, G, R bytes, row by row.</param>
    /// <param name="width">Image width.</param>
    /// <param name="height">Image height.</param>
    /// <param name="settings">The same settings as for <see cref="Plan"/>.</param>
    public static PadPlan Trim(PadPlan pad, ReadOnlySpan<byte> bgr, int width, int height, CropSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(pad);
        if (FindContent(pad, bgr, width, height) is not { } box)
        {
            return pad;
        }

        int W = pad.CanvasWidth, H = pad.CanvasHeight;
        bool padTopOrBottom = box.Y > TrimTolerance * H || H - box.Bottom > TrimTolerance * H;
        bool padLeftOrRight = box.X > TrimTolerance * W || W - box.Right > TrimTolerance * W;
        if (!(padTopOrBottom && padLeftOrRight))
        {
            return pad;
        }

        var (unitW, unitH) = Units(width, height, settings ?? CropSettings.Default);
        return pad with { Window = RatioWindow(box, W, H, unitW, unitH) };
    }

    /// <summary>
    /// The content box on the canvas: rows and columns where at least
    /// <see cref="MinContentFraction"/> of the canvas side is brighter than
    /// <see cref="DarkThreshold"/>. Padding is dark by definition. Null if there is no content.
    /// </summary>
    public static CropRect? FindContent(PadPlan pad, ReadOnlySpan<byte> bgr, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(pad);
        if (bgr.Length < width * height * 3)
        {
            throw new ArgumentException("The buffer does not match the size.", nameof(bgr));
        }

        var rowCounts = new int[height];
        var colCounts = new int[width];
        for (int y = 0; y < height; y++)
        {
            var row = bgr.Slice(y * width * 3, width * 3);
            for (int x = 0; x < width; x++)
            {
                if (row[3 * x] > DarkThreshold || row[(3 * x) + 1] > DarkThreshold || row[(3 * x) + 2] > DarkThreshold)
                {
                    rowCounts[y]++;
                    colCounts[x]++;
                }
            }
        }

        // Shares are of the canvas side, as in the reference (numpy mean over the canvas).
        int top = First(rowCounts, pad.CanvasWidth), bottom = Last(rowCounts, pad.CanvasWidth);
        int left = First(colCounts, pad.CanvasHeight), right = Last(colCounts, pad.CanvasHeight);
        if (top < 0 || left < 0)
        {
            return null;
        }
        return new CropRect(pad.ImageX + left, pad.ImageY + top, right - left + 1, bottom - top + 1);
    }

    // The reduced target ratio as whole units: 2:3 → (2, 3) for portrait, (3, 2) for landscape.
    private static (int UnitW, int UnitH) Units(int width, int height, CropSettings settings)
    {
        int g = Gcd(settings.Aspect.LongSide, settings.Aspect.ShortSide);
        int longUnit = settings.Aspect.LongSide / g, shortUnit = settings.Aspect.ShortSide / g;
        bool landscape = width > height || (width == height && settings.SquareAsLandscape);
        return landscape ? (longUnit, shortUnit) : (shortUnit, longUnit);
    }

    private static CropRect RatioWindow(CropRect box, int canvasW, int canvasH, int unitW, int unitH)
    {
        double r = unitW / (double)unitH;
        (double w, double h) = box.Width / (double)box.Height > r
            ? ((double)box.Width, box.Width / r)
            : (box.Height * r, (double)box.Height);
        long k = Math.Max((long)Math.Ceiling(w / unitW), (long)Math.Ceiling(h / unitH));
        int ww = (int)Math.Min(unitW * k, canvasW), wh = (int)Math.Min(unitH * k, canvasH);
        double cx = (box.X + box.Right) / 2.0, cy = (box.Y + box.Bottom) / 2.0;
        int left = (int)Math.Round(Math.Min(Math.Max(cx - (ww / 2.0), 0), canvasW - ww));
        int top = (int)Math.Round(Math.Min(Math.Max(cy - (wh / 2.0), 0), canvasH - wh));
        return new CropRect(left, top, ww, wh);
    }

    private static int First(int[] counts, int side)
    {
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] / (double)side >= MinContentFraction)
            {
                return i;
            }
        }
        return -1;
    }

    private static int Last(int[] counts, int side)
    {
        for (int i = counts.Length - 1; i >= 0; i--)
        {
            if (counts[i] / (double)side >= MinContentFraction)
            {
                return i;
            }
        }
        return -1;
    }

    private static long CeilDiv(long a, long b) => (a + b - 1) / b;

    private static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
}
