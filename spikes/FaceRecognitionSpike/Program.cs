// Throw-away experiment for ADR-0009; see README.md.
//   embed    <photoFolder> <outDir> <sface.onnx>   every face's landmarks and embeddings (parity check)
//   evaluate <labelledFolder> <sface.onnx> [largest|score|1280|2560]   totals only, nothing is written
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Faces;
using FaceRecognitionSpike;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = System.Text.Encoding.UTF8;
string[] extensions = [".jpg", ".jpeg", ".png", ".heic", ".heif"];
var reader = new MagickImageReader();
using var detector = new LandmarkDetector(YuNetFaceDetector.DefaultModelPath);

switch (args)
{
    case ["embed", var folder, var outDir, var model]:
        Embed(folder, outDir, model);
        return 0;
    case ["evaluate", var folder, var model]:
        Evaluate(folder, model, "largest");
        return 0;
    case ["evaluate", var folder, var model, var choice]:
        Evaluate(folder, model, choice);
        return 0;
    default:
        Console.Error.WriteLine("usage: embed <photoFolder> <outDir> <sface.onnx> | evaluate <labelledFolder> <sface.onnx> [largest|score|1280|2560]");
        return 1;
}

IEnumerable<string> Photos(string folder) =>
    Directory.EnumerateFiles(folder).Where(f => extensions.Contains(Path.GetExtension(f).ToLowerInvariant())).Order(StringComparer.Ordinal);

void Embed(string folder, string outDir, string model)
{
    using var recognizer = new Recognizer(model);
    var rows = new List<object>();
    var embedMs = new List<double>();
    foreach (string file in Photos(folder))
    {
        var read = reader.Decode(file);
        if (!read.Succeeded)
        {
            Console.WriteLine($"skipped: {read.Error}");
            continue;
        }
        using var image = read.Value!;
        byte[] bgr = image.ToBgr24();
        foreach (var face in detector.Detect(image))
        {
            byte[] plain = Recognizer.Align(bgr, image.Width, image.Height, face.Landmarks, smooth: false);
            recognizer.Embed(plain); // warm-up, not measured
            for (int i = 0; i < 5; i++)
            {
                long start = Stopwatch.GetTimestamp();
                recognizer.Embed(plain);
                embedMs.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            byte[] smooth = Recognizer.Align(bgr, image.Width, image.Height, face.Landmarks, smooth: true);
            rows.Add(new
            {
                file = Path.GetFileName(file),
                box = new[] { face.X, face.Y, face.W, face.H, face.Score },
                landmarks = face.Landmarks,
                embedding = recognizer.Embed(plain),
                smooth = recognizer.Embed(smooth),
            });
        }
    }
    Directory.CreateDirectory(outDir);
    File.WriteAllText(Path.Combine(outDir, "faces.json"), JsonSerializer.Serialize(rows));
    embedMs.Sort();
    Console.WriteLine($"{rows.Count} faces; embedding: median {embedMs[embedMs.Count / 2]:0.0} ms, 95 % {embedMs[(int)(embedMs.Count * 0.95)]:0.0} ms");
}

void Evaluate(string folder, string model, string choice)
{
    using var recognizer = new Recognizer(model);
    var samples = new List<Sample>();
    var tags = new Dictionary<int, string[]>();
    int person = 0, noFace = 0, unclear = 0, unreadable = 0;
    // people.csv: <subfolder>;<tag>,<tag>
    var tagLines = Lines(folder, "people.csv", 2).ToDictionary(l => l[0], l => l[1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    // faces.csv: <subfolder>/<file>;<session>;<x>;<y>, the centre of the person's face in fractions
    var marks = Lines(folder, "faces.csv", 4).ToDictionary(l => l[0], l => (Session: l[1], X: double.Parse(l[2]), Y: double.Parse(l[3])));
    foreach (string dir in Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal))
    {
        person++;
        string name = Path.GetFileName(dir);
        if (tagLines.TryGetValue(name, out var t))
        {
            tags[person] = t;
        }
        foreach (string file in Photos(dir))
        {
            var read = reader.Decode(file);
            if (!read.Succeeded)
            {
                unreadable++;
                continue;
            }
            using var image = read.Value!;
            var faces = detector.Detect(image, choice);
            bool marked = marks.TryGetValue($"{name}/{Path.GetFileName(file)}", out var mark);
            if (marked)
            {
                double x = mark.X * image.Width, y = mark.Y * image.Height;
                faces = faces.Where(f => x > f.X && x < f.X + f.W && y > f.Y && y < f.Y + f.H).ToList();
            }
            if (faces.Count == 0)
            {
                noFace++;
                continue;
            }
            // Without a mark the folder names one person: take the largest face only if it clearly stands out.
            if (!marked && faces.Count > 1 && faces[0].Area < 2 * faces[1].Area)
            {
                unclear++;
                continue;
            }
            byte[] aligned = Recognizer.Align(image.ToBgr24(), image.Width, image.Height, faces[0].Landmarks, smooth: true);
            samples.Add(new Sample(person, marked ? mark.Session : null, recognizer.Embed(aligned)));
        }
    }
    Console.WriteLine($"box choice: {choice}; left out: {noFace} without the face, {unclear} with no clear main face, {unreadable} unreadable");
    Evaluation.Report(samples, tags);
}

IEnumerable<string[]> Lines(string folder, string name, int columns)
{
    string path = Path.Combine(folder, name);
    return File.Exists(path)
        ? File.ReadAllLines(path).Select(l => l.Split(';', StringSplitOptions.TrimEntries)).Where(l => l.Length == columns)
        : [];
}
