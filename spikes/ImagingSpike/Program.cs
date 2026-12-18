// Library spike for #5 / ADR-0004.
//
//   dotnet run -- synthetic <outDir>
//       Self-made images only: EXIF orientation 1-8, ICC conversion to sRGB,
//       JPEG 4:4:4 encode with EXIF round trip.
//
//   dotnet run -- images <photoFolder> <outDir> <yunet.onnx>
//       Real photos (read only): decode timing, metadata, YuNet via OpenCvSharp and via
//       ONNX Runtime, Windows FaceDetector, a sample 2:3 export. Writes CSVs to outDir.
//
// Nothing here is product code; see docs/adr/0004 for the conclusions.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using ImageMagick;
using ImageMagick.Drawing;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Icc;
using MetadataExtractor.Formats.Jpeg;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Windows.Graphics.Imaging;
using Windows.Media.FaceAnalysis;
using CvSize = OpenCvSharp.Size;
using Directory = System.IO.Directory;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = Encoding.UTF8;

if (args.Length >= 2 && args[0] == "synthetic")
{
    return Synthetic.Run(args[1]);
}
if (args.Length >= 4 && args[0] == "images")
{
    return await RealImages.Run(args[1], args[2], args[3], args.Length > 4 ? args[4] : null);
}
Console.WriteLine("usage: synthetic <outDir> | images <photoFolder> <outDir> <yunet.onnx>");
return 2;

internal static class Synthetic
{
    public static int Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        int failures = 0;
        Console.WriteLine($"Magick.NET {MagickNET.Version}; delegates: {MagickNET.Delegates}");
        Console.WriteLine($"HEIC read: {MagickNET.SupportedFormats.FirstOrDefault(f => f.Format == MagickFormat.Heic)?.SupportsReading}, write: {MagickNET.SupportedFormats.FirstOrDefault(f => f.Format == MagickFormat.Heic)?.SupportsWriting}");

        failures += Orientation(outDir);
        failures += ColorConversion(outDir);
        failures += JpegEncode(outDir);

