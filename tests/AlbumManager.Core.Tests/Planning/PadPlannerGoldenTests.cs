using System.Globalization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;

namespace AlbumManager.Core.Tests.Planning;

/// <summary>
/// The rows of tests/fixtures/golden/pad-golden.csv and trim-golden.csv: the reference pad23.py
/// and trim23.py on generated inputs. The reference pads squares as landscape, like the default.
/// </summary>
public class PadPlannerGoldenTests
{
    private static string[] Rows(string name)
    {
        string[] lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "fixtures", "golden", name));
        Assert.True(lines.Length > 100, $"{name} looks truncated");
        return lines[1..];
    }

    private static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);

    [Fact]
    public void Every_pad_row_is_reproduced()
    {
        var mismatches = new List<string>();
        foreach (string row in Rows("pad-golden.csv"))
        {
            int[] c = row.Split(';').Select(Int).ToArray();
            var plan = PadPlanner.Plan(c[0], c[1]);
            var expected = new PadPlan(c[2], c[3], c[4], c[5], new CropRect(0, 0, c[2], c[3]));
            if (plan != expected)
            {
                mismatches.Add($"{c[0]}×{c[1]}: expected {expected}, got {plan}");
            }
        }
        Assert.True(mismatches.Count == 0, $"{mismatches.Count} rows differ:\n" + string.Join('\n', mismatches.Take(20)));
    }

    [Fact]
    public void Every_trim_row_is_reproduced()
    {
        var mismatches = new List<string>();
        foreach (string row in Rows("trim-golden.csv"))
        {
            string[] c = row.Split(';');
            int w = Int(c[0]), h = Int(c[1]);
            byte[] bgr = Draw(w, h, c[2]);
            var pad = PadPlanner.Plan(w, h);
            var content = PadPlanner.FindContent(pad, bgr, w, h);
            var trimmed = PadPlanner.Trim(pad, bgr, w, h);

            string expectedContent = c[5];
            string actualContent = content is { } b ? $"{b.X},{b.Y},{b.Right},{b.Bottom}" : "";
            int[] win = c[6].Split(',').Select(Int).ToArray();
            // The reference reports the computed window even when it equals the canvas.
            var expectedWindow = c[7] == "trim" ? new CropRect(win[0], win[1], win[2] - win[0], win[3] - win[1]) : new CropRect(0, 0, pad.CanvasWidth, pad.CanvasHeight);

            if ((pad.CanvasWidth, pad.CanvasHeight) != (Int(c[3]), Int(c[4])) || actualContent != expectedContent
                || trimmed.Window != expectedWindow || trimmed.IsTrimmed != (c[7] == "trim"))
            {
                mismatches.Add($"{w}×{h} [{c[2]}]: expected content {expectedContent} window {expectedWindow} {c[7]}, got content {actualContent} window {trimmed.Window} trimmed={trimmed.IsTrimmed}");
            }
        }
        Assert.True(mismatches.Count == 0, $"{mismatches.Count} rows differ:\n" + string.Join('\n', mismatches.Take(20)));
    }

    // Black, then each "x0,y0,x1,y1,v" filled with RGB (v, v / 2, 0), as the generator draws.
    internal static byte[] Draw(int w, int h, string shapes)
    {
        byte[] bgr = new byte[w * h * 3];
        foreach (string shape in shapes.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int[] s = shape.Split(',').Select(Int).ToArray();
            for (int y = s[1]; y < s[3]; y++)
            {
                for (int x = s[0]; x < s[2]; x++)
                {
                    int i = ((y * w) + x) * 3;
                    (bgr[i], bgr[i + 1], bgr[i + 2]) = (0, (byte)(s[4] / 2), (byte)s[4]);
                }
            }
        }
        return bgr;
    }
}
