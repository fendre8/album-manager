namespace AlbumManager.Core.Duplicates;

/// <summary>
/// Groups of images the user said are not duplicates (#62): no two members of one entry are
/// linked by <see cref="DuplicateFinder"/>, so the hint does not come back. A new image that
/// looks like one of them still makes a new group.
/// </summary>
public sealed class NotDuplicates
{
    private readonly Dictionary<string, List<int>> _entriesOf;

    /// <param name="entries">The groups, as the project stores them.</param>
    /// <param name="comparer">How ids compare (e.g. <c>SourcePath.Comparer</c>); ordinal by default.</param>
    public NotDuplicates(IEnumerable<IReadOnlyCollection<string>> entries, IEqualityComparer<string>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entriesOf = new Dictionary<string, List<int>>(comparer ?? StringComparer.Ordinal);
        int index = 0;
        foreach (var entry in entries)
        {
            foreach (string id in entry.Distinct(_entriesOf.Comparer))
            {
                if (!_entriesOf.TryGetValue(id, out var list))
                {
                    _entriesOf[id] = list = [];
                }
                list.Add(index);
            }
            index++;
        }
    }

    /// <summary>Whether the user separated <paramref name="a"/> and <paramref name="b"/>.</summary>
    public bool Separates(string a, string b)
    {
        if (!_entriesOf.TryGetValue(a, out var x) || !_entriesOf.TryGetValue(b, out var y) || _entriesOf.Comparer.Equals(a, b))
        {
            return false;
        }
        // Each list is short (an image is rarely in more than one entry).
        return x.Any(y.Contains);
    }
}
