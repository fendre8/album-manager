using AlbumManager.Core.Imaging;
using AlbumManager.Core.Naming;

namespace AlbumManager.Core.Tests.Naming;

/// <summary>
/// tests/fixtures/golden/naming-golden.csv: 300 synthetic folders planned by the reference
/// scripts/rename/plan.py with the name regex (\d{8})_(\d{6}). Every name must be reproduced.
/// </summary>
public class NamePlannerGoldenTests
{
    private static readonly NamingSettings Reference = new()
    {
        UserPatterns = [new FileNamePattern("plan.py", @"(\d{8})_(\d{6})")],
        UseBuiltInPatterns = false,
    };

    [Fact]
    public void Every_golden_scenario_is_reproduced()
    {
        string[] lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "fixtures", "golden", "naming-golden.csv"));
        Assert.True(lines.Length > 1000, "golden file looks truncated");

        var mismatches = new List<string>();
        foreach (var scenario in lines.Skip(1).Select(l => l.Split(';')).GroupBy(c => c[0]))
        {
            var rows = scenario.ToList();
            var requests = rows.Select(c =>
            {
                var meta = new ImageMetadata { Format = "JPEG", StoredWidth = 1, StoredHeight = 1, DateTimeOriginal = CaptureDate.FromExif(c[2]) };
                var date = DateResolver.Resolve(c[1], meta, settings: Reference);
                return new NameRequest(c[1], c[1], Path.GetExtension(c[1]).ToLowerInvariant(), date);
            }).ToList();

            var results = NamePlanner.Plan(requests);

            for (int i = 0; i < rows.Count; i++)
            {
                string expectedSource = rows[i][4] switch { "filename" => "FileName", "exif" => "ExifOriginal", _ => "None" };
                if (results[i].OutputName != rows[i][3] || requests[i].Date.Source.ToString() != expectedSource)
                {
                    mismatches.Add($"scenario {scenario.Key}: {rows[i][1]} → expected {rows[i][3]} ({expectedSource}), got {results[i].OutputName} ({requests[i].Date.Source})");
                }
            }
        }

        Assert.True(mismatches.Count == 0, $"{mismatches.Count} names differ:\n" + string.Join('\n', mismatches.Take(20)));
    }
}