        Console.WriteLine(failures == 0 ? "SYNTHETIC: ALL PASSED" : $"SYNTHETIC: {failures} FAILED");
        return failures == 0 ? 0 : 1;
    }

    // Upright reference: 60x40, red block top-left, green top-right, blue bottom-left, white elsewhere.
    private static MagickImage Upright()
    {
        var img = new MagickImage(MagickColors.White, 60, 40);
        new Drawables().FillColor(MagickColors.Red).Rectangle(0, 0, 19, 13)
            .FillColor(MagickColors.Lime).Rectangle(40, 0, 59, 13)
            .FillColor(MagickColors.Blue).Rectangle(0, 26, 19, 39).Draw(img);
        return img;
    }

    private static int Orientation(string outDir)
    {
        Console.WriteLine("\n== EXIF orientation 1-8 (write stored pixels + tag, read back upright)");
        int failures = 0;
        for (int o = 1; o <= 8; o++)
        {
            using var stored = Upright();
            switch (o) // inverse of what the viewer applies
            {
                case 2: stored.Flop(); break;
                case 3: stored.Rotate(180); break;
                case 4: stored.Flip(); break;
                case 5: stored.Transpose(); break;
                case 6: stored.Rotate(270); break;
                case 7: stored.Transverse(); break;
                case 8: stored.Rotate(90); break;
            }
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Orientation, (ushort)o);
            stored.SetProfile(exif);
            // ImageMagick syncs the EXIF tag from this property when writing; the tag alone is overwritten.
            stored.Orientation = (ImageMagick.Orientation)o;
            stored.Quality = 95;
            string path = Path.Combine(outDir, $"orient_{o}.jpg");
            stored.Write(path, MagickFormat.Jpeg);

            var meDir = ImageMetadataReader.ReadMetadata(path).OfType<ExifIfd0Directory>().FirstOrDefault();
            int meOrient = meDir?.TryGetInt32(ExifDirectoryBase.TagOrientation, out int v) == true ? v : -1;

            using var read = new MagickImage(path);
            var rawOrient = read.Orientation;
            read.AutoOrient();
            bool size = read.Width == 60 && read.Height == 40;
            bool red = Dominant(read, 5, 5) == 'R', green = Dominant(read, 55, 5) == 'G', blue = Dominant(read, 5, 35) == 'B';
            bool ok = size && red && green && blue && meOrient == o;
            failures += ok ? 0 : 1;
            Console.WriteLine($"  {o}: magick={rawOrient}, metadataextractor={meOrient}, upright {read.Width}x{read.Height}, corners R{red} G{green} B{blue} -> {(ok ? "OK" : "FAIL")}");
        }
        return failures;
    }

    private static char Dominant(MagickImage img, int x, int y)
    {
        var c = img.GetPixels().GetPixel(x, y).ToColor()!;
        var (r, g, b) = (c.R, c.G, c.B);
        if (r > 2 * g && r > 2 * b) return 'R';
        if (g > 2 * r && g > 2 * b) return 'G';
        if (b > 2 * r && b > 2 * g) return 'B';
        return 'W';
    }

    private static int ColorConversion(string outDir)
    {
        Console.WriteLine("\n== ICC: Adobe RGB (wide-gamut stand-in for Display P3) -> sRGB");
        using var img = new MagickImage(new MagickColor(200 * 257, 100 * 257, 50 * 257), 16, 16);
        img.SetProfile(ColorProfiles.AdobeRGB1998);
        var before = img.GetPixels().GetPixel(8, 8).ToColor()!;
        img.TransformColorSpace(ColorProfiles.SRGB);
        var after = img.GetPixels().GetPixel(8, 8).ToColor()!;
        string desc = img.GetColorProfile()?.Description ?? "(none)";
        img.Write(Path.Combine(outDir, "srgb.jpg"), MagickFormat.Jpeg);
        bool ok = !before.Equals(after) && desc.Contains("sRGB", StringComparison.OrdinalIgnoreCase);
        Console.WriteLine($"  before {before} after {after}, profile now '{desc}' -> {(ok ? "OK" : "FAIL")}");
        return ok ? 0 : 1;
    }

    private static int JpegEncode(string outDir)
    {
        Console.WriteLine("\n== JPEG quality 95, 4:4:4, EXIF kept");
        using var img = Upright();
        img.Resize(600, 400);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Make, "SpikeCam");
        exif.SetValue(ExifTag.DateTimeOriginal, "2025:06:14 18:30:12");
        exif.SetValue(ExifTag.Orientation, (ushort)1);
        img.SetProfile(exif);
        img.SetProfile(ColorProfiles.SRGB);
        img.Quality = 95;
        img.Settings.SetDefine(MagickFormat.Jpeg, "sampling-factor", "4:4:4");
        string path = Path.Combine(outDir, "q95_444.jpg");
        img.Write(path, MagickFormat.Jpeg);

        var dirs = ImageMetadataReader.ReadMetadata(path);
        var jpeg = dirs.OfType<JpegDirectory>().First();
        var comps = Enumerable.Range(0, jpeg.GetNumberOfComponents()).Select(jpeg.GetComponent).ToList();
        bool all11 = comps.All(c => c!.HorizontalSamplingFactor == 1 && c.VerticalSamplingFactor == 1);
        string? dto = dirs.OfType<ExifSubIfdDirectory>().FirstOrDefault()?.GetDescription(ExifDirectoryBase.TagDateTimeOriginal);
        string? make = dirs.OfType<ExifIfd0Directory>().FirstOrDefault()?.GetDescription(ExifDirectoryBase.TagMake);
        string? icc = dirs.OfType<IccDirectory>().FirstOrDefault()?.GetDescription(IccDirectory.TagTagDesc);
        using var back = new MagickImage(path);
        bool ok = all11 && dto == "2025:06:14 18:30:12" && make == "SpikeCam" && back.Quality == 95 && icc is not null;
        Console.WriteLine($"  sampling {string.Join(",", comps.Select(c => $"{c!.HorizontalSamplingFactor}x{c.VerticalSamplingFactor}"))}, estimated quality {back.Quality}, DateTimeOriginal '{dto}', Make '{make}', ICC '{icc}' -> {(ok ? "OK" : "FAIL")}");
        return ok ? 0 : 1;
    }
}

