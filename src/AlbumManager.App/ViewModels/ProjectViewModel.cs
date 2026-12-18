using System.Collections.ObjectModel;
using AlbumManager.App.Services;
using AlbumManager.Core.Import;
using AlbumManager.Core.Localization;
using AlbumManager.Core.Model;
using AlbumManager.Core.Persistence;
using AlbumManager.Imaging.Analysis;
using AlbumManager.Imaging.Projects;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;

namespace AlbumManager.App.ViewModels;

/// <summary>One image as listed until the review grid (#17) replaces the list.</summary>
public sealed record ImageRow(string File, string Kind, string Faces, string Status, bool IsProblem, string? Problem);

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
    private readonly Dictionary<string, int> _rowIndex = new(SourcePath.Comparer);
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
        RebuildRows();
    }

    public string FilePath { get; }

    public string Title { get; }

    public string SourceFolder => _project.SourceFolder;

    public Project Project => _project;

    /// <summary>The images, then (if any) the problem files first for visibility.</summary>
    public ObservableCollection<ImageRow> Rows { get; } = [];

    public ObservableCollection<ImageRow> Problems { get; } = [];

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
    public async Task CloseAsync()
    {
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
        UpdateStatus();
        await SaveAsync();
    }

    private void Apply(AnalysisResult result, int done, int total)
    {
        var job = result.Job;
        _project = result.Outcome.Analysis is { } analysis
            ? _project.WithAnalysis(job.File, job.Identity, analysis)
            : _project.WithAnalysisError(job.File, result.Outcome.Error, result.Outcome.Message);

        if (_project.Find(job.File) is { } image)
        {
            UpdateRow(image);
        }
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

    private async Task SaveAsync()
    {
        var snapshot = _project;
        _unsaved = 0;
        await _saveGate.WaitAsync();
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

    private void RebuildRows()
    {
        Rows.Clear();
        _rowIndex.Clear();
        foreach (var image in _project.Images)
        {
            _rowIndex[image.File] = Rows.Count;
            Rows.Add(ToRow(image));
        }
        UpdateStatus();
    }

    private void UpdateRow(ProjectImage image)
    {
        if (_rowIndex.TryGetValue(image.File, out int i))
        {
            Rows[i] = ToRow(image);
        }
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
            Problems.Add(ToRow(image));
        }
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(ProblemsHeader));
    }

    private ImageRow ToRow(ProjectImage image)
    {
        string kind = image.Classification?.Category switch
        {
            SourceCategory.Camera => _l.Get("Category_Camera"),
            SourceCategory.Screenshot => _l.Get("Category_Screenshot"),
            SourceCategory.Downloaded => _l.Get("Category_Downloaded"),
            SourceCategory.Unknown => _l.Get("Category_Unknown"),
            _ => "",
        };
        string faces = image.Analysis is { IsCurrent: true } a ? _l.Format("Project_Faces", a.Faces.Count)
            : image.Status == ImageStatus.Present ? _l.Get("Project_FacesPending") : "";
        string status = image.Status switch
        {
            ImageStatus.Removed => _l.Get("Status_Removed"),
            ImageStatus.Unreadable => _l.Get("Status_Unreadable"),
            _ => image.Edits.Excluded ? _l.Get("Status_Excluded") : "",
        };
        string? problem = image.Status == ImageStatus.Unreadable ? Messages.ForReadError(_l, image.Error) : null;
        return new ImageRow(image.File, kind, faces, status, problem is not null, problem);
    }

    private string? DescribeRescan(RescanSummary s, bool existed)
    {
        if (!existed)
        {
            return _l.Format("Project_Created", s.Added);
        }
        return s.HasChanges ? _l.Format("Project_RescanChanges", s.Added, s.Changed, s.Removed, s.Returned) : null;
    }
}
