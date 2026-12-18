using AlbumManager.Core.Faces;
using AlbumManager.Core.Model;

namespace AlbumManager.Core.Planning;

/// <summary>
/// The face-aware crop of docs/algorithms/crop.md, ported from <c>plan_crop</c>,
/// <c>feasible</c> and <c>best_cover</c> in <c>scripts/crop/crop23.py</c>. Pure: the same
/// input always gives the same plan, and golden tests hold it to the reference.
/// </summary>
public static class CropPlanner
{
    /// <summary>Faces at least this tall relative to the tallest face are main faces.</summary>
    public const double MainFaceRatio = 0.35;

    /// <summary>The step of the candidate offsets when not every main face fits.</summary>
    public const int SearchStep = 4;

    /// <summary>
    /// Plans the crop of an upright <paramref name="width"/> × <paramref name="height"/> image with
    /// the given merged faces (fractions of the upright image).
    /// </summary>
    public static CropPlan Plan(int width, int height, IReadOnlyList<FaceBox> faces, CropSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(faces);
        var w = Window(width, height, settings ??= CropSettings.Default);
        var flags = OrientationFlag(width, height, settings);
        if (w.Axis == CropAxis.None)
        {
            return Finish(new CropRect(0, 0, width, height), CropAxis.None, flags, settings);
        }

        int offset;
        if (faces.Count == 0)
        {
            offset = (int)Math.Round(w.Ideal);
            flags |= CropFlags.NoFace;
        }
        else
        {
            double tallest = faces.Max(f => f.Height);
            var main = faces.Where(f => IsMain(f, tallest)).ToList();
            var range = Feasible(w, main.Select(f => HeadRoom(f, w)));
            double chosen;
            if (range is not { } r)
            {
                flags |= CropFlags.MainFacesDontFit;
                chosen = BestCover(w, faces, tallest);
            }
            else
            {
                if (Feasible(w, faces.Select(f => HeadRoom(f, w))) is { } all && all.Lo <= r.Hi && r.Lo <= all.Hi)
                {
                    r = (Math.Max(r.Lo, all.Lo), Math.Min(r.Hi, all.Hi));
                }
                chosen = Math.Min(Math.Max(w.Ideal, r.Lo), r.Hi);
            }
            offset = (int)Math.Round(Math.Min(Math.Max(chosen, 0), w.MaxOffset));

            foreach (var face in main)
            {
                var (a, b) = Span(face, w, 0, 0);
                if (a < offset - 1 || b > offset + w.Size + 1)
                {
                    flags |= CropFlags.FaceAtEdge;
                    break;
                }
            }
        }
        return Finish(w.At(offset), w.Axis, flags, settings);
    }

    /// <summary>
    /// The reference's manual override: a position 0..1 along the sliding axis (0 = left/top,
    /// 0.5 = centre, 1 = right/bottom), mapped to a rectangle. Flagged <see cref="CropFlags.Manual"/>,
    /// except when the image needs no crop (as in the reference).
    /// </summary>
    public static CropPlan PlanAtPosition(int width, int height, double position, CropSettings? settings = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(position, 0.0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, 1.0);
        var w = Window(width, height, settings ??= CropSettings.Default);
        var flags = OrientationFlag(width, height, settings);
        return w.Axis == CropAxis.None
            ? Finish(new CropRect(0, 0, width, height), CropAxis.None, flags, settings)
            : Finish(w.At((int)Math.Round(w.MaxOffset * position)), w.Axis, flags | CropFlags.Manual, settings);
    }

    /// <summary>
    /// A rectangle the user drew, made valid: the target ratio, at most as large as the planned
    /// window, inside the image, centred where the user put it (REQ-CROP-07).
    /// </summary>
    public static CropPlan PlanManual(int width, int height, CropRect manual, CropSettings? settings = null)
    {
        settings ??= CropSettings.Default;
        var rect = CropFrame.Constrain(manual, width, height, settings);
        var w = Window(width, height, settings);
        return Finish(rect, w.Axis, OrientationFlag(width, height, settings) | CropFlags.Manual, settings);
    }

    internal static bool IsMain(FaceBox face, double tallest) => face.Height >= MainFaceRatio * tallest;

    /// <summary>The automatic window: its size, axis and the room it has to slide.</summary>
    internal static CropWindow Window(int width, int height, CropSettings settings)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        double target = settings.Aspect.TargetWidthOverHeight(width, height, settings.SquareAsLandscape);
        if (width / (double)height > target)
        {
            int cw = (int)Math.Round(height * target);
            return Make(width, height, cw, height, CropAxis.Sideways);
        }
        int ch = (int)Math.Round(width / target);
        return Make(width, height, width, ch, CropAxis.TopBottom);

