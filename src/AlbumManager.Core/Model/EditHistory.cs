using AlbumManager.Core.Import;

namespace AlbumManager.Core.Model;

/// <summary>What a manual edit changed (shown in the undo and redo tooltips).</summary>
public enum EditKind
{
    Crop,
    Rotation,
    Fit,
    Reset,
    Exclusion,
    Date,
    Name,
    ClockOffset,
    ExportProfile,
    OutputFolder,

    /// <summary>A decision in the duplicate comparison (#62): which copy to keep, or "not duplicates".</summary>
    Duplicates,
}

/// <summary>
/// One manual edit, as the edits of the images it changed before and after it, and the
/// project settings when it changed them. Only manual decisions are kept: undoing never
/// touches the analysis, which keeps arriving while the user works.
/// </summary>
/// <param name="Kind">What was changed.</param>
/// <param name="Before">The changed images' edits before, by file.</param>
/// <param name="After">The same images' edits after.</param>
/// <param name="SettingsBefore">The settings before, when the edit changed them.</param>
/// <param name="SettingsAfter">The settings after, when the edit changed them.</param>
/// <param name="At">When the edit was made (the last change of a merged edit).</param>
/// <param name="NotDuplicatesBefore">The "not duplicates" groups before, when the edit changed them (#62).</param>
/// <param name="NotDuplicatesAfter">The same after.</param>
public sealed record ProjectEdit(
    EditKind Kind,
    IReadOnlyDictionary<string, ImageEdits> Before,
    IReadOnlyDictionary<string, ImageEdits> After,
    ProjectSettings? SettingsBefore,
    ProjectSettings? SettingsAfter,
    DateTimeOffset At,
    IReadOnlyList<IReadOnlyList<string>>? NotDuplicatesBefore = null,
    IReadOnlyList<IReadOnlyList<string>>? NotDuplicatesAfter = null)
{
    /// <summary>The changed images, in file order: those whose edits changed, and those marked or unmarked as not duplicates.</summary>
    public IReadOnlyList<string> Files => [.. Before.Keys.Concat(ChangedNotDuplicates()).Distinct(SourcePath.Comparer).Order(SourcePath.Comparer)];

    internal bool IsEmpty => Before.Count == 0 && SettingsBefore is null && NotDuplicatesBefore is null;

    private IEnumerable<string> ChangedNotDuplicates()
    {
        if (NotDuplicatesBefore is null || NotDuplicatesAfter is null)
        {
            return [];
        }
        var before = NotDuplicatesBefore.Select(Key).ToHashSet();
        var after = NotDuplicatesAfter.Select(Key).ToHashSet();
        return NotDuplicatesBefore.Where(g => !after.Contains(Key(g)))
            .Concat(NotDuplicatesAfter.Where(g => !before.Contains(Key(g))))
            .SelectMany(g => g);
    }

    private static string Key(IReadOnlyList<string> group) => string.Join('\n', group);
}

/// <summary>
/// Undo and redo of manual edits (REQ-PRJ-05). Each edit is recorded as the difference
/// between the project before and after it; undo puts the edits of those images back, redo
/// applies them again. A new edit clears the redo list. Repeated crop changes of one image
/// in quick succession (keyboard nudges) merge into one step. The history lives as long as
/// the open project; it is not saved.
/// </summary>
public sealed class EditHistory
{
    /// <summary>How many steps are kept; the oldest go first.</summary>
    public const int Capacity = 200;

