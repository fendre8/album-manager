using AlbumManager.Core.Export;
using AlbumManager.Core.Model;
using AlbumManager.Imaging.Export;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlbumManager.App.ViewModels;

/// <summary>
/// The user's answer to the plan of a re-export (#64): only the changes or everything, what to
/// do with files no export recorded and with obsolete outputs, and whether to copy the new and
/// changed files to a dated subfolder.
/// </summary>
/// <param name="Mode">Only new and changed images, or every image again.</param>
/// <param name="ReplaceUnrecorded">Files of the same name that no export recorded are replaced.</param>
/// <param name="Obsolete">What happens to the outputs this export no longer makes.</param>
/// <param name="CopyChanges">The written files are also copied to a dated <c>changes-…</c> subfolder.</param>
public sealed record ExportPlanChoice(ExportMode Mode, bool ReplaceUnrecorded, ObsoleteAction Obsolete, bool CopyChanges);

/// <summary>
/// The export itself (#22, REQ-EXP-02, -06): the output folder, what would be written, and the
/// run in the background with progress and cancel. A re-export into the same folder writes only
/// new and changed images (#64): the folder's manifest says what an earlier export wrote.
/// </summary>
public sealed partial class ExportViewModel
{
    private ExportBatch? _batch;
    private ExportManifest _manifest = ExportManifest.Empty;
    private ExportChangeSet? _changes;
    private CancellationTokenSource? _exportCancel;
    private Task _exportTask = Task.CompletedTask;

    /// <summary>Shows the plan of a re-export and asks how to go on (set by the page); null cancels.</summary>
    public Func<ExportChangeSet, Task<ExportPlanChoice?>>? AskAboutPlan { get; set; }

    /// <summary>Lets the user pick a folder (set by the page).</summary>
    public Func<Task<string?>>? PickFolder { get; set; }

    [ObservableProperty]
    public partial string OutputFolder { get; set; } = "";

    [ObservableProperty]
    public partial string BatchText { get; set; } = "";

    /// <summary>What a re-export would do: new, changed, unchanged and obsolete files; null for a fresh folder.</summary>
    [ObservableProperty]
    public partial string? PlanText { get; set; }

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

    public bool HasPlanText => PlanText is not null;

    public bool HasFolderProblem => FolderProblem is not null;

    public bool HasLowResolution => LowResolutionText is not null;

    public bool HasResult => ResultText is not null;

    /// <summary>Why the export waits: the profile has changes that are not applied yet.</summary>
    public string? UnappliedHint => IsChanged ? _l.Get("ExportUnapplied") : null;

    public bool HasUnappliedHint => UnappliedHint is not null;

    partial void OnBatchWarningChanged(string? value) => OnPropertyChanged(nameof(HasBatchWarning));

