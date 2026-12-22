using AlbumManager.Imaging.Decoding;
using Microsoft.ML.OnnxRuntime;

namespace FaceRecognitionSpike;

/// <summary>A face in pixels of the full image, with YuNet's landmarks as x, y pairs.</summary>
internal sealed record Face(double X, double Y, double W, double H, double Score, double[] Landmarks)
{
    public double Area => W * H;

    public double Iou(Face o)
    {
        double iw = Math.Max(0, Math.Min(X + W, o.X + o.W) - Math.Max(X, o.X));
        double ih = Math.Max(0, Math.Min(Y + H, o.Y + o.H) - Math.Max(Y, o.Y));
        return iw * ih / (Area + o.Area - (iw * ih));
    }
}

/// <summary>YuNet as in the app's YuNetFaceDetector, but keeping the five landmarks.</summary>
internal sealed class LandmarkDetector(string modelPath) : IDisposable
{
    private readonly InferenceSession _session = new(modelPath);

    /// <summary>
    /// The passes of the app (1280 and 2560 px), merged at IoU 0.3. <paramref name="choice"/>
    /// says which box wins: "largest" (as the app), "score", or only one pass: "1280", "2560".
    /// </summary>
    public List<Face> Detect(UprightImage image, string choice = "largest")
    {
        var all = new List<Face>();
        foreach (int side in choice switch { "1280" => new[] { 1280 }, "2560" => [2560], _ => [1280, 2560] })
        {
            double s = Math.Min(1.0, side / (double)Math.Max(image.Width, image.Height));
            int w = (int)Math.Round(image.Width * s), h = (int)Math.Round(image.Height * s);
            double fx = image.Width / (double)w, fy = image.Height / (double)h;
            all.AddRange(Pass(image.ToBgr24(w, h), w, h).Select(f => new Face(
                f.X * fx, f.Y * fy, f.W * fx, f.H * fy, f.Score,
                f.Landmarks.Select((v, i) => v * (i % 2 == 0 ? fx : fy)).ToArray())));
            if (s >= 1)
            {
                break;
            }
        }
        var kept = Suppress(choice == "score" ? all.OrderByDescending(f => f.Score) : all.OrderByDescending(f => f.Area));
        return [.. kept.OrderByDescending(f => f.Area)];
    }

    private List<Face> Pass(byte[] bgr, int width, int height)
    {
        int pw = (width + 31) / 32 * 32, ph = (height + 31) / 32 * 32, plane = pw * ph;
        var input = new float[3 * plane];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int c = 0; c < 3; c++)
                {
                    input[(c * plane) + (y * pw) + x] = bgr[(((y * width) + x) * 3) + c];
                }
            }
        }
        using var value = OrtValue.CreateTensorValueFromMemory(input, [1, 3, ph, pw]);
        using var options = new RunOptions();
        using var outputs = _session.Run(options, [_session.InputNames[0]], [value], _session.OutputNames);
        var byName = _session.OutputNames.Zip(outputs).ToDictionary(p => p.First, p => p.Second);

        var found = new List<Face>();
        foreach (int stride in new[] { 8, 16, 32 })
        {
            var cls = byName[$"cls_{stride}"].GetTensorDataAsSpan<float>();
            var obj = byName[$"obj_{stride}"].GetTensorDataAsSpan<float>();
            var box = byName[$"bbox_{stride}"].GetTensorDataAsSpan<float>();
            var kps = byName[$"kps_{stride}"].GetTensorDataAsSpan<float>();
            int cols = pw / stride;
            for (int i = 0; i < cls.Length; i++)
            {
                double score = Math.Sqrt(Math.Clamp(cls[i], 0f, 1f) * Math.Clamp(obj[i], 0f, 1f));
                if (score < 0.7)
                {
                    continue;
                }
                int c = i % cols, r = i / cols;
                double w = Math.Exp(box[(i * 4) + 2]) * stride, h = Math.Exp(box[(i * 4) + 3]) * stride;
                double cx = (c + box[i * 4]) * stride, cy = (r + box[(i * 4) + 1]) * stride;
                var points = new double[10];
                for (int k = 0; k < 10; k++)
                {
                    points[k] = (kps[(i * 10) + k] + (k % 2 == 0 ? c : r)) * stride;
                }
                found.Add(new Face(cx - (w / 2), cy - (h / 2), w, h, score, points));
            }
        }
        return Suppress(found.OrderByDescending(f => f.Score));
    }

    private static List<Face> Suppress(IEnumerable<Face> ordered)
    {
        var kept = new List<Face>();
        foreach (var face in ordered)
        {
            if (kept.TrueForAll(k => k.Iou(face) <= 0.3))
            {
                kept.Add(face);
            }
        }
        return kept;
    }

    public void Dispose() => _session.Dispose();
}

