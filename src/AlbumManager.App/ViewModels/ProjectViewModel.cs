using System.Collections.ObjectModel;
using AlbumManager.App.Services;
using AlbumManager.Core.Duplicates;
using AlbumManager.Core.Export;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Localization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Persistence;
using AlbumManager.Core.Planning;
using AlbumManager.Imaging.Analysis;
using AlbumManager.Imaging.Projects;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;

namespace AlbumManager.App.ViewModels;

/// <summary>A file that cannot be read, with the reason.</summary>
public sealed record ProblemRow(string File, string Problem);

/// <summary>
/// An open project: its images, the background analysis (REQ-IMP-08) and saving the results.
/// All state changes happen on the UI thread; the analysis posts its results here.
/// </summary>
public sealed partial class ProjectViewModel : ObservableObject
{
    private const int SaveEvery = 10;

    private readonly AppServices _services;
    private readonly ILocalizer _l;
    private readonly DispatcherQueue _dispatcher;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly EditHistory _history = new();
    private readonly Dictionary<string, ImageTileViewModel> _tiles = new(SourcePath.Comparer);
    private CancellationTokenSource? _analysisCancel;
    private Task _analysisTask = Task.CompletedTask;
    private Project _project;
    private int _unsaved;
    private string? _cancelledStatus;

    public ProjectViewModel(AppServices services, OpenedProject opened)
    {
        _services = services;
        _l = services.Localizer;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _project = opened.Project;
        FilePath = opened.FilePath;
        Title = Path.GetFileName(_project.SourceFolder);
        RescanMessage = DescribeRescan(opened.Rescan, opened.Existed);

        Filters = [.. Enum.GetValues<ReviewFilter>().Select(f => new FilterChoice<ReviewFilter>(f, _l.Get($"Filter_{f}")))];
        Categories =
        [
            new FilterChoice<SourceCategory?>(null, _l.Get("Category_All")),
            .. Enum.GetValues<SourceCategory>().Select(c => new FilterChoice<SourceCategory?>(c, _l.Get($"Category_{c}"))),
        ];
        SelectedFilter = Filters[0];
        SelectedCategory = Categories[0];
        ShowFaces = services.SettingsStore.Load().ShowFaces;
        BuildTiles();
    }

    public string FilePath { get; }

    public string Title { get; }

    public string SourceFolder => _project.SourceFolder;

    public Project Project => _project;

    /// <summary>The tiles that pass the filters, in file order.</summary>
    public ObservableCollection<ImageTileViewModel> Tiles { get; } = [];

    /// <summary>The image the crop editor showed last, so the grid can select it on the way back.</summary>
    public string? LastEditedFile { get; set; }

    public ObservableCollection<ProblemRow> Problems { get; } = [];

    public IReadOnlyList<FilterChoice<ReviewFilter>> Filters { get; }

    public IReadOnlyList<FilterChoice<SourceCategory?>> Categories { get; }

    [ObservableProperty]
    public partial FilterChoice<ReviewFilter> SelectedFilter { get; set; }

    [ObservableProperty]
    public partial FilterChoice<SourceCategory?> SelectedCategory { get; set; }

    [ObservableProperty]
    public partial bool ShowFaces { get; set; }

    [ObservableProperty]
    public partial string ShownCount { get; set; } = "";

    partial void OnSelectedFilterChanged(FilterChoice<ReviewFilter> value) => ApplyFilter();

    partial void OnSelectedCategoryChanged(FilterChoice<SourceCategory?> value) => ApplyFilter();

    partial void OnShowFacesChanged(bool value)
    {
        foreach (var tile in _tiles.Values)
        {
            tile.ShowFaces = value;
        }
        // Remembered for the next project and the next start (a user setting, not a project one).
        if (_services.SettingsStore.Load().ShowFaces != value)
        {
            _services.SettingsStore.Update(s => s with { ShowFaces = value });
        }
    }

