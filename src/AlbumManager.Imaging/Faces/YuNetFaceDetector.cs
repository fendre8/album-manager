using AlbumManager.Core.Faces;
using AlbumManager.Imaging.Decoding;
using Microsoft.ML.OnnxRuntime;

namespace AlbumManager.Imaging.Faces;

/// <summary>
/// YuNet (OpenCV Zoo, MIT) on ONNX Runtime, run as <c>yunet_faces</c> in
/// <c>scripts/crop/crop23.py</c>: the upright image scaled so that its longer side is 1280 and
/// then 2560 px, never upscaled; the boxes of both passes are returned unmerged (merging is a
/// separate step, #11). The pre- and post-processing are OpenCV <c>FaceDetectorYN</c>'s, ported
/// (ADR-0004): pad to a multiple of 32, BGR float NCHW without scaling, strides 8/16/32,
/// score = √(cls · obj), threshold 0.7, NMS 0.3, top-k 5000.
/// <para>
/// Give it the full-resolution decode: both passes are then scaled from it, as in the
/// reference, and the boxes match the Python run (on 107 real photos: 727 of 729 boxes, mean
/// IoU 0.997). A smaller decode works and is never upscaled, but differs slightly more
/// (a 2560 px decode: 724 of 729, some boxes off by up to 3 % of the image).
/// </para>
/// </summary>
public sealed class YuNetFaceDetector : IFaceDetector, IDisposable
{
    /// <summary>The longer sides of the two passes.</summary>
    public static IReadOnlyList<int> PassSizes { get; } = [1280, 2560];

    public const double ScoreThreshold = 0.7;

    public const double NmsThreshold = 0.3;

    public const int TopK = 5000;

    private static readonly int[] Strides = [8, 16, 32];

    private readonly InferenceSession _session;
    private readonly string _inputName;

    /// <param name="modelPath">The symbolic-size model; defaults to the one shipped next to this assembly.</param>
    /// <param name="intraOpThreads">ONNX Runtime threads per inference; 0 = its default (all cores).</param>
    public YuNetFaceDetector(string? modelPath = null, int intraOpThreads = 0)
    {
        modelPath ??= DefaultModelPath;
        if (!File.Exists(modelPath))
        {
            throw new FileNotFoundException("The YuNet model was not found.", modelPath);
        }

        using var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = intraOpThreads,
            // Input sizes vary per image: memory patterns would be rebuilt every time.
            EnableMemoryPattern = false,
        };
        _session = new InferenceSession(modelPath, options);
        _inputName = _session.InputMetadata.Keys.Single();
    }

    public static string DefaultModelPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "Faces", "Models", "face_detection_yunet_2023mar_dynamic.onnx");

    public IReadOnlyList<FaceBox> Detect(UprightImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var found = new List<FaceBox>();
        foreach (int side in PassSizes)
        {
            // Sizes come from the full-resolution image, as the reference does; a smaller
            // decode is used as it is rather than upscaled.
            double s = Math.Min(1.0, side / (double)Math.Max(image.FullWidth, image.FullHeight));
            int w = Math.Max(1, (int)Math.Round(image.FullWidth * s)), h = Math.Max(1, (int)Math.Round(image.FullHeight * s));
            if (w > image.Width || h > image.Height)
            {
                (w, h) = (image.Width, image.Height);
            }

            foreach (var box in DetectPixels(image.ToBgr24(w, h), w, h))
            {
                found.Add(box with { X = box.X / w, Y = box.Y / h, Width = box.Width / w, Height = box.Height / h });
            }
            if (s >= 1.0)
            {
                break;
            }
        }
        return found;
    }

    /// <summary>One pass on BGR pixels; boxes in pixels of this input.</summary>
    internal List<FaceBox> DetectPixels(byte[] bgr, int width, int height)
    {
        int pw = (((width - 1) / 32) + 1) * 32, ph = (((height - 1) / 32) + 1) * 32;
        int plane = pw * ph;
        float[] input = new float[3 * plane]; // the padding stays 0, like OpenCV's constant border
        for (int y = 0; y < height; y++)
        {
            int src = y * width * 3, dst = y * pw;
            for (int x = 0; x < width; x++, src += 3, dst++)
            {
                input[dst] = bgr[src];
                input[plane + dst] = bgr[src + 1];
                input[(2 * plane) + dst] = bgr[src + 2];
            }
        }

        using var inputValue = OrtValue.CreateTensorValueFromMemory(input, [1, 3, ph, pw]);
        using var runOptions = new RunOptions();
        using var outputs = _session.Run(runOptions, [_inputName], [inputValue], _session.OutputNames);
        var byName = new Dictionary<string, OrtValue>(StringComparer.Ordinal);
        for (int i = 0; i < outputs.Count; i++)
        {
            byName[_session.OutputNames[i]] = outputs[i];
        }

        var candidates = new List<FaceBox>();
        foreach (int stride in Strides)
        {
            int cols = pw / stride, rows = ph / stride;
            var cls = byName[$"cls_{stride}"].GetTensorDataAsSpan<float>();
            var obj = byName[$"obj_{stride}"].GetTensorDataAsSpan<float>();
            var bbox = byName[$"bbox_{stride}"].GetTensorDataAsSpan<float>();
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int idx = (r * cols) + c;
                    double score = Math.Sqrt(Math.Clamp(cls[idx], 0f, 1f) * Math.Clamp(obj[idx], 0f, 1f));
                    if (score < ScoreThreshold)
                    {
                        continue;
                    }
                    double cx = (c + bbox[idx * 4]) * stride, cy = (r + bbox[(idx * 4) + 1]) * stride;
                    double bw = Math.Exp(bbox[(idx * 4) + 2]) * stride, bh = Math.Exp(bbox[(idx * 4) + 3]) * stride;
                    candidates.Add(new FaceBox(cx - (bw / 2), cy - (bh / 2), bw, bh, score, FaceSource.YuNet));
                }
            }
        }

        var kept = new List<FaceBox>();
        foreach (var box in candidates.OrderByDescending(b => b.Score).Take(TopK))
        {
            if (kept.TrueForAll(k => k.IntersectionOverUnion(box) <= NmsThreshold))
            {
                kept.Add(box);
            }
        }
        return kept;
    }

    public void Dispose() => _session.Dispose();
}