/// <summary>SFace with the alignment and preprocessing of OpenCV's FaceRecognizerSF.</summary>
internal sealed class Recognizer(string modelPath) : IDisposable
{
    public const int Size = 112;

    // The reference points of OpenCV's face_recognize.cpp.
    private static readonly double[] Target =
        [38.2946, 51.6963, 73.5318, 51.5014, 56.0252, 71.7366, 41.5493, 92.3655, 70.7299, 92.2041];

    private readonly InferenceSession _session = new(modelPath, Quiet);

    // The model lists its weights as inputs, and ONNX Runtime warns about each one.
    private static SessionOptions Quiet => new() { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };

    /// <summary>The L2-normalized embedding of an aligned BGR face.</summary>
    public float[] Embed(byte[] aligned)
    {
        const int plane = Size * Size;
        var input = new float[3 * plane];
        for (int i = 0; i < plane; i++)
        {
            for (int c = 0; c < 3; c++)
            {
                input[(c * plane) + i] = aligned[(i * 3) + 2 - c]; // BGR to RGB
            }
        }
        using var value = OrtValue.CreateTensorValueFromMemory(input, [1, 3, Size, Size]);
        using var options = new RunOptions();
        using var outputs = _session.Run(options, [_session.InputNames[0]], [value], _session.OutputNames);
        float[] e = outputs[0].GetTensorDataAsSpan<float>().ToArray();
        float norm = MathF.Sqrt(e.Sum(v => v * v));
        return e.Select(v => v / norm).ToArray();
    }

    /// <summary>
    /// Warps the face to 112×112. OpenCV samples the image as it is; with
    /// <paramref name="smooth"/> a large face is first halved until it is less than twice the
    /// target size, which avoids aliasing.
    /// </summary>
    public static byte[] Align(byte[] bgr, int width, int height, double[] landmarks, bool smooth)
    {
        double[] p = [.. landmarks];
        var (a, b, tx, ty) = Similarity(p);
        while (smooth && Math.Sqrt((a * a) + (b * b)) < 0.5 && Math.Min(width, height) >= 4)
        {
            (bgr, width, height) = Halve(bgr, width, height);
            // Pixel centres: x' = (x + 0.5) / 2 - 0.5
            p = p.Select(v => ((v + 0.5) / 2) - 0.5).ToArray();
            (a, b, tx, ty) = Similarity(p);
        }

        double det = (a * a) + (b * b);
        var result = new byte[Size * Size * 3];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                double sx = ((a * (x - tx)) + (b * (y - ty))) / det, sy = ((a * (y - ty)) - (b * (x - tx))) / det;
                int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy);
                double dx = sx - x0, dy = sy - y0;
                for (int c = 0; c < 3; c++)
                {
                    double At(int px, int py) => px < 0 || py < 0 || px >= width || py >= height ? 0 : bgr[(((py * width) + px) * 3) + c];
                    double v = ((1 - dy) * (((1 - dx) * At(x0, y0)) + (dx * At(x0 + 1, y0))))
                        + (dy * (((1 - dx) * At(x0, y0 + 1)) + (dx * At(x0 + 1, y0 + 1))));
                    result[(((y * Size) + x) * 3) + c] = (byte)Math.Clamp(Math.Round(v), 0, 255);
                }
            }
        }
        return result;
    }

    // Least-squares similarity [a -b tx; b a ty] from the landmarks to the reference points.
    // In 2D this closed form equals the SVD solution OpenCV uses (no reflection).
    private static (double A, double B, double Tx, double Ty) Similarity(double[] p)
    {
        double mx = 0, my = 0, ux = 0, uy = 0;
        for (int i = 0; i < 5; i++)
        {
            mx += p[2 * i] / 5;
            my += p[(2 * i) + 1] / 5;
            ux += Target[2 * i] / 5;
            uy += Target[(2 * i) + 1] / 5;
        }
        double dot = 0, cross = 0, var = 0;
        for (int i = 0; i < 5; i++)
        {
            double x = p[2 * i] - mx, y = p[(2 * i) + 1] - my, u = Target[2 * i] - ux, v = Target[(2 * i) + 1] - uy;
            dot += (x * u) + (y * v);
            cross += (x * v) - (y * u);
            var += (x * x) + (y * y);
        }
        double a = dot / var, b = cross / var;
        return (a, b, ux - (a * mx) + (b * my), uy - (b * mx) - (a * my));
    }

    private static (byte[] Bgr, int Width, int Height) Halve(byte[] src, int width, int height)
    {
        int w = width / 2, h = height / 2;
        var dst = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int i = (((2 * y * width) + (2 * x)) * 3) + c;
                    dst[(((y * w) + x) * 3) + c] = (byte)((src[i] + src[i + 3] + src[i + (width * 3)] + src[i + (width * 3) + 3] + 2) / 4);
                }
            }
        }
        return (dst, w, h);
    }

    public void Dispose() => _session.Dispose();
}
