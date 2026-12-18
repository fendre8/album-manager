using System.Collections.ObjectModel;
using System.Globalization;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Localization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Naming;
using AlbumManager.Core.Planning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlbumManager.App.ViewModels;

/// <summary>What the naming list shows.</summary>
public enum NamingFilter
{
    All,
    Undated,
    Manual,
    Problems,
}

/// <summary>
/// The naming view (#19, REQ-NAME-02..05): every exported image with its planned name, date
/// and date source; dates typed for undated images, camera clock offsets and manual names.
/// Changes go through the project, which saves them; the names are planned again after each.
/// </summary>
public sealed partial class NamingViewModel : ObservableObject
{
    private readonly ProjectViewModel _project;
    private readonly ILocalizer _l;
    private readonly Dictionary<string, NameRowViewModel> _rows = new(SourcePath.Comparer);
    private IReadOnlyList<NameRowViewModel> _selection = [];

    public NamingViewModel(ProjectViewModel project, ILocalizer localizer)
    {
        _project = project;
        _l = localizer;
        Filters = [.. Enum.GetValues<NamingFilter>().Select(f => new FilterChoice<NamingFilter>(f, _l.Get($"NamingFilter_{f}")))];
        SelectedFilter = Filters[0];
        _project.EditsRestored += OnEditsRestored;
        Refresh();
    }

    public string Title => _project.Title;

    /// <summary>The open project, for the undo and redo buttons.</summary>
    public ProjectViewModel Project => _project;

    /// <summary>Stops following undo and redo (the page is left).</summary>
    public void Detach() => _project.EditsRestored -= OnEditsRestored;

    private void OnEditsRestored(object? sender, EventArgs e) => Refresh();

    /// <summary>The rows that pass the filter, in file order.</summary>
    public ObservableCollection<NameRowViewModel> Rows { get; } = [];

    public ObservableCollection<CameraClockViewModel> Cameras { get; } = [];

    public IReadOnlyList<FilterChoice<NamingFilter>> Filters { get; }

