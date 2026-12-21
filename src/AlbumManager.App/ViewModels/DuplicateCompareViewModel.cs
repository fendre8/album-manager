using System.Collections.ObjectModel;
using System.Globalization;
using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Import;
using AlbumManager.Core.Localization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Planning;
using AlbumManager.Imaging.Thumbnails;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace AlbumManager.App.ViewModels;

/// <summary>
/// The duplicate comparison (#62, REQ-IMP-06): the copies of one group side by side with their
/// facts and the suggested keeper, and the decisions. It steps through a list of groups taken
/// when it was opened (all groups that needed a decision, or the groups of the grid); each
/// group shows its images as they are now, so an undo is shown at once.
/// </summary>
public sealed partial class DuplicateCompareViewModel : ObservableObject
{
    private readonly ProjectViewModel _project;
    private readonly ILocalizer _l;
    private readonly ThumbnailCache _thumbnails;
    private readonly List<IReadOnlyList<string>> _groups;
    private int _index;

    public DuplicateCompareViewModel(ProjectViewModel project, IReadOnlyList<IReadOnlyList<string>> groups, int index, ILocalizer localizer, ThumbnailCache thumbnails)
    {
        _project = project;
        _l = localizer;
        _thumbnails = thumbnails;
        _groups = [.. groups];
        _index = Math.Clamp(index, 0, Math.Max(0, _groups.Count - 1));
        _project.DuplicatesChanged += OnDuplicatesChanged;
        Load();
    }

    /// <summary>The open project, for the undo and redo buttons.</summary>
    public ProjectViewModel Project => _project;

    /// <summary>Stops following the project (the page is left).</summary>
    public void Detach() => _project.DuplicatesChanged -= OnDuplicatesChanged;

    /// <summary>Raised when another group (or another number of images) is shown: the page lays out the panels again.</summary>
    public event EventHandler? GroupChanged;

    public ObservableCollection<DuplicateMemberViewModel> Members { get; } = [];

    public bool HasGroup => Members.Count > 0;

    /// <summary>The files of the group shown.</summary>
    public IReadOnlyList<string> Files { get; private set; } = [];

    [ObservableProperty]
    public partial string Title { get; set; } = "";

    [ObservableProperty]
    public partial string KindText { get; set; } = "";

    /// <summary>What the group's state is: still open, or which copy is kept.</summary>
    [ObservableProperty]
    public partial string StateText { get; set; } = "";

    /// <summary>The result of the last decision, read out by screen readers.</summary>
    [ObservableProperty]
    public partial string Announcement { get; set; } = "";

    [ObservableProperty]
    public partial string KeepSuggestionText { get; set; } = "";

    public bool CanGoPrevious => _index > 0;

    public bool CanGoNext => _index < _groups.Count - 1;

    public bool CanDecide => Members.Count >= 2;

    /// <summary>The suggested keeper, or null.</summary>
    public DuplicateMemberViewModel? Suggested => Members.FirstOrDefault(m => m.IsSuggested);

    [RelayCommand]
    private void Previous()
    {
        if (CanGoPrevious)
        {
            _index--;
            Load();
        }
    }

    [RelayCommand]
    private void Next()
    {
        if (CanGoNext)
        {
            _index++;
            Load();
        }
    }

    /// <summary>Keeps the suggested copy and excludes the others.</summary>
    [RelayCommand]
    private void KeepSuggested()
    {
        if (Suggested is { } keeper)
        {
            Keep(keeper);
        }
    }

    /// <summary>Keeps <paramref name="member"/> and excludes the others; then the next group, if any.</summary>
    public void Keep(DuplicateMemberViewModel member)
    {
        if (!CanDecide)
        {
            return;
        }
        var files = Files;
        _project.KeepDuplicate(files, member.File);
        Announcement = _l.Format("Duplicates_KeptAnnouncement", member.Name, files.Count - 1);
        AdvanceAfterDecision();
    }