    /// <summary>The tile of an image, if it is shown in the project.</summary>
    public ImageTileViewModel? TileOf(string file) => _tiles.GetValueOrDefault(file);

    /// <summary>Changes one image's edits (crop editor), re-plans its tile and saves.</summary>
    public void UpdateEdits(string file, EditKind kind, Func<ProjectImage, ImageEdits> change)
    {
        Commit(kind, p => p.WithImage(file, i => i with { Edits = change(i) }));
        RefreshTiles([file]);
        UpdateStatus();
    }

    /// <summary>
    /// Changes the dates or names of images (naming view) and saves. The undated hints of the
    /// grid are planned again, since a date decides them.
    /// </summary>
    public void UpdateNaming(IEnumerable<string> files, EditKind kind, Func<ProjectImage, ImageEdits> change)
    {
        Commit(kind, p =>
        {
            foreach (string file in files)
            {
                p = p.WithImage(file, i => i with { Edits = change(i) });
            }
            return p;
        });
        RefreshTiles([], hints: true);
        ApplyFilter();
    }

    /// <summary>Changes the project settings (e.g. a camera clock offset), re-plans every tile and saves.</summary>
    public void UpdateSettings(EditKind kind, Func<ProjectSettings, ProjectSettings> change)
    {
        Commit(kind, p => p with { Settings = change(p.Settings) });
        RefreshTiles([], hints: true);
        ApplyFilter();
    }

    /// <summary>
    /// Copies an export profile into the project (REQ-EXP-01): the crops are planned for its
    /// ratio and the resolution warning uses its print size. With <paramref name="resetManualCrops"/>
    /// the manual crops it would refit go back to automatic. One undo step; saved.
    /// </summary>
    public void ApplyExportProfile(ExportProfile profile, bool resetManualCrops)
    {
        Commit(EditKind.ExportProfile, p => ExportProfileChange.Apply(p, profile, resetManualCrops));
        RefreshTiles([], hints: true);
        ApplyFilter();
        UpdateStatus();
        EditsRestored?.Invoke(this, EventArgs.Empty);
    }

    // ---- Undo and redo (REQ-PRJ-05) ----

    /// <summary>Raised after an undo or redo changed edits, so open views show them.</summary>
    public event EventHandler? EditsRestored;

    public bool CanUndo => _history.CanUndo;

    public bool CanRedo => _history.CanRedo;

    /// <summary>"Undo: crop – apollo_03.jpg (Ctrl+Z)", for the button's tooltip.</summary>
    public string UndoText => _history.NextUndo is { } e ? _l.Format("Undo_Tooltip", Describe(e)) : _l.Get("Undo_Nothing");

    public string RedoText => _history.NextRedo is { } e ? _l.Format("Redo_Tooltip", Describe(e)) : _l.Get("Redo_Nothing");

    [RelayCommand(CanExecute = nameof(CanUndo))]
    public void Undo() => Restore(_history.Undo(_project, out _));

    [RelayCommand(CanExecute = nameof(CanRedo))]
    public void Redo() => Restore(_history.Redo(_project, out _));

    // Every manual edit goes through here: recorded for undo, then saved.
    private void Commit(EditKind kind, Func<Project, Project> change)
    {
        var before = _project;
        _project = change(before);
        if (_history.Record(before, _project, kind, DateTimeOffset.Now))
        {
            HistoryChanged();
        }
        _ = SaveAsync();
    }

    private void Restore(Project? project)
    {
        if (project is null)
        {
            return;
        }
        _project = project;
        RefreshTiles([], hints: true);
        ApplyFilter();
        UpdateStatus();
        HistoryChanged();
        _ = SaveAsync();
        EditsRestored?.Invoke(this, EventArgs.Empty);
    }

