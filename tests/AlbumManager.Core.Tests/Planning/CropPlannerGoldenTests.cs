using System.Globalization;
using AlbumManager.Core.Faces;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

/// <summary>
/// Every row of tests/fixtures/golden/crop-golden.csv: the reference plan_crop's answer for a
/// synthetic input. The reference crops squares as portraits and expects portraits ('allo').
/// </summary>
public class CropPlannerGoldenTests
{
    private static readonly CropSettings Reference = new()
    {
        SquareAsLandscape = false,
        Expected = ExpectedOrientation.Portrait,
    };

    private static readonly Dictionary<string, CropFlags> FlagNames = new()
    {
        ["rossz tajolas"] = CropFlags.WrongOrientation,
        ["kezi"] = CropFlags.Manual,
        ["nincs arc"] = CropFlags.NoFace,
        ["nem fer bele minden fo arc"] = CropFlags.MainFacesDontFit,
        ["arc a vagas szelen"] = CropFlags.FaceAtEdge,
    };

    [Fact]
    public void Every_golden_row_is_reproduced()
    {
        string[] lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "fixtures", "golden", "crop-golden.csv"));
        Assert.True(lines.Length > 1000, "golden file looks truncated");

        var mismatches = new List<string>();
        foreach (var (line, number) in lines.Skip(1).Select((l, i) => (l, i + 2)))
        {
            string[] c = line.Split(';');
            int width = Int(c[0]), height = Int(c[1]);
            var expected = new CropPlan(
                new CropRect(Int(c[4]), Int(c[5]), Int(c[6]), Int(c[7])),
                c[8] switch { "oldalt" => CropAxis.Sideways, "fent/lent" => CropAxis.TopBottom, _ => CropAxis.None },
                c[9].Length == 0 ? CropFlags.None : c[9].Split('|').Aggregate(CropFlags.None, (f, n) => f | FlagNames[n]));

            var actual = c[3].Length > 0
                ? CropPlanner.PlanAtPosition(width, height, double.Parse(c[3], CultureInfo.InvariantCulture), Reference)
                : CropPlanner.Plan(width, height, ParseFaces(c[2]), Reference);

            if (actual != expected)
            {
                mismatches.Add($"line {number}: expected {expected}, got {actual}");
            }
        }

        Assert.True(mismatches.Count == 0, $"{mismatches.Count} of {lines.Length - 1} rows differ:\n" + string.Join('\n', mismatches.Take(20)));
    }

    private static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);

    private static List<FaceBox> ParseFaces(string s) =>
        s.Length == 0
            ? []
            : s.Split('|')
                .Select(f => f.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray())
                .Select(v => new FaceBox(v[0], v[1], v[2], v[3], v[4], FaceSource.YuNet))
                .ToList();
}