    partial void OnPlanTextChanged(string? value) => OnPropertyChanged(nameof(HasPlanText));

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
        // #64: compared with what an earlier export into the folder wrote.
        _changes = null;
        _manifest = ExportManifest.Empty;
        PlanText = null;
        if (_batch.FolderProblem == ExportFolderProblem.None)
        {
            _manifest = ExportManifest.Load(_batch.OutputFolder);
            _changes = IncrementalExport.Compare(_batch, _manifest, project.Settings.Export, project.Settings.ToCropSettings());
            if (!_changes.IsFresh)
            {
                PlanText = _l.Format("ExportPlan", _changes.NewCount, _changes.ChangedCount, _changes.UnchangedCount, _changes.Obsolete.Count);
            }
        }
        var warnings = new List<string>();
        if (_batch.ProvisionalCount > 0)
        {
            warnings.Add(_l.Format("ExportProvisional", _batch.ProvisionalCount));
        }
        if (_changes is { UnrecordedCount: > 0 } c)
        {
            warnings.Add(_l.Format("ExportUnrecordedNote", c.UnrecordedCount));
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

    /// <summary>
    /// Writes the outputs in the background. Into a folder exported to before, the plan is shown
    /// first (#64): only new and changed images are written unless the user rewrites all, files no
    /// export recorded are replaced only on a yes, and obsolete outputs are cleared only on a yes.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStartExport))]
    public async Task StartExportAsync()
    {
        RefreshBatch();
        if (_batch is not { CanStart: true } batch || _changes is not { } changes)
        {
            return;
        }
        var choice = new ExportPlanChoice(ExportMode.Changes, ReplaceUnrecorded: false, ObsoleteAction.Keep, CopyChanges: false);
        if (!changes.IsFresh)
        {
            if (AskAboutPlan is not { } ask || await ask(changes) is not { } answer)
            {
                return;
            }
            choice = answer;
        }
        var work = IncrementalExport.Decide(changes, choice.Mode, choice.ReplaceUnrecorded);
        var manifest = _manifest;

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
        var run = Task.Run(() => ExportRunner.RunAsync(batch, settings.Export, settings.ToCropSettings(), work, progress, _exportCancel.Token));
        _exportTask = run;
        try
        {
            var result = await run;
            var crop = settings.ToCropSettings();
            var after = await Task.Run(() => AfterRun(batch, changes, manifest, result, choice));
            VerifyResult? verify = null;
            if (!result.Cancelled)
            {
                // REQ-EXP-05: read every output back and check it against its plan; unchanged ones too.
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
            ShowResult(result, batch, verify, reportError, after);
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

    /// <summary>What happened after the images were written: obsolete outputs, the changes folder, the manifest.</summary>
    private sealed record AfterExport(ObsoleteAction Obsolete, ObsoleteResult Cleared, int ObsoleteLeft, string? ChangesFolder, string? ChangesError, string? ManifestError);

    // Clears the obsolete outputs and copies the changes (only when the export finished), then records what is in the folder now.
    private static AfterExport AfterRun(ExportBatch batch, ExportChangeSet changes, ExportManifest manifest, ExportResult result, ExportPlanChoice choice)
    {
        var obsolete = result.Cancelled ? ObsoleteAction.Keep : choice.Obsolete;
        var cleared = IncrementalExport.ClearObsolete(batch.OutputFolder, changes.Obsolete, obsolete, DateTime.Now);

        string? changesFolder = null, changesError = null;
        if (choice.CopyChanges && !result.Cancelled)
        {
            try
            {
                changesFolder = IncrementalExport.CopyChanges(batch.OutputFolder, result.Items, DateTime.Now);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                changesError = e.Message;
            }
        }

        string? manifestError = null;
        try
        {
            IncrementalExport.Record(manifest, changes, result.Items, cleared.Cleared).Save(batch.OutputFolder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            manifestError = e.Message;
        }
        return new AfterExport(obsolete, cleared, changes.Obsolete.Count - cleared.Cleared.Count, changesFolder, changesError, manifestError);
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

    private void ShowResult(ExportResult result, ExportBatch batch, VerifyResult? verify, string? reportError, AfterExport after)
    {
        var lines = new List<string>
        {
            result.Cancelled
                ? _l.Format("ExportResult_Cancelled", result.Written, batch.Jobs.Count)
                : _l.Format("ExportResult_Done", result.Written),
        };
        if (result.Unchanged > 0)
        {
            lines.Add(_l.Format("ExportResult_Unchanged", result.Unchanged));
        }
        if (result.Kept > 0)
        {
            lines.Add(_l.Format("ExportResult_Kept", result.Kept));
        }
        var cleared = after.Cleared;
        if (cleared.Cleared.Count > 0)
        {
            lines.Add(after.Obsolete == ObsoleteAction.Move
                ? _l.Format("ExportResult_ObsoleteMoved", cleared.Cleared.Count, Path.GetFileName(cleared.Folder ?? ""))
                : _l.Format("ExportResult_ObsoleteDeleted", cleared.Cleared.Count));
        }
        if (cleared.Failed.Count > 0)
        {
            lines.Add(_l.Format("ExportResult_ObsoleteFailed", cleared.Failed.Count, cleared.Failed[0].Error));
        }
        else if (after.ObsoleteLeft > 0)
        {
            lines.Add(_l.Format("ExportResult_ObsoleteKept", after.ObsoleteLeft));
        }
        if (after.ChangesFolder is { } changesFolder)
        {
            lines.Add(_l.Format("ExportResult_Changes", Path.GetFileName(changesFolder)));
        }
        if (after.ChangesError is { } changesError)
        {
            lines.Add(_l.Format("ExportResult_ChangesFailed", changesError));
        }
        if (after.ManifestError is { } manifestError)
        {
            lines.Add(_l.Format("ExportManifestFailed", manifestError));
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
        ResultIsError = failures.Count > 0 || verify is { IsClean: false } || reportError is not null
            || cleared.Failed.Count > 0 || after.ChangesError is not null || after.ManifestError is not null;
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