    private void HistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoText));
        OnPropertyChanged(nameof(RedoText));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    private string Describe(ProjectEdit edit)
    {
        string what = _l.Get($"EditKind_{edit.Kind}");
        var files = edit.Files;
        return files.Count switch
        {
            0 => what,
            1 => _l.Format("Edit_OneImage", what, files[0]),
            _ => _l.Format("Edit_Images", what, files.Count),
        };
    }

    // ---- Batch actions on the grid's selection (#61) ----

    /// <summary>"3 selected", or empty without a selection.</summary>
    [ObservableProperty]
    public partial string SelectionText { get; set; } = "";

    /// <summary>What the last batch action could not do (e.g. images without a date to shift).</summary>
    [ObservableProperty]
    public partial string? BatchMessage { get; set; }

    [ObservableProperty]
    public partial bool HasBatchMessage { get; set; }

    partial void OnBatchMessageChanged(string? value) => HasBatchMessage = value is not null;

    /// <summary>The images the grid had selected, for the naming view to select them again.</summary>
    public IReadOnlyList<string>? NamingSelection { get; set; }

    /// <summary>Called by the grid when its selection changes.</summary>
    public void SetSelection(int count) =>
        SelectionText = count == 0 ? "" : _l.Format("Review_SelectedCount", count);

    /// <summary>
    /// Excludes the images from the export, or includes them again if all of them are
    /// excluded already (REQ-PRJ-04). One undo step; saved right away.
    /// </summary>
    public void ToggleExcluded(IReadOnlyList<ImageTileViewModel> tiles) =>
        Batch(tiles, EditKind.Exclusion, BatchEditing.ToggleExcluded);

    /// <summary>Crop or pad for every image (REQ-CROP-05); pad uses the export profile's colour.</summary>
    public void SetFit(IReadOnlyList<ImageTileViewModel> tiles, FitMode fit) =>
        Batch(tiles, EditKind.Fit, (p, files) => BatchEditing.SetFit(p, files, fit));

    /// <summary>Back to the automatic crop and fit (REQ-CROP-07).</summary>
    public void ResetCrop(IReadOnlyList<ImageTileViewModel> tiles) =>
        Batch(tiles, EditKind.Reset, BatchEditing.ResetCrop);

    /// <summary>A quarter turn of every image (90 = right, -90 = left).</summary>
    public void Rotate(IReadOnlyList<ImageTileViewModel> tiles, int quarterTurnDegrees) =>
        Batch(tiles, EditKind.Rotation, (p, files) => BatchEditing.Rotate(p, files, quarterTurnDegrees));

    /// <summary>The same manual date on every image (REQ-NAME-04).</summary>
    public void SetDate(IReadOnlyList<ImageTileViewModel> tiles, CaptureDate date) =>
        Batch(tiles, EditKind.Date, (p, files) => BatchEditing.SetDate(p, files, date), hints: true);

    /// <summary>Moves the date of every image by <paramref name="offset"/>; images without a date are reported, not changed.</summary>
    public void ShiftDates(IReadOnlyList<ImageTileViewModel> tiles, TimeSpan offset)
    {
        int undated = 0;
        Batch(tiles, EditKind.Date, (p, files) => BatchEditing.ShiftDates(p, files, offset, out undated), hints: true);
        BatchMessage = undated == 0 ? null : _l.Format("BatchShift_Undated", undated);
    }

    /// <summary>The date the images share (manual or automatic), to start the date dialog from; null if they differ.</summary>
    public CaptureDate? CommonDate(IReadOnlyList<ImageTileViewModel> tiles)
    {
        var naming = _project.Settings.ToNamingSettings(out _);
        var dates = tiles.Select(t => ProjectNaming.Resolve(t.Image, naming).Date).Distinct().ToList();
        return dates.Count == 1 ? dates[0] : null;
    }

    // One batch action is one undo step and one save, however many images it touches.
    private void Batch(IReadOnlyList<ImageTileViewModel> tiles, EditKind kind, Func<Project, IReadOnlyCollection<string>, Project> change, bool hints = false)
    {
        if (tiles.Count == 0)
        {
            return;
        }
        BatchMessage = null;
        var files = tiles.Select(t => t.File).ToList();
        Commit(kind, p => change(p, files));
        // A date decides the undated hints of every tile, so those are planned again.
        RefreshTiles(files, hints);
        ApplyFilter();
        UpdateStatus();
    }

    // ---- Duplicate comparison (#62) ----

    /// <summary>Raised after the duplicate groups may have changed (a decision, an undo, the analysis).</summary>
    public event EventHandler? DuplicatesChanged;

    /// <summary>The duplicate groups, in file order of their first member.</summary>
    public IReadOnlyList<DuplicateGroup> DuplicateGroups => _plan.DuplicateGroups;

    /// <summary>How many groups still need a decision (two or more copies exported).</summary>
    public int OpenDuplicateCount => _plan.DuplicateGroups.Count(g => _plan.OpenDuplicates.Contains(g.Ids[0]));

    public bool HasDuplicates => _plan.DuplicateGroups.Count > 0;

    /// <summary>"Review duplicates (3)", for the grid's button.</summary>
    public string ReviewDuplicatesText => _l.Format("Review_DuplicatesButton", OpenDuplicateCount);

    /// <summary>Whether a group still needs a decision.</summary>
    public bool IsOpenDuplicate(IReadOnlyList<string> group) => group.Count > 0 && _plan.OpenDuplicates.Contains(group[0]);

    /// <summary>The current group of an image, or null if it has none (any more).</summary>
    public DuplicateGroup? DuplicateGroupOf(string file) =>
        _plan.DuplicateGroups.FirstOrDefault(g => g.Ids.Contains(file, SourcePath.Comparer));

    /// <summary>Keeps one copy and excludes the others (REQ-PRJ-04). One undo step; saved.</summary>
    public void KeepDuplicate(IReadOnlyList<string> group, string keeper) =>
        DuplicateDecision(p => DuplicateReview.Keep(p, group, keeper));

    /// <summary>Stores that the images are not duplicates, so the hint goes away for good (REQ-IMP-06). One undo step; saved.</summary>
    public void MarkNotDuplicates(IReadOnlyList<string> group) =>
        DuplicateDecision(p => DuplicateReview.MarkNotDuplicates(p, group));

    private void DuplicateDecision(Func<Project, Project> change)
    {
        Commit(EditKind.Duplicates, change);
        RefreshTiles([], hints: true);
        ApplyFilter();
        UpdateStatus();
    }

    public string? RescanMessage { get; }

    public bool HasRescanMessage => RescanMessage is not null;

    [ObservableProperty]
    public partial bool IsAnalyzing { get; set; }

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial double ProgressMaximum { get; set; } = 1;

    [ObservableProperty]
    public partial string AnalysisStatus { get; set; } = "";

    [ObservableProperty]
    public partial bool CanStartAnalysis { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; set; }

    public bool HasError => Error is not null;

    public bool HasProblems => Problems.Count > 0;

    public string ProblemsHeader => _l.Format("Project_ProblemsHeader", Problems.Count);

    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [RelayCommand]
    public void StartAnalysis()
    {
        if (IsAnalyzing)
        {
            return;
        }
        var jobs = AnalysisRunner.JobsFor(_project);
        if (jobs.Count == 0)
        {
            UpdateStatus();
            return;
        }

        _cancelledStatus = null;
        _analysisCancel = new CancellationTokenSource();
        var token = _analysisCancel.Token;
        IsAnalyzing = true;
        ProgressMaximum = jobs.Count;
        ProgressValue = 0;
        AnalysisStatus = _l.Format("Project_Analyzing", 0, jobs.Count);
        UpdateStatus();

        _analysisTask = RunAnalysisAsync(jobs, token);
    }

    [RelayCommand]
    private void CancelAnalysis() => _analysisCancel?.Cancel();

    /// <summary>Stops the analysis, waits for the images in progress and saves.</summary>
    /// <summary>The export settings and the export itself; kept while the project is open, so leaving the page does not stop an export.</summary>
    public ExportViewModel Export => _export ??= new ExportViewModel(this, _services);

    private ExportViewModel? _export;

    public async Task CloseAsync()
    {
        if (_export is { } export)
        {
            await export.StopAsync();
        }
        _analysisCancel?.Cancel();
        try
        {
            await _analysisTask;
        }
        catch (OperationCanceledException)
        {
        }
        await SaveAsync();
    }

    private async Task RunAnalysisAsync(IReadOnlyList<AnalysisJob> jobs, CancellationToken token)
    {
        int done = 0;
        bool cancelled = false;
        try
        {
            // The face model loads on first use: off the UI thread.
            var runner = await Task.Run(() => _services.Analysis, token);
            await runner.RunAsync(jobs, result => _dispatcher.TryEnqueue(() => Apply(result, ++done, jobs.Count)), cancellationToken: token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Error = _l.Format("Error_AnalysisFailed", e.Message);
        }

        // Results posted by the last workers run before this continuation's queued work.
        await EnqueueAsync(() => { });
        IsAnalyzing = false;
        _analysisCancel?.Dispose();
        _analysisCancel = null;
        _cancelledStatus = cancelled ? _l.Format("Project_AnalysisCancelled", done, jobs.Count) : null;
        RefreshTiles([], hints: true);
        ApplyFilter();
        UpdateStatus();
        await SaveAsync();
    }

    private void Apply(AnalysisResult result, int done, int total)
    {
        var job = result.Job;
        _project = result.Outcome.Analysis is { } analysis
            ? _project.WithAnalysis(job.File, job.Identity, analysis)
            : _project.WithAnalysisError(job.File, result.Outcome.Error, result.Outcome.Message);

        RefreshTiles([job.File], hints: done % SaveEvery == 0 || done == total);
        ProgressValue = done;
        AnalysisStatus = _l.Format("Project_Analyzing", done, total);

        if (++_unsaved >= SaveEvery)
        {
            _ = SaveAsync();
        }
        if (!result.Outcome.Succeeded)
        {
            UpdateStatus();
        }
    }

    // Autosave (REQ-PRJ-05): ProjectFile.Save writes a temporary file and then replaces the
    // project file. The state is taken once the previous save is done (back on the UI thread),
    // so saves that queue up while one runs never write an older state over a newer one.
    private async Task SaveAsync()
    {
        _unsaved = 0;
        await _saveGate.WaitAsync();
        var snapshot = _project;
        try
        {
            await Task.Run(() => ProjectFile.Save(snapshot, FilePath));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = _l.Format("Error_SaveFailed", e.Message);
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private Task EnqueueAsync(Action action)
    {
        var done = new TaskCompletionSource();
        if (!_dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () => { action(); done.SetResult(); }))
        {
            done.SetResult();
        }
        return done.Task;
    }

    private ProjectPlan _plan = new(new Dictionary<string, ImagePlan>(), new Dictionary<string, IReadOnlyList<string>>(), new HashSet<string>());

    private DuplicateHint DuplicateHintOf(string file) =>
        _plan.OpenDuplicates.Contains(file) ? DuplicateHint.Open
        : _plan.DuplicateOf.ContainsKey(file) ? DuplicateHint.Settled
        : DuplicateHint.None;

    private void OnDuplicatesChanged()
    {
        OnPropertyChanged(nameof(OpenDuplicateCount));
        OnPropertyChanged(nameof(HasDuplicates));
        OnPropertyChanged(nameof(ReviewDuplicatesText));
        DuplicatesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void BuildTiles()
    {
        _plan = ImagePlanner.PlanAll(_project);
        OnDuplicatesChanged();
        _tiles.Clear();
        foreach (var image in _project.Images.Where(i => i.Status == ImageStatus.Present))
        {
            if (_plan.Plans.TryGetValue(image.File, out var plan))
            {
                var tile = new ImageTileViewModel(image, plan, _project.SourceFolder, _l, _services.Thumbnails) { ShowFaces = ShowFaces };
                tile.Update(image, plan, DuplicateHintOf(image.File), _plan.Undated.Contains(image.File));
                _tiles[image.File] = tile;
            }
        }
        ApplyFilter();
        UpdateStatus();
    }

    /// <summary>
    /// Re-plans the given images; with <paramref name="hints"/> also the duplicate and undated
    /// hints of every tile (they depend on other images).
    /// </summary>
    private void RefreshTiles(IEnumerable<string> files, bool hints = false)
    {
        IEnumerable<string> targets = files;
        if (hints)
        {
            _plan = ImagePlanner.PlanAll(_project);
            targets = _tiles.Keys.ToList();
            OnDuplicatesChanged();
        }
        foreach (string file in targets)
        {
            if (_tiles.TryGetValue(file, out var tile) && _project.Find(file) is { } image)
            {
                if (image.Status != ImageStatus.Present)
                {
                    _tiles.Remove(file);
                    Tiles.Remove(tile);
                    continue;
                }
                var plan = hints && _plan.Plans.TryGetValue(file, out var p) ? p : ImagePlanner.Plan(image, _project.Settings);
                if (plan is not null)
                {
                    tile.Update(image, plan, DuplicateHintOf(file), _plan.Undated.Contains(file));
                }
            }
        }
    }

    /// <summary>Shows only the images of <paramref name="filter"/>, in every category (e.g. from the Export page).</summary>
    public void ShowFilter(ReviewFilter filter)
    {
        SelectedCategory = Categories[0];
        SelectedFilter = Filters.First(f => f.Value == filter);
    }

    private void ApplyFilter()
    {
        var filter = SelectedFilter?.Value ?? ReviewFilter.All;
        var category = SelectedCategory?.Value;
        var shown = _tiles.Values.Where(t => ReviewFilters.Matches(t, filter, category))
            .OrderBy(t => t.File, SourcePath.Comparer).ToList();

        // Rebuilding only when the set changed keeps the grid's scroll position and selection.
        if (!shown.SequenceEqual(Tiles))
        {
            Tiles.Clear();
            foreach (var tile in shown)
            {
                Tiles.Add(tile);
            }
        }
        ShownCount = _l.Format("Project_Shown", Tiles.Count, _tiles.Count);
    }

    private void UpdateStatus()
    {
        var images = _project.Images;
        int present = images.Count(i => i.Status == ImageStatus.Present);
        int removed = images.Count(i => i.Status == ImageStatus.Removed);
        int unreadable = images.Count(i => i.Status == ImageStatus.Unreadable);
        int pending = images.Count(i => i.NeedsAnalysis);
        Summary = _l.Format("Project_Summary", present, removed, unreadable);
        CanStartAnalysis = !IsAnalyzing && pending > 0;
        if (!IsAnalyzing)
        {
            AnalysisStatus = pending == 0 ? _l.Get("Project_AnalysisDone") : _cancelledStatus ?? _l.Format("Project_AnalysisPending", pending);
        }

        Problems.Clear();
        foreach (var image in images.Where(i => i.Status == ImageStatus.Unreadable))
        {
            Problems.Add(new ProblemRow(image.File, Messages.ForReadError(_l, image.Error)));
        }
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(ProblemsHeader));
    }

    private string? DescribeRescan(RescanSummary s, bool existed)
    {
        if (!existed)
        {
            // Unreadable files are counted apart (the summary line and the problem list show them).
            return _l.Format("Project_Created", s.Added - s.Unreadable);
        }
        return s.HasChanges ? _l.Format("Project_RescanChanges", s.Added, s.Changed, s.Removed, s.Returned) : null;
    }
}