    /// <summary>Crop changes of one image closer together than this are one step.</summary>
    public static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1);

    private readonly LinkedList<ProjectEdit> _undo = new();
    private readonly Stack<ProjectEdit> _redo = new();

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>The step <see cref="Undo"/> would revert.</summary>
    public ProjectEdit? NextUndo => _undo.Last?.Value;

    /// <summary>The step <see cref="Redo"/> would apply.</summary>
    public ProjectEdit? NextRedo => _redo.Count > 0 ? _redo.Peek() : null;

    /// <summary>
    /// Records the change from <paramref name="before"/> to <paramref name="after"/>; nothing
    /// is recorded when no edit or setting changed.
    /// </summary>
    /// <returns>Whether a step was recorded or merged.</returns>
    public bool Record(Project before, Project after, EditKind kind, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var edit = Diff(before, after, kind, now);
        if (edit.IsEmpty)
        {
            return false;
        }
        _redo.Clear();

        if (_undo.Last?.Value is { } last && CanMerge(last, edit))
        {
            var merged = last with { After = edit.After, At = now };
            _undo.RemoveLast();
            // A nudge back to where it started is no step at all.
            if (!SameEdits(merged.Before, merged.After))
            {
                _undo.AddLast(merged);
            }
            return true;
        }

        _undo.AddLast(edit);
        while (_undo.Count > Capacity)
        {
            _undo.RemoveFirst();
        }
        return true;
    }

    /// <summary>Reverts the last step on <paramref name="current"/>; null when there is nothing to undo.</summary>
    public Project? Undo(Project current, out ProjectEdit? edit)
    {
        ArgumentNullException.ThrowIfNull(current);
        edit = _undo.Last?.Value;
        if (edit is null)
        {
            return null;
        }
        _undo.RemoveLast();
        _redo.Push(edit);
        return Apply(current, edit.Before, edit.SettingsBefore, edit.NotDuplicatesBefore);
    }

    /// <summary>Applies the last undone step again; null when there is nothing to redo.</summary>
    public Project? Redo(Project current, out ProjectEdit? edit)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (_redo.Count == 0)
        {
            edit = null;
            return null;
        }
        edit = _redo.Pop();
        _undo.AddLast(edit);
        return Apply(current, edit.After, edit.SettingsAfter, edit.NotDuplicatesAfter);
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    private static Project Apply(Project project, IReadOnlyDictionary<string, ImageEdits> edits, ProjectSettings? settings, IReadOnlyList<IReadOnlyList<string>>? notDuplicates)
    {
        var images = project.Images.Select(i => edits.TryGetValue(i.File, out var e) ? i with { Edits = e } : i).ToList();
        return project with { Images = images, Settings = settings ?? project.Settings, NotDuplicateGroups = notDuplicates ?? project.NotDuplicateGroups };
    }

    private static ProjectEdit Diff(Project before, Project after, EditKind kind, DateTimeOffset now)
    {
        var old = new Dictionary<string, ImageEdits>(SourcePath.Comparer);
        var @new = new Dictionary<string, ImageEdits>(SourcePath.Comparer);
        var previous = before.Images.ToDictionary(i => i.File, i => i.Edits, SourcePath.Comparer);
        foreach (var image in after.Images)
        {
            if (previous.TryGetValue(image.File, out var was) && !ReferenceEquals(was, image.Edits) && was != image.Edits)
            {
                old[image.File] = was;
                @new[image.File] = image.Edits;
            }
        }
        bool settings = !ReferenceEquals(before.Settings, after.Settings) && !SameSettings(before.Settings, after.Settings);
        bool notDuplicates = !ReferenceEquals(before.NotDuplicateGroups, after.NotDuplicateGroups)
            && !before.NotDuplicateGroups.SequenceEqual(after.NotDuplicateGroups, GroupComparer.Instance);
        return new ProjectEdit(kind, old, @new, settings ? before.Settings : null, settings ? after.Settings : null, now,
            notDuplicates ? before.NotDuplicateGroups : null, notDuplicates ? after.NotDuplicateGroups : null);
    }

    private static bool CanMerge(ProjectEdit last, ProjectEdit next) =>
        last.Kind == EditKind.Crop && next.Kind == EditKind.Crop
        && last.SettingsBefore is null && next.SettingsBefore is null
        && last.NotDuplicatesBefore is null && next.NotDuplicatesBefore is null
        && last.Before.Count == 1 && next.Before.Count == 1
        && SourcePath.Comparer.Equals(last.Before.Keys.First(), next.Before.Keys.First())
        && next.At - last.At <= MergeWindow;

    private static bool SameEdits(IReadOnlyDictionary<string, ImageEdits> a, IReadOnlyDictionary<string, ImageEdits> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var other) && other == kv.Value);

    // ProjectSettings holds collections, which records compare by reference.
    private static bool SameSettings(ProjectSettings a, ProjectSettings b) =>
        a with { DatePatterns = NoPatterns, ClockOffsets = NoOffsets } == b with { DatePatterns = NoPatterns, ClockOffsets = NoOffsets }
        && a.DatePatterns.SequenceEqual(b.DatePatterns)
        && a.ClockOffsets.Count == b.ClockOffsets.Count
        && a.ClockOffsets.All(kv => b.ClockOffsets.TryGetValue(kv.Key, out var v) && v == kv.Value);

    private static readonly IReadOnlyList<DatePattern> NoPatterns = [];

    private static readonly IReadOnlyDictionary<string, TimeSpan> NoOffsets = new Dictionary<string, TimeSpan>();

    private sealed class GroupComparer : IEqualityComparer<IReadOnlyList<string>>
    {
        public static GroupComparer Instance { get; } = new();

        public bool Equals(IReadOnlyList<string>? x, IReadOnlyList<string>? y) =>
            ReferenceEquals(x, y) || (x is not null && y is not null && x.SequenceEqual(y, SourcePath.Comparer));

        public int GetHashCode(IReadOnlyList<string> obj) => obj.Count;
    }
}
