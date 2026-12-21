using AlbumManager.Core.Export;
using AlbumManager.Core.Model;
using AlbumManager.Imaging.Export;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlbumManager.App.ViewModels;

/// <summary>What to do with outputs that are already in the folder.</summary>
public enum ExistingChoice
{
    Cancel,
    Keep,
    Replace,
}

/// <summary>
/// The export itself (#22, REQ-EXP-02, -06): the output folder, what would be written, and the
/// run in the background with progress and cancel.
/// </summary>
public sealed partial class ExportViewModel
{
    private ExportBatch? _batch;
    private CancellationTokenSource? _exportCancel;
    private Task _exportTask = Task.CompletedTask;

    /// <summary>Asks what to do with existing outputs (set by the page); gets how many there are.</summary>
    public Func<int, Task<ExistingChoice>>? AskAboutExisting { get; set; }

    /// <summary>Lets the user pick a folder (set by the page).</summary>
    public Func<Task<string?>>? PickFolder { get; set; }

    [ObservableProperty]
    public partial string OutputFolder { get; set; } = "";

    [ObservableProperty]
    public partial string BatchText { get; set; } = "";

    [ObservableProperty]
    public partial string? BatchWarning { get; set; }

    [ObservableProperty]
    public partial string? FolderProblem { get; set; }

