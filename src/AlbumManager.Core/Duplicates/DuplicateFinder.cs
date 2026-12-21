namespace AlbumManager.Core.Duplicates;

/// <summary>Why images were grouped.</summary>
public enum DuplicateKind
{
    /// <summary>Byte-identical files (same SHA-256).</summary>
    Identical,

    /// <summary>The same picture in different files, e.g. a Messenger re-compression of a camera photo.</summary>
    Similar,
}

/// <summary>What the finder needs to know about one image.</summary>
/// <param name="Id">The image's key, e.g. its relative path.</param>
/// <param name="Sha256">File hash, if computed.</param>
/// <param name="Hash">Perceptual hash, if computed.</param>
public sealed record DuplicateCandidate(string Id, string? Sha256, PerceptualHash? Hash);

/// <summary>A group of two or more images that are probably the same picture. Only a hint (REQ-IMP-06).</summary>
/// <param name="Kind"><see cref="DuplicateKind.Identical"/> if every member has the same SHA-256.</param>
/// <param name="Ids">Members in input order.</param>
/// <param name="MaxDistance">Largest perceptual distance between members (0 for identical files).</param>
public sealed record DuplicateGroup(DuplicateKind Kind, IReadOnlyList<string> Ids, int MaxDistance);

/// <summary>Groups images that are byte-identical or look the same.</summary>
public static class DuplicateFinder
{
    /// <summary>
    /// The default for <see cref="Find"/>: at most this many of the 64 bits may differ. Tuned on
    /// re-encoded, resized and slightly edited copies (distance 0–4, a 10 % crop 10) versus
    /// different pictures (around 32; the closest different real photos were 12 apart); see
    /// docs/ARCHITECTURE.md.
    /// </summary>
    public const int DefaultThreshold = 10;

    /// <summary>
    /// Groups the candidates. Two images are linked when their SHA-256 are equal or their
    /// perceptual distance is at most <paramref name="threshold"/>; groups are the connected
    /// sets, so A~B and B~C put A, B and C together. Groups come in input order of their first
    /// member. Pairs the user marked as different (<paramref name="notDuplicates"/>) are never
    /// linked directly.
    /// </summary>
    public static IReadOnlyList<DuplicateGroup> Find(IReadOnlyList<DuplicateCandidate> candidates, int threshold = DefaultThreshold, NotDuplicates? notDuplicates = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentOutOfRangeException.ThrowIfNegative(threshold);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(threshold, 64);

        int n = candidates.Count;
        int[] parent = Enumerable.Range(0, n).ToArray();

        bool Separate(int i, int j) => notDuplicates is not null && notDuplicates.Separates(candidates[i].Id, candidates[j].Id);

        var bySha = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < n; i++)
        {
            if (candidates[i].Sha256 is { } sha)
            {
                if (!bySha.TryGetValue(sha, out var same))
                {
                    bySha[sha] = same = [];
                }
                // Every earlier copy, not only the first: the user may have separated some pairs.
                foreach (int j in same)
                {
                    if (!Separate(j, i))
                    {
                        Union(parent, j, i);
                    }
                }
                same.Add(i);
            }
        }

        // O(n²) popcounts: a few million per second, fine for the folders this app sees.
        for (int i = 0; i < n; i++)
        {
            if (candidates[i].Hash is not { } a)
            {
                continue;
            }
            for (int j = i + 1; j < n; j++)
            {
                if (candidates[j].Hash is { } b && a.DistanceTo(b) <= threshold && !Separate(i, j))
                {
                    Union(parent, i, j);
                }
            }
        }

        return Enumerable.Range(0, n)
            .GroupBy(i => Root(parent, i))
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Min())
            .Select(g => ToGroup(g.Order().Select(i => candidates[i]).ToList()))
            .ToList();
    }

    private static DuplicateGroup ToGroup(List<DuplicateCandidate> members)
    {
        bool identical = members[0].Sha256 is { } sha
            && members.All(m => string.Equals(m.Sha256, sha, StringComparison.OrdinalIgnoreCase));
        int max = 0;
        for (int i = 0; i < members.Count; i++)
        {
            for (int j = i + 1; j < members.Count; j++)
            {
                if (members[i].Hash is { } a && members[j].Hash is { } b)
                {
                    max = Math.Max(max, a.DistanceTo(b));
                }
            }
        }
        return new DuplicateGroup(identical ? DuplicateKind.Identical : DuplicateKind.Similar, members.Select(m => m.Id).ToList(), identical ? 0 : max);
    }

    private static int Root(int[] parent, int i)
    {
        while (parent[i] != i)
        {
            parent[i] = parent[parent[i]];
            i = parent[i];
        }
        return i;
    }

    private static void Union(int[] parent, int a, int b)
    {
        int ra = Root(parent, a), rb = Root(parent, b);
        if (ra != rb)
        {
            parent[Math.Max(ra, rb)] = Math.Min(ra, rb);
        }
    }
}