    [ObservableProperty]
    public partial FilterChoice<NamingFilter> SelectedFilter { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    [ObservableProperty]
    public partial string ShownCount { get; set; } = "";

    [ObservableProperty]
    public partial string? UndatedMessage { get; set; }

    public bool HasUndatedMessage => UndatedMessage is not null;

    public bool HasCameras => Cameras.Count > 0;

    public string CamerasHeader => _l.Format("Naming_CamerasHeader", Cameras.Count);

    partial void OnSelectedFilterChanged(FilterChoice<NamingFilter> value) => ApplyFilter();

    partial void OnUndatedMessageChanged(string? value) => OnPropertyChanged(nameof(HasUndatedMessage));

    // ---- The editor of the selected rows ----

    public bool HasSelection => _selection.Count > 0;

    public bool IsSingle => _selection.Count == 1;

    [ObservableProperty]
    public partial string SelectionTitle { get; set; } = "";

    [ObservableProperty]
    public partial string SelectionDetail { get; set; } = "";

    /// <summary>The day typed (a CalendarDatePicker value).</summary>
    [ObservableProperty]
    public partial DateTimeOffset? EditDay { get; set; }

    [ObservableProperty]
    public partial string EditTime { get; set; } = "";

    [ObservableProperty]
    public partial string? DateError { get; set; }

    [ObservableProperty]
    public partial string? SuggestionText { get; set; }

    [ObservableProperty]
    public partial bool HasManualDate { get; set; }

    [ObservableProperty]
    public partial string EditName { get; set; } = "";

    [ObservableProperty]
    public partial string NamePlaceholder { get; set; } = "";

    /// <summary>The name the typed text gives, or why it cannot be used.</summary>
    [ObservableProperty]
    public partial string? NameMessage { get; set; }

    [ObservableProperty]
    public partial bool IsNameValid { get; set; } = true;

    [ObservableProperty]
    public partial bool HasManualName { get; set; }

    public bool HasDateError => DateError is not null;

    public bool HasSuggestion => SuggestionText is not null;

    public bool HasNameMessage => NameMessage is not null;

    partial void OnDateErrorChanged(string? value) => OnPropertyChanged(nameof(HasDateError));

    partial void OnSuggestionTextChanged(string? value) => OnPropertyChanged(nameof(HasSuggestion));

    partial void OnNameMessageChanged(string? value) => OnPropertyChanged(nameof(HasNameMessage));

    partial void OnEditNameChanged(string value) => CheckName();

    /// <summary>Called by the page when the list selection changes.</summary>
    public void Select(IReadOnlyList<NameRowViewModel> rows)
    {
        _selection = rows;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsSingle));
        LoadEditor();
    }

    /// <summary>Sets the typed date on every selected image (a day alone gives _000000).</summary>
    [RelayCommand]
    private void SetDate()
    {
        if (!HasSelection)
        {
            return;
        }
        if (EditDay is not { } day)
        {
            DateError = _l.Get("Naming_DateMissing");
            return;
        }
        if (!ManualDate.TryCreate(DateOnly.FromDateTime(day.Date), EditTime, out var date))
        {
            DateError = _l.Get("Naming_TimeInvalid");
            return;
        }
        DateError = null;
        _project.UpdateNaming(_selection.Select(r => r.File), EditKind.Date, i => i.Edits with { Date = date });
        Refresh();
    }

    /// <summary>Uses the file modification time of every selected undated image as its date (never done without asking, REQ-NAME-04).</summary>
    [RelayCommand]
    private void UseSuggestion()
    {
        var suggested = _selection
            .Where(r => r.Row.Date.Suggestion is not null && !r.Row.Date.HasDate)
            .ToDictionary(r => r.File, r => ManualDate.FromSuggestion(r.Row.Date.Suggestion!.Value), SourcePath.Comparer);
        if (suggested.Count == 0)
        {
            return;
        }
        _project.UpdateNaming(suggested.Keys, EditKind.Date, i => i.Edits with { Date = suggested[i.File] });
        Refresh();
    }

    /// <summary>Drops the manual dates of the selected images: the automatic date applies again.</summary>
    [RelayCommand]
    private void ClearDate()
    {
        DateError = null;
        _project.UpdateNaming(_selection.Select(r => r.File), EditKind.Date, i => i.Edits with { Date = null });
        Refresh();
    }

    [RelayCommand]
    private void SetName()
    {
        if (!IsSingle)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(EditName))
        {
            ClearName();
            return;
        }
        CheckName();
        if (!IsNameValid)
        {
            return;
        }
        string name = EditName.Trim();
        _project.UpdateNaming([_selection[0].File], EditKind.Name, i => i.Edits with { Name = name });
        Refresh();
    }

    [RelayCommand]
    private void ClearName()
    {
        if (!IsSingle)
        {
            return;
        }
        _project.UpdateNaming([_selection[0].File], EditKind.Name, i => i.Edits with { Name = null });
        Refresh();
    }

    /// <summary>Plans the names again and updates the rows, the cameras and the editor.</summary>
    public void Refresh()
    {
        var project = _project.Project;
        var plan = ProjectNaming.Plan(project);
        var seen = new HashSet<string>(SourcePath.Comparer);
        foreach (var row in plan)
        {
            seen.Add(row.File);
            if (_rows.TryGetValue(row.File, out var vm))
            {
                vm.Update(row, project.Find(row.File)?.Edits.Name);
            }
            else
            {
                _rows[row.File] = new NameRowViewModel(row, project.Find(row.File)?.Edits.Name, _l);
            }
        }
        foreach (string gone in _rows.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _rows.Remove(gone);
        }

        int undated = plan.Count(r => !r.Date.HasDate);
        int manual = plan.Count(r => r.Date.Source == DateSource.Manual || r.Name.Kind == NameKind.Manual);
        int problems = plan.Count(r => !r.Name.IsValid);
        Summary = _l.Format("Naming_Summary", plan.Count, undated, manual, problems);
        UndatedMessage = undated == 0 ? null
            : _l.Format(project.Settings.Undated == UndatedPolicy.Exclude ? "Naming_UndatedExcluded" : "Naming_UndatedKept", undated);

        RefreshCameras();
        ApplyFilter();
        _selection = _selection.Where(r => _rows.ContainsKey(r.File)).Select(r => _rows[r.File]).ToList();
        LoadEditor();
    }

    private void RefreshCameras()
    {
        var cameras = ProjectNaming.Cameras(_project.Project);
        if (!cameras.Select(c => c.Key).SequenceEqual(Cameras.Select(c => c.Key)))
        {
            Cameras.Clear();
            foreach (var camera in cameras)
            {
                Cameras.Add(new CameraClockViewModel(camera, _l, ApplyClockOffset));
            }
            OnPropertyChanged(nameof(HasCameras));
            OnPropertyChanged(nameof(CamerasHeader));
        }
        else
        {
            for (int i = 0; i < cameras.Count; i++)
            {
                Cameras[i].Update(cameras[i]);
            }
        }
    }

    private void ApplyClockOffset(string camera, TimeSpan offset)
    {
        _project.UpdateSettings(EditKind.ClockOffset, s => s.WithClockOffset(camera, offset));
        Refresh();
    }

    private void ApplyFilter()
    {
        var filter = SelectedFilter?.Value ?? NamingFilter.All;
        var shown = _rows.Values.Where(r => r.Matches(filter)).OrderBy(r => r.File, SourcePath.Comparer).ToList();
        // Rebuilding only when the set changed keeps the list's scroll position and selection.
        if (!shown.SequenceEqual(Rows))
        {
            Rows.Clear();
            foreach (var row in shown)
            {
                Rows.Add(row);
            }
        }
        ShownCount = _l.Format("Project_Shown", Rows.Count, _rows.Count);
    }

    private void LoadEditor()
    {
        DateError = null;
        if (_selection.Count == 0)
        {
            SelectionTitle = "";
            SelectionDetail = "";
            SuggestionText = null;
            EditName = "";
            NameMessage = null;
            return;
        }

        var dates = _selection.Select(r => r.Row.Date.Date).ToList();
        var first = dates[0];
        if (_selection.Count == 1)
        {
            var row = _selection[0];
            SelectionTitle = row.File;
            SelectionDetail = row.IsUndated ? row.SourceText : _l.Format("Naming_SelectionDetail", row.DateText, row.SourceText);
        }
        else
        {
            SelectionTitle = _l.Format("Naming_SelectionCount", _selection.Count);
            SelectionDetail = "";
        }

        // The typed fields start from the common date, so a small fix is a small edit.
        bool same = first is not null && dates.All(d => d is not null && d.Local == first.Local && d.Precision == first.Precision);
        // Midnight in the local zone, so the picker shows the same day wherever the user is.
        EditDay = same ? new DateTimeOffset(first!.Local.Date, TimeZoneInfo.Local.GetUtcOffset(first.Local.Date)) : null;
        EditTime = same ? ManualDate.TimeText(first!) : "";
        HasManualDate = _selection.Any(r => r.Row.Date.Source == DateSource.Manual);

        var suggestions = _selection.Where(r => !r.Row.Date.HasDate && r.Row.Date.Suggestion is not null).ToList();
        SuggestionText = suggestions.Count switch
        {
            0 => null,
            1 when _selection.Count == 1 => _l.Format("Naming_Suggestion", ManualDate.FromSuggestion(suggestions[0].Row.Date.Suggestion!.Value)),
            _ => _l.Format("Naming_SuggestionMany", suggestions.Count),
        };

        if (_selection.Count == 1)
        {
            var row = _selection[0];
            HasManualName = row.ManualName is not null;
            NamePlaceholder = row.Row.Name.Kind == NameKind.Manual ? "" : row.Row.Name.OutputName ?? "";
            EditName = row.ManualName ?? "";
            CheckName();
        }
        else
        {
            HasManualName = false;
            NamePlaceholder = "";
            EditName = "";
            NameMessage = null;
            IsNameValid = true;
        }
    }

    // Live check while typing: the name the text gives, or why it is refused.
    private void CheckName()
    {
        if (_selection.Count != 1 || string.IsNullOrWhiteSpace(EditName))
        {
            NameMessage = null;
            IsNameValid = true;
            return;
        }
        var result = ProjectNaming.Check(_project.Project, _selection[0].File, EditName);
        IsNameValid = result is { IsValid: true };
        NameMessage = result is null ? null
            : result.IsValid ? _l.Format("Naming_NamePreview", result.OutputName)
            : NameRowViewModel.DescribeProblem(_l, result);
    }
}