    /// <summary>How many included images are below the profile's DPI at its print size, if any.</summary>
    [ObservableProperty]
    public partial string? LowResolutionText { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartExportCommand), nameof(CancelExportCommand), nameof(ChooseFolderCommand), nameof(UseDefaultFolderCommand), nameof(VerifyCommand))]
    public partial bool IsExporting { get; set; }

    [ObservableProperty]
    public partial double ExportDone { get; set; }

    [ObservableProperty]
    public partial double ExportTotal { get; set; } = 1;

    [ObservableProperty]
    public partial string ExportStatus { get; set; } = "";

    [ObservableProperty]
    public partial string? ResultText { get; set; }

    [ObservableProperty]
    public partial bool ResultIsError { get; set; }

    [ObservableProperty]
    public partial bool ResultIsCancelled { get; set; }

    public bool HasBatchWarning => BatchWarning is not null;

    public bool HasFolderProblem => FolderProblem is not null;

    public bool HasLowResolution => LowResolutionText is not null;

    public bool HasResult => ResultText is not null;

    /// <summary>Why the export waits: the profile has changes that are not applied yet.</summary>
    public string? UnappliedHint => IsChanged ? _l.Get("ExportUnapplied") : null;

    public bool HasUnappliedHint => UnappliedHint is not null;

    partial void OnBatchWarningChanged(string? value) => OnPropertyChanged(nameof(HasBatchWarning));

    partial void OnFolderProblemChanged(string? value) => OnPropertyChanged(nameof(HasFolderProblem));

    partial void OnLowResolutionTextChanged(string? value) => OnPropertyChanged(nameof(HasLowResolution));

    partial void OnResultTextChanged(string? value) => OnPropertyChanged(nameof(HasResult));

    partial void OnIsChangedChanged(bool value) => OnPropertyChanged(nameof(HasUnappliedHint));

    /// <summary>Plans the export again from the project as it is now and says what it would do.</summary>
    public void RefreshBatch()
    {
        var project = _project.Project;
        _batch = ExportPlanner.Plan(project);
        OutputFolder = _batch.OutputFolder;
        FolderProblem = _batch.FolderProblem == ExportFolderProblem.None ? null : _l.Get($"ExportFolder_{_batch.FolderProblem}");

        var skipped = _batch.Skipped;
        BatchText = skipped.Count == 0
            ? _l.Format("ExportBatch", _batch.Jobs.Count)
            : _l.Format("ExportBatch_Skipped", _batch.Jobs.Count, skipped.Count,
                string.Join(", ", skipped.GroupBy(s => s.Reason).Select(g => _l.Format($"ExportSkip_{g.Key}", g.Count()))));
        var warnings = new List<string>();
        if (_batch.ProvisionalCount > 0)
        {
            warnings.Add(_l.Format("ExportProvisional", _batch.ProvisionalCount));
        }
        if (_batch.ExistingCount > 0)
        {
            warnings.Add(_l.Format("ExportExistingNote", _batch.ExistingCount));
        }
        BatchWarning = warnings.Count == 0 ? null : string.Join(" ", warnings);
        var profile = _batch.EffectiveProfile;
        LowResolutionText = _batch.LowResolutionCount == 0 ? null
            : _l.Format("ExportLowResolution", _batch.LowResolutionCount, _batch.Jobs.Count, profile.Dpi, Cm(profile.PrintShortMm), Cm(profile.PrintLongMm));
        StartExportCommand.NotifyCanExecuteChanged();
        VerifyCommand.NotifyCanExecuteChanged();
        string report = Path.Combine(_batch.OutputFolder, ExportReport.FileName);
        ReportPath = _batch.FolderProblem == ExportFolderProblem.None && File.Exists(report) ? report : null;
    }

    /// <summary>Opens the review grid filtered to the low-resolution images.</summary>
    [RelayCommand]
    public void ShowLowResolution()
    {
        _project.ShowFilter(ReviewFilter.LowResolution);
        _services.Shell.ShowGrid();
    }

    private bool CanChooseFolder => !IsExporting;

    [RelayCommand(CanExecute = nameof(CanChooseFolder))]
    public async Task ChooseFolderAsync()
    {
        if (PickFolder is null || await PickFolder() is not { } folder)
        {
            return;
        }
        string? setting = string.Equals(Path.GetFullPath(folder), ExportPlanner.DefaultOutputFolder(_project.SourceFolder), StringComparison.OrdinalIgnoreCase) ? null : folder;
        _project.UpdateSettings(EditKind.OutputFolder, s => s with { OutputFolder = setting });
        RefreshBatch();
    }

    /// <summary>Back to <c>_album-manager\export</c> in the photo folder.</summary>
    [RelayCommand(CanExecute = nameof(CanChooseFolder))]
    public void UseDefaultFolder()
    {
        _project.UpdateSettings(EditKind.OutputFolder, s => s with { OutputFolder = null });
        RefreshBatch();
    }

    private bool CanStartExport => !IsExporting && !IsChanged && _batch is { CanStart: true };

    /// <summary>Writes the outputs in the background; asks first about outputs that exist.</summary>
    [RelayCommand(CanExecute = nameof(CanStartExport))]
    public async Task StartExportAsync()
    {
        RefreshBatch();
        if (_batch is not { CanStart: true } batch)
        {
            return;
        }
        bool replace = false;
        if (batch.ExistingCount > 0)
        {
            var choice = AskAboutExisting is { } ask ? await ask(batch.ExistingCount) : ExistingChoice.Keep;
            if (choice == ExistingChoice.Cancel)
            {
                return;
            }
            replace = choice == ExistingChoice.Replace;
        }

        var settings = _project.Project.Settings;
        _exportCancel = new CancellationTokenSource();
        IsExporting = true;
        ResultText = null;
        ExportDone = 0;
        ExportTotal = Math.Max(1, batch.Jobs.Count);
        ExportStatus = _l.Format("ExportProgress", 0, batch.Jobs.Count);
        // Progress<T> reports on the UI thread it was made on.
        var progress = new Progress<ExportProgress>(p =>
        {
            ExportDone = p.Done;
            ExportStatus = _l.Format("ExportProgress", p.Done, p.Total);
        });
        var run = Task.Run(() => ExportRunner.RunAsync(batch, settings.Export, settings.ToCropSettings(), replace, progress, _exportCancel.Token));
        _exportTask = run;
        try
        {
            var result = await run;
            var crop = settings.ToCropSettings();
            VerifyResult? verify = null;
            if (!result.Cancelled)
            {
                // REQ-EXP-05: read every output back and check it against its plan.
                ExportStatus = _l.Get("ExportVerifying");
                verify = await Task.Run(() => ExportVerification.Run(batch, result, crop));
            }
            var outcomes = result.Items.ToDictionary(i => i.File, StringComparer.Ordinal);
            string? reportError = null;
            try
            {
                ReportPath = await Task.Run(() => ExportReport.Write(batch, outcomes, verify, _l));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ReportPath = null;
                reportError = e.Message;
            }
            ShowResult(result, batch, verify, reportError);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The folder itself could not be made or written.
            ResultText = _l.Format("ExportFailedFolder", e.Message);
            ResultIsError = true;
            ResultIsCancelled = false;
        }
        finally
        {
            IsExporting = false;
            _exportCancel.Dispose();
            _exportCancel = null;
            RefreshBatch();
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenReportCommand))]
    public partial string? ReportPath { get; set; }

    private bool HasReport => ReportPath is not null && File.Exists(ReportPath);

    /// <summary>Opens the last report (the default app for CSV, usually Excel).</summary>
    [RelayCommand(CanExecute = nameof(HasReport))]
    public async Task OpenReportAsync()
    {
        if (HasReport)
        {
            await Windows.System.Launcher.LaunchFileAsync(await Windows.Storage.StorageFile.GetFileFromPathAsync(ReportPath));
        }
    }

    private bool CanVerify => !IsExporting && _batch is { FolderProblem: ExportFolderProblem.None, Jobs.Count: > 0 } && Directory.Exists(_batch.OutputFolder);

    /// <summary>Checks the outputs in the folder again, as they are now (e.g. after a hand edit).</summary>
    [RelayCommand(CanExecute = nameof(CanVerify))]
    public async Task VerifyAsync()
    {
        RefreshBatch();
        if (_batch is not { } batch)
        {
            return;
        }
        var crop = _project.Project.Settings.ToCropSettings();
        var verify = await Task.Run(() => ExportVerification.Run(batch, null, crop));
        ResultText = string.Join(Environment.NewLine, VerifyLines(verify));
        ResultIsError = !verify.IsClean;
        ResultIsCancelled = false;
    }

    private bool CanCancelExport => IsExporting;

    [RelayCommand(CanExecute = nameof(CanCancelExport))]
    public void CancelExport()
    {
        _exportCancel?.Cancel();
        ExportStatus = _l.Get("ExportCancelling");
    }

    /// <summary>Stops a running export and waits for it (the project is closing).</summary>
    public async Task StopAsync()
    {
        _exportCancel?.Cancel();
        try
        {
            await _exportTask;
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Opens the output folder in File Explorer.</summary>
    [RelayCommand]
    public async Task OpenFolderAsync()
    {
        if (Directory.Exists(OutputFolder))
        {
            await Windows.System.Launcher.LaunchFolderPathAsync(OutputFolder);
        }
    }

    private void ShowResult(ExportResult result, ExportBatch batch, VerifyResult? verify, string? reportError)
    {
        var lines = new List<string>
        {
            result.Cancelled
                ? _l.Format("ExportResult_Cancelled", result.Written, batch.Jobs.Count)
                : _l.Format("ExportResult_Done", result.Written),
        };
        if (result.Kept > 0)
        {
            lines.Add(_l.Format("ExportResult_Kept", result.Kept));
        }
        var failures = result.Failures;
        if (verify is not null)
        {
            // The verification lists the failed images too.
            lines.AddRange(VerifyLines(verify));
        }
        else if (failures.Count > 0)
        {
            lines.Add(_l.Format("ExportResult_Failed", failures.Count));
            lines.AddRange(failures.Take(5).Select(f => $"• {f.File}: {f.Error}"));
            if (failures.Count > 5)
            {
                lines.Add("• …");
            }
        }
        lines.Add(reportError is null ? _l.Format("ExportReportWritten", ExportReport.FileName) : _l.Format("ExportReportFailed", reportError));
        ResultText = string.Join(Environment.NewLine, lines);
        ResultIsError = failures.Count > 0 || verify is { IsClean: false } || reportError is not null;
        ResultIsCancelled = result.Cancelled;
    }

    private IEnumerable<string> VerifyLines(VerifyResult verify)
    {
        if (verify.IsClean)
        {
            yield return _l.Format("ExportVerify_Clean", verify.Checked);
        }
        else
        {
            yield return _l.Format("ExportVerify_Problems", verify.Findings.Count);
            foreach (var f in verify.Findings.Take(5))
            {
                yield return $"• {f.File}: {ExportReport.Finding(f, _l)}";
            }
            if (verify.Findings.Count > 5)
            {
                yield return "• …";
            }
        }
        if (verify.OtherFiles.Count > 0)
        {
            yield return _l.Format("ExportVerify_OtherFiles", verify.OtherFiles.Count);
        }
    }
}