    /// <summary>Marks the group as not duplicates; then the next group, if any.</summary>
    [RelayCommand]
    private void NotDuplicates()
    {
        if (!CanDecide)
        {
            return;
        }
        _project.MarkNotDuplicates(Files);
        Announcement = _l.Get("Duplicates_NotDuplicatesAnnouncement");
        AdvanceAfterDecision();
    }

    // Reviewing many groups: a decision moves on. On the last group it stays, showing the result.
    private void AdvanceAfterDecision()
    {
        if (CanGoNext)
        {
            _index++;
        }
        Load();
    }

    // A decision, an undo or the analysis may have changed the groups or the exclusions.
    private void OnDuplicatesChanged(object? sender, EventArgs e) => Load(keepPreviews: true);

    private void Load(bool keepPreviews = false)
    {
        var project = _project.Project;
        var files = Current(project);
        bool sameFiles = files.SequenceEqual(Files, SourcePath.Comparer);
        Files = files;

        var members = DuplicateReview.Members(project, files);
        string? keeper = DuplicateReview.SuggestKeeper(members);
        if (sameFiles && keepPreviews && Members.Count == members.Count)
        {
            for (int i = 0; i < members.Count; i++)
            {
                Members[i].Update(members[i], members[i].File == keeper, project.Find(members[i].File)!);
            }
        }
        else
        {
            Members.Clear();
            for (int i = 0; i < members.Count; i++)
            {
                var vm = new DuplicateMemberViewModel(i + 1, _l, _thumbnails, project.SourceFolder);
                vm.Update(members[i], members[i].File == keeper, project.Find(members[i].File)!);
                Members.Add(vm);
            }
        }

        var group = files.Count > 0 ? _project.DuplicateGroupOf(files[0]) : null;
        Title = _groups.Count == 0 ? _l.Get("Duplicates_None") : _l.Format("Duplicates_Title", _index + 1, _groups.Count);
        KindText = group is null ? _l.Get("Duplicates_NotAGroup")
            : group.Kind == DuplicateKind.Identical ? _l.Get("Duplicates_KindIdentical")
            : _l.Format("Duplicates_KindSimilar", group.MaxDistance);
        int kept = Members.Count(m => !m.IsExcluded);
        StateText = Members.Count < 2 ? ""
            : kept == 1 ? _l.Format("Duplicates_StateKept", Members.First(m => !m.IsExcluded).Name)
            : kept == 0 ? _l.Get("Duplicates_StateNoneKept")
            : _l.Format("Duplicates_StateOpen", kept);
        KeepSuggestionText = Suggested is { } s ? _l.Format("Duplicates_KeepSuggested", s.Name) : _l.Get("Duplicates_KeepSuggestedNone");

        OnPropertyChanged(nameof(HasGroup));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(CanDecide));
        OnPropertyChanged(nameof(Suggested));
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        if (!(sameFiles && keepPreviews))
        {
            GroupChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // The group shown: the one the project has now for the first file still in it (a new
    // look-alike may have joined, a "not duplicates" may have split it), else the files taken
    // when the view was opened that are still in the project.
    private IReadOnlyList<string> Current(Project project)
    {
        if (_groups.Count == 0)
        {
            return [];
        }
        var taken = _groups[_index];
        foreach (string file in taken)
        {
            if (_project.DuplicateGroupOf(file) is { } now)
            {
                return now.Ids;
            }
        }
        return [.. taken.Where(f => project.Find(f) is { Status: ImageStatus.Present })];
    }
}

/// <summary>One copy in the duplicate comparison: its preview and its facts.</summary>
public sealed partial class DuplicateMemberViewModel : ObservableObject
{
    private readonly ILocalizer _l;
    private readonly ThumbnailCache _thumbnails;
    private readonly string _sourceFolder;
    private string? _previewKey;