        static CropWindow Make(int width, int height, int cw, int ch, CropAxis axis) =>
            Math.Abs(cw - width) <= 1 && Math.Abs(ch - height) <= 1
                ? new CropWindow(width, height, width, height, CropAxis.None)
                : new CropWindow(width, height, cw, ch, axis);
    }

    private static CropFlags OrientationFlag(int width, int height, CropSettings settings) =>
        (settings.Expected == ExpectedOrientation.Portrait && width > height)
        || (settings.Expected == ExpectedOrientation.Landscape && height > width)
            ? CropFlags.WrongOrientation
            : CropFlags.None;

    private static CropPlan Finish(CropRect rect, CropAxis axis, CropFlags flags, CropSettings settings)
    {
        if (settings.MinimumPixels is { } min
            && (Math.Max(rect.Width, rect.Height) < min.LongSide || Math.Min(rect.Width, rect.Height) < min.ShortSide))
        {
            flags |= CropFlags.LowResolution;
        }
        return new CropPlan(rect, axis, flags);
    }

    // The face along the sliding axis in pixels, widened by margins (fractions of its own size).
    private static (double Lo, double Hi) Span(FaceBox face, CropWindow w, double before, double after)
    {
        (double start, double size) = w.Axis == CropAxis.Sideways
            ? (face.X * w.ImageWidth, face.Width * w.ImageWidth)
            : (face.Y * w.ImageHeight, face.Height * w.ImageHeight);
        return (start - (before * size), start + ((1 + after) * size));
    }

    // 30 % on both sides sideways; 70 % above (hair, top of the head) and 30 % below.
    private static (double Lo, double Hi) HeadRoom(FaceBox face, CropWindow w) =>
        w.Axis == CropAxis.Sideways ? Span(face, w, 0.3, 0.3) : Span(face, w, 0.7, 0.3);

    private static (double Lo, double Hi)? Feasible(CropWindow w, IEnumerable<(double Lo, double Hi)> intervals)
    {
        var list = intervals.ToList();
        double lo = Math.Max(0.0, list.Max(i => i.Hi) - w.Size);
        double hi = Math.Min(w.Length - w.Size, list.Min(i => i.Lo));
        return lo <= hi ? (lo, hi) : null;
    }

    // The offset that keeps the most face area visible: a face counts 10× its margin, a main
    // face 10× a background one; ties go to the centre.
    private static int BestCover(CropWindow w, IReadOnlyList<FaceBox> faces, double tallest)
    {
        int best = (int)Math.Round(w.Ideal);
        (double Score, double Centre)? bestKey = null;
        foreach (int o in Candidates(w.MaxOffset))
        {
            double score = 0.0;
            foreach (var face in faces)
            {
                double weight = face.Width * face.Height * (IsMain(face, tallest) ? 1.0 : 0.1);
                var (a, b) = Span(face, w, 0, 0);
                var (ma, mb) = HeadRoom(face, w);
                score += weight * ((10 * Visible(a, b, o, w.Size)) + Visible(ma, mb, o, w.Size));
            }
            var key = (Math.Round(score, 6), -Math.Abs(o - w.Ideal));
            if (bestKey is not { } k || key.CompareTo(k) > 0)
            {
                (best, bestKey) = (o, key);
            }
        }
        return best;
    }

    private static IEnumerable<int> Candidates(int maxOffset)
    {
        for (int o = 0; o <= maxOffset; o += SearchStep)
        {
            yield return o;
        }
        if (maxOffset % SearchStep != 0)
        {
            yield return maxOffset;
        }
    }

    private static double Visible(double a, double b, int offset, int size) =>
        Math.Max(0.0, Math.Min(b, offset + size) - Math.Max(a, offset)) / Math.Max(b - a, 1e-9);
}

/// <summary>The automatic crop window of an image.</summary>
internal readonly record struct CropWindow(int ImageWidth, int ImageHeight, int Width, int Height, CropAxis Axis)
{
    /// <summary>Image length along the sliding axis.</summary>
    public int Length => Axis == CropAxis.Sideways ? ImageWidth : ImageHeight;

    /// <summary>Window length along the sliding axis.</summary>
    public int Size => Axis == CropAxis.Sideways ? Width : Height;

    public int MaxOffset => Length - Size;

    public double Ideal => MaxOffset / 2.0;

    public CropRect At(int offset) =>
        Axis == CropAxis.Sideways ? new CropRect(offset, 0, Width, Height) : new CropRect(0, offset, Width, Height);
}