/// <summary>One exported image in the naming list.</summary>
public sealed partial class NameRowViewModel : ObservableObject
{
    private readonly ILocalizer _l;

    public NameRowViewModel(NameRow row, string? manualName, ILocalizer localizer)
    {
        _l = localizer;
        File = row.File;
        Row = row;
        Update(row, manualName);
    }

    public string File { get; }

    public NameRow Row { get; private set; }

    /// <summary>The name as the user typed it (no extension added), or null.</summary>
    public string? ManualName { get; private set; }

    [ObservableProperty]
    public partial string PlannedName { get; set; } = "";

    [ObservableProperty]
    public partial string DateText { get; set; } = "";

    [ObservableProperty]
    public partial string SourceText { get; set; } = "";

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial bool IsUndated { get; set; }

    [ObservableProperty]
    public partial bool IsManualName { get; set; }

    [ObservableProperty]
    public partial bool IsManualDate { get; set; }

    public bool HasProblem => Problem is not null;

    partial void OnProblemChanged(string? value) => OnPropertyChanged(nameof(HasProblem));

    public void Update(NameRow row, string? manualName)
    {
        Row = row;
        ManualName = manualName;
        var name = row.Name;
        PlannedName = name.Kind == NameKind.Excluded ? _l.Get("Naming_NameExcluded") : name.OutputName ?? "";
        Problem = name.IsValid ? null : DescribeProblem(_l, name);
        DateText = row.Date.Date is { } d ? FormatDate(d) : _l.Get("Naming_NoDate");
        SourceText = DescribeSource(row.Date);
        IsUndated = !row.Date.HasDate;
        IsManualName = name.Kind == NameKind.Manual;
        IsManualDate = row.Date.Source == DateSource.Manual;
    }