internal static class RealImages
{
    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".heic", ".heif"];

    public static async Task<int> Run(string folder, string outDir, string modelPath, string? only)
    {
        Directory.CreateDirectory(outDir);
        var files = Directory.EnumerateFiles(folder).Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())).Where(f => only is null || Path.GetFileName(f).Contains(only, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        Console.WriteLine($"{files.Count} images; Windows FaceDetector supported: {FaceDetector.IsSupported}");

        using var ort = new YuNetOrt(modelPath);
        Console.WriteLine($"ORT model input: {string.Join(", ", ort.InputInfo)}; outputs: {string.Join(", ", ort.OutputNames)}");
        var winDetector = FaceDetector.IsSupported ? await FaceDetector.CreateAsync() : null;

        var meta = new StringBuilder("file;format;stored;orientation;upright;make;model;software;dateOriginal;offsetOriginal;icc;xmp;decodeMs\n");
        var faces = new StringBuilder("file;detector;ms;faces\n");
        string exportDir = Path.Combine(outDir, "export");
        Directory.CreateDirectory(exportDir);

        foreach (var file in files)
        {
            string name = Path.GetFileName(file).Normalize(NormalizationForm.FormC);
            try
            {
                var sw = Stopwatch.StartNew();
                using var img = new MagickImage(file);
                var stored = $"{img.Width}x{img.Height}";
                var orient = img.Orientation;
                img.AutoOrient();
                long decodeMs = sw.ElapsedMilliseconds;

                var dirs = ImageMetadataReader.ReadMetadata(file);
                var ifd0 = dirs.OfType<ExifIfd0Directory>().FirstOrDefault();
                var sub = dirs.OfType<ExifSubIfdDirectory>().FirstOrDefault();
                string icc = $"{dirs.OfType<IccDirectory>().FirstOrDefault()?.GetDescription(IccDirectory.TagTagDesc)} (magick: {img.GetColorProfile()?.Description ?? "null"})";
                bool xmp = dirs.Any(d => d.Name == "XMP");
                meta.AppendLine(string.Join(";", name, img.Format, stored, orient, $"{img.Width}x{img.Height}",
                    ifd0?.GetDescription(ExifDirectoryBase.TagMake), ifd0?.GetDescription(ExifDirectoryBase.TagModel),
                    ifd0?.GetDescription(ExifDirectoryBase.TagSoftware), sub?.GetDescription(ExifDirectoryBase.TagDateTimeOriginal),
                    sub?.GetDescription(ExifDirectoryBase.TagTimeZoneOriginal), icc, xmp, decodeMs));

                foreach (var (label, detect) in new (string, Func<MagickImage, List<Box>>)[]
                {
                    ("opencvsharp", i => YuNetTwoScales(i, (bgr, w, h) => DetectCv(modelPath, bgr, w, h))),
                    ("ort", i => YuNetTwoScales(i, ort.Detect)),
                })
                {
                    sw.Restart();
                    var boxes = detect(img);
                    faces.AppendLine($"{name};{label};{sw.ElapsedMilliseconds};{Format(boxes)}");
                }
                if (winDetector is not null)
                {
                    sw.Restart();
                    var boxes = await DetectWindows(winDetector, img);
                    faces.AppendLine($"{name};windows;{sw.ElapsedMilliseconds};{Format(boxes)}");
                }

                sw.Restart();
                ExportSample(img, Path.Combine(exportDir, Path.GetFileNameWithoutExtension(name) + ".jpg"));
                Console.WriteLine($"{name}: {img.Format} {stored} {orient} -> {img.Width}x{img.Height}, icc '{icc}', decode {decodeMs} ms, export {sw.ElapsedMilliseconds} ms");
            }
            catch (Exception e)
            {
                Console.WriteLine($"{name}: ERROR {e.GetType().Name}: {e.Message} @ {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("Program.cs"))?.Trim()}");
                meta.AppendLine($"{name};ERROR {e.Message}");
            }
        }
        await File.WriteAllTextAsync(Path.Combine(outDir, "metadata.csv"), meta.ToString(), new UTF8Encoding(true));
        await File.WriteAllTextAsync(Path.Combine(outDir, "faces_dotnet.csv"), faces.ToString(), new UTF8Encoding(true));
        Console.WriteLine($"written: {outDir}");
        return 0;
    }

    internal record struct Box(double X, double Y, double W, double H, double Score);

    private static string Format(List<Box> boxes) =>
        string.Join("|", boxes.Select(b => $"{b.X:0.#####},{b.Y:0.#####},{b.W:0.#####},{b.H:0.#####},{b.Score:0.###}"));

    private static byte[] Bgr(MagickImage img) => img.GetPixels().ToByteArray(PixelMapping.BGR)!;

    // As scripts/crop/crop23.py yunet_faces: longer side 1280 and 2560, never upscaled; boxes as fractions.
    private static List<Box> YuNetTwoScales(MagickImage img, Func<byte[], int, int, List<Box>> detect)
    {
        var found = new List<Box>();
        int W = (int)img.Width, H = (int)img.Height;
        foreach (int side in new[] { 1280, 2560 })
        {
            double s = Math.Min(1.0, side / (double)Math.Max(W, H));
            int w = Math.Max(1, (int)Math.Round(W * s)), h = Math.Max(1, (int)Math.Round(H * s));
            using var small = (MagickImage)img.Clone();
            small.FilterType = FilterType.Triangle;
            small.Resize(new MagickGeometry((uint)w, (uint)h) { IgnoreAspectRatio = true });
            foreach (var b in detect(Bgr(small), w, h))
            {
                found.Add(new Box(b.X / w, b.Y / h, b.W / w, b.H / h, b.Score));
            }
            if (s >= 1.0) break;
        }
        return found;
    }

    // OpenCvSharp exposes no setInputSize: a detector has to be created per input size.
    private static List<Box> DetectCv(string modelPath, byte[] bgr, int w, int h)
    {
        using var det = OpenCvSharp.FaceDetectorYN.Create(modelPath, "", new CvSize(w, h), 0.7f, 0.3f, 5000);
        using var mat = OpenCvSharp.Mat.FromPixelData(h, w, OpenCvSharp.MatType.CV_8UC3, bgr);
        using var res = new OpenCvSharp.Mat();
        det.Detect(mat, res);
        var list = new List<Box>();
        for (int i = 0; i < res.Rows; i++)
        {
            list.Add(new Box(res.At<float>(i, 0), res.At<float>(i, 1), res.At<float>(i, 2), res.At<float>(i, 3), res.At<float>(i, 14)));
        }
        return list;
    }

    // As scripts/crop/winfaces.ps1: grayscale, longer side <= 1600.
    private static async Task<List<Box>> DetectWindows(FaceDetector det, MagickImage img)
    {
        using var g = (MagickImage)img.Clone();
        double s = Math.Min(1.0, 1600.0 / Math.Max(g.Width, g.Height));
        g.Resize((uint)Math.Round(g.Width * s), (uint)Math.Round(g.Height * s));
        g.Grayscale();
        byte[] gray = g.GetPixels().ToByteArray("R")!;
        using var bmp = SoftwareBitmap.CreateCopyFromBuffer(
            System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(gray),
            BitmapPixelFormat.Gray8, (int)g.Width, (int)g.Height);
        var detected = await det.DetectFacesAsync(bmp);
        return detected.Select(f => new Box(f.FaceBox.X / (double)g.Width, f.FaceBox.Y / (double)g.Height,
            f.FaceBox.Width / (double)g.Width, f.FaceBox.Height / (double)g.Height, 1)).ToList();
    }

    // Centre 2:3 / 3:2 crop, sRGB, JPEG q95 4:4:4, EXIF kept with orientation 1.
    private static void ExportSample(MagickImage upright, string path)
    {
        using var img = (MagickImage)upright.Clone();
        bool portrait = img.Height > img.Width;
        double r = portrait ? 2.0 / 3 : 3.0 / 2;
        uint W = img.Width, H = img.Height;
        if (W / (double)H > r)
        {
            uint cw = (uint)Math.Round(H * r);
            img.Crop(new MagickGeometry((int)((W - cw) / 2), 0, cw, H));
        }
        else
        {
            uint ch = (uint)Math.Round(W / r);
            img.Crop(new MagickGeometry(0, (int)((H - ch) / 2), W, ch));
        }
        img.ResetPage();
        // Description is null for ICC v4 profiles (e.g. Apple's Display P3); unknown counts as "not sRGB".
        if (img.GetColorProfile() is { } p && !(p.Description ?? "").Contains("sRGB", StringComparison.OrdinalIgnoreCase))
        {
            img.TransformColorSpace(ColorProfiles.SRGB);
        }
        if (img.GetExifProfile() is { } exif)
        {
            exif.SetValue(ExifTag.Orientation, (ushort)1);
            img.SetProfile(exif);
        }
        img.Quality = 95;
        img.Settings.SetDefine(MagickFormat.Jpeg, "sampling-factor", "4:4:4");
        img.Write(path, MagickFormat.Jpeg);
    }
}

