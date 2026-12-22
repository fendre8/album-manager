namespace FaceRecognitionSpike;

/// <summary>One labelled face; <paramref name="Person"/> is a number, never a name.
/// Photos of one <paramref name="Session"/> were taken on the same occasion.</summary>
internal sealed record Sample(int Person, string? Session, float[] Embedding);

/// <summary>The measures of README.md. Only totals leave this class.</summary>
internal static class Evaluation
{
    public static double Cosine(float[] a, float[] b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++)
        {
            sum += a[i] * b[i];
        }
        return sum;
    }

    /// <summary>Average-linkage groups: the two closest are joined while their mean similarity reaches the threshold.</summary>
    public static int[] Group(IReadOnlyList<Sample> samples, double threshold)
    {
        int n = samples.Count;
        var sum = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                sum[i, j] = Cosine(samples[i].Embedding, samples[j].Embedding);
            }
        }
        int[] group = Enumerable.Range(0, n).ToArray();
        int[] size = Enumerable.Repeat(1, n).ToArray();
        var active = Enumerable.Range(0, n).ToList();
        while (active.Count > 1)
        {
            (int A, int B, double S) best = (-1, -1, double.NegativeInfinity);
            for (int i = 0; i < active.Count; i++)
            {
                for (int j = i + 1; j < active.Count; j++)
                {
                    int a = active[i], b = active[j];
                    double s = sum[a, b] / (size[a] * size[b]);
                    if (s > best.S)
                    {
                        best = (a, b, s);
                    }
                }
            }
            if (best.S < threshold)
            {
                break;
            }
            foreach (int k in active)
            {
                sum[best.A, k] += sum[best.B, k];
                sum[k, best.A] = sum[best.A, k];
            }
            size[best.A] += size[best.B];
            for (int i = 0; i < n; i++)
            {
                group[i] = group[i] == best.B ? best.A : group[i];
            }
            active.Remove(best.B);
        }
        return group;
    }

    /// <summary>Pair precision and recall of the groups against the labels.</summary>
    public static (double Precision, double Recall) PairScores(IReadOnlyList<Sample> samples, int[] group)
    {
        long together = 0, right = 0, same = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            for (int j = i + 1; j < samples.Count; j++)
            {
                bool person = samples[i].Person == samples[j].Person, grouped = group[i] == group[j];
                same += person ? 1 : 0;
                together += grouped ? 1 : 0;
                right += person && grouped ? 1 : 0;
            }
        }
        return (right / (double)together, right / (double)same);
    }

    /// <summary>
    /// 3 confirmed faces per person, each person in turn left out as the stranger; a face gets
    /// the name with the best mean similarity if that reaches the threshold.
    /// </summary>
    public static (double Right, double Named, double Strangers) NameTest(IReadOnlyList<Sample> samples, double threshold, int rounds = 20)
    {
        var random = new Random(1);
        var people = samples.GroupBy(s => s.Person).Where(g => g.Count() > 3).Select(g => g.ToArray()).ToList();
        long named = 0, right = 0, known = 0, strangers = 0, strangersNamed = 0;
        for (int round = 0; round < rounds; round++)
        {
            var split = people.Select(p =>
            {
                var shuffled = p.ToArray();
                random.Shuffle(shuffled);
                return (Confirmed: shuffled[..3], Others: shuffled[3..]);
            }).ToList();
            for (int left = 0; left < split.Count; left++)
            {
                var gallery = split.Where((_, i) => i != left).Select(s => s.Confirmed).ToList();
                if (gallery.Count == 0)
                {
                    continue;
                }
                foreach (var face in split.SelectMany(s => s.Others))
                {
                    var best = gallery.Select(g => (g[0].Person, S: g.Average(c => Cosine(c.Embedding, face.Embedding)))).MaxBy(x => x.S);
                    bool isNamed = best.S >= threshold;
                    if (face.Person == split[left].Confirmed[0].Person)
                    {
                        strangers++;
                        strangersNamed += isNamed ? 1 : 0;
                    }
                    else
                    {
                        known++;
                        named += isNamed ? 1 : 0;
                        right += isNamed && best.Person == face.Person ? 1 : 0;
                    }
                }
            }
        }
        return (right / (double)named, named / (double)known, strangersNamed / (double)strangers);
    }

    /// <summary>Similarities of all pairs that meet the condition, ascending.</summary>
    private static double[] Pairs(IReadOnlyList<Sample> samples, Func<Sample, Sample, bool> condition) =>
        [.. samples.SelectMany((a, i) => samples.Skip(i + 1).Where(b => condition(a, b)).Select(b => Cosine(a.Embedding, b.Embedding))).Order()];

    private static void Spread(string label, double[] s)
    {
        if (s.Length > 0)
        {
            double At(double q) => s[(int)(q * (s.Length - 1))];
            Console.WriteLine($"{label}: {s.Length} pairs; min {s[0]:0.00}, 5 % {At(0.05):0.00}, median {At(0.5):0.00}, 95 % {At(0.95):0.00}, max {s[^1]:0.00}; at 0.363 or more: {s.Count(v => v >= 0.363) / (double)s.Length:P1}");
        }
    }

    public static void Report(IReadOnlyList<Sample> samples, IReadOnlyDictionary<int, string[]> tags)
    {
        bool Related(Sample a, Sample b) => a.Person != b.Person && tags.TryGetValue(a.Person, out var x) && tags.TryGetValue(b.Person, out var y) && x.Intersect(y).Any();

        Console.WriteLine($"{samples.Count} faces, {samples.Select(s => s.Person).Distinct().Count()} people: {string.Join(", ", samples.GroupBy(s => s.Person).Select(g => $"P{g.Key} {g.Count()}"))}");
        Spread("same person, same session", Pairs(samples, (a, b) => a.Person == b.Person && a.Session is not null && a.Session == b.Session));
        Spread("same person, other session", Pairs(samples, (a, b) => a.Person == b.Person && (a.Session is null || a.Session != b.Session)));
        Spread("different people, same tag", Pairs(samples, Related));
        Spread("different people, no common tag", Pairs(samples, (a, b) => a.Person != b.Person && !Related(a, b)));
        Table(samples);
        foreach (var tagged in tags.SelectMany(t => t.Value.Select(tag => (tag, t.Key))).GroupBy(t => t.tag, t => t.Key))
        {
            // One person per tag stays, so the difference shows what the related people cost.
            var others = tagged.Skip(1).ToHashSet();
            Console.WriteLine($"\nwith only one person tagged '{tagged.Key}':");
            Table([.. samples.Where(s => !others.Contains(s.Person))]);
        }
    }

    private static void Table(IReadOnlyList<Sample> samples)
    {
        Console.WriteLine("threshold | group precision | group recall | right names | known faces named | strangers named");
        foreach (double t in new[] { 0.25, 0.30, 0.363, 0.40, 0.45, 0.50, 0.55, 0.60 })
        {
            var (p, r) = PairScores(samples, Group(samples, t));
            var (right, named, strangers) = NameTest(samples, t);
            Console.WriteLine($"{t:0.000} | {p:P1} | {r:P1} | {right:P1} | {named:P1} | {strangers:P1}");
        }
    }
}