    public bool Matches(NamingFilter filter) => filter switch
    {
        NamingFilter.Undated => IsUndated,
        NamingFilter.Manual => IsManualDate || IsManualName,
        NamingFilter.Problems => HasProblem,
        _ => true,
    };

    /// <summary>The local wall-clock time to its precision (the names use it; the zone is not shown).</summary>
    public static string FormatDate(CaptureDate date) =>
        date.Local.ToString(date.Precision switch
        {
            DatePrecision.Day => "yyyy-MM-dd",
            DatePrecision.Minute => "yyyy-MM-dd HH:mm",
            _ => "yyyy-MM-dd HH:mm:ss",
        }, CultureInfo.InvariantCulture);

    private string DescribeSource(ResolvedDate date)
    {
        string source = date.Source switch
        {
            DateSource.FileName => _l.Format("DateSource_FileName", date.Detail),
            _ => _l.Get($"DateSource_{date.Source}"),
        };
        return date.ClockOffset is { } offset ? _l.Format("Naming_ClockApplied", source, ClockOffsetText.Format(offset)) : source;
    }

    public static string DescribeProblem(ILocalizer l, NameResult name) =>
        name.ConflictsWith is { } other ? l.Format("NameProblem_Conflict", other) : l.Get($"NameProblem_{name.Problem}");
}

/// <summary>A camera's clock correction, edited as text (REQ-NAME-03).</summary>
public sealed partial class CameraClockViewModel : ObservableObject
{
    private readonly ILocalizer _l;
    private readonly Action<string, TimeSpan> _apply;
    private TimeSpan _offset;

    public CameraClockViewModel(CameraClock camera, ILocalizer localizer, Action<string, TimeSpan> apply)
    {
        _l = localizer;
        _apply = apply;
        Key = camera.Key;
        Update(camera);
    }

    public string Key { get; }

    [ObservableProperty]
    public partial string ImagesText { get; set; } = "";

    [ObservableProperty]
    public partial string OffsetText { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; set; }

    public bool HasError => Error is not null;

    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));

    public void Update(CameraClock camera)
    {
        _offset = camera.Offset;
        ImagesText = _l.Format("Naming_CameraImages", camera.Images);
        OffsetText = ClockOffsetText.Format(camera.Offset);
        Error = null;
    }

    /// <summary>Applies the typed correction (Enter or leaving the box); a bad text is reported, not stored.</summary>
    public void Commit()
    {
        if (!ClockOffsetText.TryParse(OffsetText, out var offset))
        {
            Error = _l.Get("Naming_OffsetInvalid");
            return;
        }
        Error = null;
        if (offset != _offset)
        {
            _apply(Key, offset);
        }
        else
        {
            OffsetText = ClockOffsetText.Format(offset);
        }
    }
}