    public DuplicateMemberViewModel(int number, ILocalizer localizer, ThumbnailCache thumbnails, string sourceFolder)
    {
        Number = number;
        _l = localizer;
        _thumbnails = thumbnails;
        _sourceFolder = sourceFolder;
    }

    /// <summary>1-based; the number key that keeps this copy.</summary>
    public int Number { get; }

    public string File { get; private set; } = "";

    public string Name => Path.GetFileName(File);

    public DuplicateMember Facts { get; private set; } = null!;

    [ObservableProperty]
    public partial ImageSource? Preview { get; set; }

    [ObservableProperty]
    public partial bool IsSuggested { get; set; }

    [ObservableProperty]
    public partial bool IsExcluded { get; set; }

    public string PixelSize => _l.Format("Duplicates_PixelSize", Facts.Width, Facts.Height, Math.Round(Facts.Pixels / 1_000_000.0, 1));

    public string FileSize => FormatBytes(Facts.FileSize);

    public string Format => Facts.Format.Length == 0 ? "–" : Facts.Format;

    public string Source => Facts.Category is { } c ? _l.Get($"Category_{c}") : "–";

    public string Date => Facts.Date.Date is { } d
        ? _l.Format("Duplicates_Date", NameRowViewModel.FormatDate(d), DescribeSource())
        : _l.Get("Naming_NoDate");

    public string Exif => _l.Get(Facts.HasExif ? "Duplicates_Yes" : "Duplicates_No");

    /// <summary>"Suggested", "Excluded", both, or nothing.</summary>
    public string Status => string.Join(" · ", new[]
    {
        IsSuggested ? _l.Get("Duplicates_Suggested") : null,
        IsExcluded ? _l.Get("Badge_Excluded") : _l.Get("Duplicates_Included"),
    }.OfType<string>());

    public string KeepText => _l.Format("Duplicates_KeepThis", Number);

    /// <summary>Everything a screen reader needs about this copy, in one name.</summary>
    public string AccessibleName => _l.Format("Duplicates_MemberName", Number, Name, Status, PixelSize, FileSize, Format, Source, Date, Exif);

    public string KeepAccessibleName => _l.Format("Duplicates_KeepThisName", Name);

    /// <summary>The long side to decode: the image's own up to 4096 px, so details can be compared when zoomed.</summary>
    public int PreviewLongSide => Math.Clamp(Math.Max(Facts.Width, Facts.Height), ThumbnailCache.PreviewLongSide, 4096);

    public void Update(DuplicateMember facts, bool suggested, ProjectImage image)
    {
        File = facts.File;
        Facts = facts;
        IsSuggested = suggested;
        IsExcluded = facts.IsExcluded;
        OnPropertyChanged(string.Empty);
        string key = $"{image.Identity.Size}|{image.Identity.ModifiedUtc.UtcTicks}|{image.Edits.Rotation}";
        if (key != _previewKey)
        {
            _previewKey = key;
            _ = LoadPreviewAsync(image, key);
        }
    }

    private async Task LoadPreviewAsync(ProjectImage image, string key)
    {
        string full = Path.Combine(_sourceFolder, image.File.Replace('/', Path.DirectorySeparatorChar));
        string? path = await _thumbnails.GetAsync(full, image.Identity, image.Edits.Rotation, longSide: PreviewLongSide);
        if (path is not null && _previewKey == key)
        {
            Preview = new BitmapImage(new Uri(path));
        }
    }

    private string DescribeSource() => Facts.Date.Source switch
    {
        Core.Naming.DateSource.FileName => _l.Format("DateSource_FileName", Facts.Date.Detail),
        var s => _l.Get($"DateSource_{s}"),
    };

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1024 * 1024 => (bytes / 1024.0 / 1024.0).ToString("0.0", CultureInfo.CurrentCulture) + " MB",
        >= 1024 => (bytes / 1024.0).ToString("0", CultureInfo.CurrentCulture) + " KB",
        _ => bytes.ToString(CultureInfo.CurrentCulture) + " B",
    };
}