/// <summary>
/// YuNet (face_detection_yunet_2023mar.onnx) on ONNX Runtime, with the pre- and post-processing
/// of OpenCV's FaceDetectorYN ported: pad to a multiple of 32, BGR float NCHW without scaling,
/// decode strides 8/16/32, score = sqrt(cls * obj), threshold 0.7, NMS 0.3, top-k 5000.
/// </summary>
internal sealed class YuNetOrt : IDisposable
{
    private readonly InferenceSession _session;
    private static readonly int[] Strides = [8, 16, 32];

    public YuNetOrt(string modelPath)
    {
        _session = new InferenceSession(modelPath);
    }

    public IEnumerable<string> InputInfo => _session.InputMetadata.Select(kv => $"{kv.Key}[{string.Join(",", kv.Value.Dimensions)}]");

    public IEnumerable<string> OutputNames => _session.OutputMetadata.Keys;

    public List<RealImages.Box> Detect(byte[] bgr, int w, int h)
    {
        int pw = ((w - 1) / 32 + 1) * 32, ph = ((h - 1) / 32 + 1) * 32;
        var input = new DenseTensor<float>([1, 3, ph, pw]);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 3;
                input[0, 0, y, x] = bgr[i];
                input[0, 1, y, x] = bgr[i + 1];
                input[0, 2, y, x] = bgr[i + 2];
            }
        }
        string inputName = _session.InputMetadata.Keys.First();
        using var results = _session.Run([NamedOnnxValue.CreateFromTensor(inputName, input)]);
        var outputs = results.ToDictionary(r => r.Name, r => r.AsTensor<float>().ToArray());

        var candidates = new List<RealImages.Box>();
        foreach (int s in Strides)
        {
            int cols = pw / s, rows = ph / s;
            var cls = outputs[$"cls_{s}"]; var obj = outputs[$"obj_{s}"]; var bbox = outputs[$"bbox_{s}"];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int idx = r * cols + c;
                    double score = Math.Sqrt(Math.Clamp(cls[idx], 0, 1) * Math.Clamp(obj[idx], 0, 1));
                    if (score < 0.7) continue;
                    double cx = (c + bbox[idx * 4]) * s, cy = (r + bbox[idx * 4 + 1]) * s;
                    double bw = Math.Exp(bbox[idx * 4 + 2]) * s, bh = Math.Exp(bbox[idx * 4 + 3]) * s;
                    candidates.Add(new RealImages.Box(cx - bw / 2, cy - bh / 2, bw, bh, score));
                }
            }
        }
        return Nms(candidates, 0.3, 5000);
    }

    private static List<RealImages.Box> Nms(List<RealImages.Box> boxes, double threshold, int topK)
    {
        var kept = new List<RealImages.Box>();
        foreach (var b in boxes.OrderByDescending(b => b.Score).Take(topK))
        {
            if (kept.All(k => Iou(k, b) <= threshold)) kept.Add(b);
        }
        return kept;
    }

    private static double Iou(RealImages.Box a, RealImages.Box b)
    {
        double iw = Math.Max(0, Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X));
        double ih = Math.Max(0, Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y));
        double inter = iw * ih;
        return inter / (a.W * a.H + b.W * b.H - inter);
    }

    public void Dispose() => _session.Dispose();
}
