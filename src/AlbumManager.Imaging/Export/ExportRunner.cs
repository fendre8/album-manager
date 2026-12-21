using System.Collections.Concurrent;
using AlbumManager.Core.Export;
using AlbumManager.Core.Planning;

namespace AlbumManager.Imaging.Export;

/// <summary>Progress of an export: images done of all, and the last one finished.</summary>
public sealed record ExportProgress(int Done, int Total, string? Last);

/// <summary>The result of an export, in file order.</summary>
/// <param name="Items">One outcome per image that was started.</param>
/// <param name="Cancelled">The user stopped it; images not started have no outcome.</param>
public sealed record ExportResult(IReadOnlyList<ExportOutcome> Items, bool Cancelled)
{
    public int Written => Items.Count(i => i.Status == ExportItemStatus.Written);

    public int Kept => Items.Count(i => i.Status == ExportItemStatus.KeptExisting);

    /// <summary>Outputs of an earlier export that were left as they were (#64).</summary>
    public int Unchanged => Items.Count(i => i.Status == ExportItemStatus.Unchanged);

    public IReadOnlyList<ExportOutcome> Failures => Items.Where(i => i.Status == ExportItemStatus.Failed).ToList();
}

/// <summary>
/// Runs an export in the background (REQ-EXP-06): a few images at a time (full-resolution
/// pixels are large), with progress and cancel. Every output is written to a temporary file and
/// renamed, so a cancelled export leaves only complete files. A re-export writes only what
/// <see cref="ExportWork"/> says (#64).
/// </summary>
public static class ExportRunner
{
    /// <summary>Images in flight at once: a 12 MP photo takes about 100 MB while it is processed.</summary>
    public static int Parallelism { get; } = Math.Clamp(Environment.ProcessorCount / 4, 1, 3);

    /// <summary>Writes every image; existing outputs are replaced or kept.</summary>
    public static Task<ExportResult> RunAsync(
        ExportBatch batch,
        ExportProfile profile,
        CropSettings crop,
        bool replaceExisting,
        IProgress<ExportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        return RunAsync(batch, profile, crop, ExportWork.All(batch, replaceExisting), progress, cancellationToken);
    }

    /// <summary>Writes the images <paramref name="work"/> does not leave unchanged, replacing only the outputs it allows.</summary>
    public static async Task<ExportResult> RunAsync(
        ExportBatch batch,
        ExportProfile profile,
        CropSettings crop,
        ExportWork work,
        IProgress<ExportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(work);
        if (!batch.CanStart)
        {
            throw new InvalidOperationException($"The export cannot start: {batch.FolderProblem}, {batch.Jobs.Count} images.");
        }

        Directory.CreateDirectory(batch.OutputFolder);
        SweepTemporaryFiles(batch.OutputFolder);

        // Unchanged images are done before anything starts.
        var outcomes = new ConcurrentDictionary<string, ExportOutcome>(work.Unchanged, StringComparer.Ordinal);
        int done = batch.Jobs.Count(j => outcomes.ContainsKey(j.File));
        progress?.Report(new ExportProgress(done, batch.Jobs.Count, null));
        bool cancelled = false;
        try
        {
            await Parallel.ForEachAsync(
                batch.Jobs.Where(j => !work.Unchanged.ContainsKey(j.File)),
                new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellationToken },
                (job, token) =>
                {
                    ExportOutcome outcome;
                    try
                    {
                        outcome = ImageExporter.Export(job, profile, crop, batch.OutputFolder, work.Replace.Contains(job.File), token);
                    }
                    catch (OperationCanceledException)
                    {
                        // Stopped mid-image: its temporary file is gone, no output.
                        return ValueTask.CompletedTask;
                    }
                    outcomes[job.File] = outcome;
                    progress?.Report(new ExportProgress(Interlocked.Increment(ref done), batch.Jobs.Count, job.File));
                    return ValueTask.CompletedTask;
                }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        cancelled |= cancellationToken.IsCancellationRequested;

        var items = batch.Jobs.Where(j => outcomes.ContainsKey(j.File)).Select(j => outcomes[j.File]).ToList();
        return new ExportResult(items, cancelled);
    }

    // Temporary files a crashed export left behind.
    private static void SweepTemporaryFiles(string folder)
    {
        foreach (string file in Directory.EnumerateFiles(folder, "~*" + ImageExporter.TempExtension))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // In use or protected: not ours to force.
            }
        }
    }
}
