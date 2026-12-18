using AlbumManager.Core.Import;
using AlbumManager.Core.Model;

namespace AlbumManager.Imaging.Analysis;

/// <summary>One image to analyse.</summary>
/// <param name="File">The project's relative path.</param>
/// <param name="FullPath">Where to read it.</param>
/// <param name="Identity">The file as scanned; the result applies only to this file.</param>
public sealed record AnalysisJob(string File, string FullPath, FileIdentity Identity);

/// <summary>The result for one job.</summary>
public sealed record AnalysisResult(AnalysisJob Job, AnalysisOutcome Outcome);

public readonly record struct AnalysisProgress(int Done, int Total);

/// <summary>
/// Runs the analysis of many images in the background (REQ-IMP-08): on the thread pool, a few
/// at a time (each holds a full-resolution decode), reporting every result as it is ready so
/// the project can keep what is done when the run is cancelled.
/// </summary>
public sealed class AnalysisRunner(IImageAnalyzer analyzer)
{
    /// <summary>Two images at a time: the detector already uses every core per image.</summary>
    public static int DefaultParallelism { get; } = Math.Clamp(Environment.ProcessorCount / 4, 1, 2);

    /// <summary>The images of a project that need analysis, as jobs.</summary>
    public static IReadOnlyList<AnalysisJob> JobsFor(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Images.Where(i => i.NeedsAnalysis)
            .Select(i => new AnalysisJob(i.File, Path.Combine(project.SourceFolder, i.File.Replace('/', Path.DirectorySeparatorChar)), i.Identity))
            .ToList();
    }

    /// <summary>
    /// Analyses the jobs. <paramref name="onResult"/> is called on a worker thread for each
    /// result; cancellation throws <see cref="OperationCanceledException"/> after the images in
    /// progress finish.
    /// </summary>
    public async Task RunAsync(
        IReadOnlyList<AnalysisJob> jobs,
        Action<AnalysisResult> onResult,
        IProgress<AnalysisProgress>? progress = null,
        int? maxParallelism = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(onResult);

        int done = 0;
        progress?.Report(new AnalysisProgress(0, jobs.Count));
        await Parallel.ForEachAsync(
            jobs,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, maxParallelism ?? DefaultParallelism), CancellationToken = cancellationToken },
            async (job, token) =>
            {
                // Off the caller's context even when the parallel loop runs inline.
                var outcome = await Task.Run(() => AnalyzeSafely(job, token), token).ConfigureAwait(false);
                onResult(new AnalysisResult(job, outcome));
                progress?.Report(new AnalysisProgress(Interlocked.Increment(ref done), jobs.Count));
            }).ConfigureAwait(false);
    }

    private AnalysisOutcome AnalyzeSafely(AnalysisJob job, CancellationToken token)
    {
        try
        {
            return analyzer.Analyze(job.FullPath, token);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // A detector failure on one image must not stop the run; the image is listed as unreadable.
            return new AnalysisOutcome(null, Core.Imaging.ImageReadError.Corrupt, e.Message);
        }
    }
}
