using System.Collections.Concurrent;
using AlbumManager.Core.Imaging;
using AlbumManager.Core.Import;
using AlbumManager.Core.Model;
using AlbumManager.Core.Persistence;
using AlbumManager.Imaging.Analysis;
using AlbumManager.Imaging.Decoding;
using AlbumManager.Imaging.Faces;
using AlbumManager.Imaging.Hashing;
using AlbumManager.Imaging.Import;
using AlbumManager.Imaging.Projects;
using AlbumManager.Imaging.Tests.Faces;

namespace AlbumManager.Imaging.Tests.Analysis;

public sealed class AnalysisTests : IDisposable, IClassFixture<YuNetFaceDetectorTests.DetectorFixture>
{
    private readonly string _folder = Directory.CreateTempSubdirectory("analysis-").FullName;
    private readonly MagickImageReader _reader = new();
    private readonly YuNetFaceDetector _yuNet;

    public AnalysisTests(YuNetFaceDetectorTests.DetectorFixture fixture) => _yuNet = fixture.Detector;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private CancellationToken Token => TestContext.Current.CancellationToken;

    private void Copy(string fixture, string? name = null) => File.Copy(Fixtures.Path(fixture), Path.Combine(_folder, name ?? fixture));

    [Fact]
    public void Analyzer_finds_faces_and_hashes_like_the_hasher()
    {
        var outcome = new ImageAnalyzer(_reader, _yuNet).Analyze(Fixtures.Path("faces_apollo11.jpg"), Token);

        using var full = _reader.Decode(Fixtures.Path("faces_apollo11.jpg")).Value!;
        Assert.True(outcome.Succeeded);
        Assert.Equal(_yuNet.Detect(full), outcome.Analysis!.Faces);     // one full-resolution decode
        var hash = new ImageHasher(_reader).Compute(Fixtures.Path("faces_apollo11.jpg")).Hash!.Value;
        Assert.InRange(outcome.Analysis.Hash!.Value.DistanceTo(hash), 0, 2);
    }

    [Fact]
    public void Analyzer_reports_unreadable_files() =>
        Assert.Equal(ImageReadError.Corrupt, new ImageAnalyzer(_reader, _yuNet).Analyze(Fixtures.Path("not_an_image.jpg"), Token).Error);

    [Fact]
    public async Task Loader_creates_opens_and_rescans()
    {
        Copy("faces_apollo11.jpg");
        Copy("scene_a.jpg");
        Copy("not_an_image.jpg");
        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "x");
        var loader = new ProjectLoader(new FolderScanner(_reader));

        var created = await loader.CreateAsync(_folder, cancellationToken: Token);
        File.Delete(Path.Combine(_folder, "scene_a.jpg"));
        Copy("scene_b.jpg");
        var reopened = await loader.CreateAsync(_folder, cancellationToken: Token);   // the file exists: opened

        Assert.False(created.Existed);
        Assert.Equal(ProjectFile.DefaultPath(_folder), created.FilePath);
        Assert.True(File.Exists(created.FilePath));
        Assert.Equal(["faces_apollo11.jpg", "not_an_image.jpg", "scene_a.jpg"], created.Project.Images.Select(i => i.File));
        Assert.Equal(ImageStatus.Unreadable, created.Project.Find("not_an_image.jpg")!.Status);
        Assert.True(reopened.Existed);
        Assert.Equal(new RescanSummary(1, 0, 1, 0, 0), reopened.Rescan);
        Assert.Equal(ImageStatus.Removed, reopened.Project.Find("scene_a.jpg")!.Status);
        Assert.Equal(4, ProjectFile.Load(created.FilePath).Images.Count);
    }

    [Fact]
    public async Task Loader_reports_a_missing_source_folder()
    {
        string project = Path.Combine(_folder, "elsewhere", "p.albumproj");
        ProjectFile.Save(new Project { SourceFolder = Path.Combine(_folder, "gone") }, project);
        var loader = new ProjectLoader(new FolderScanner(_reader));

        var e = await Assert.ThrowsAsync<SourceFolderMissingException>(() => loader.OpenAsync(project, cancellationToken: Token));

        Assert.Equal(Path.Combine(_folder, "gone"), e.Folder);
        await Assert.ThrowsAsync<SourceFolderMissingException>(() => loader.CreateAsync(Path.Combine(_folder, "gone"), cancellationToken: Token));
    }

    [Fact]
    public async Task Runner_analyses_what_needs_it_and_results_go_into_the_project()
    {
        Copy("faces_apollo11.jpg");
        Copy("scene_a.jpg");
        Copy("not_an_image.jpg");
        var opened = await new ProjectLoader(new FolderScanner(_reader)).CreateAsync(_folder, cancellationToken: Token);
        var project = opened.Project;
        var jobs = AnalysisRunner.JobsFor(project);
        var results = new ConcurrentBag<AnalysisResult>();
        var progress = new List<AnalysisProgress>();

        await new AnalysisRunner(new ImageAnalyzer(_reader, _yuNet)).RunAsync(jobs, results.Add, new SyncProgress(progress), maxParallelism: 2, cancellationToken: Token);
        foreach (var r in results)
        {
            project = r.Outcome.Analysis is { } a ? project.WithAnalysis(r.Job.File, r.Job.Identity, a) : project.WithAnalysisError(r.Job.File, r.Outcome.Error, r.Outcome.Message);
        }

        Assert.Equal(["faces_apollo11.jpg", "scene_a.jpg"], jobs.Select(j => j.File));    // the unreadable file is not queued
        Assert.Equal(2, results.Count);
        Assert.Equal(new AnalysisProgress(2, 2), progress[^1]);
        Assert.Empty(AnalysisRunner.JobsFor(project));
        Assert.NotEmpty(project.Find("faces_apollo11.jpg")!.Analysis!.Faces);
        Assert.NotNull(project.Find("scene_a.jpg")!.Analysis!.Hash);
    }

    [Fact]
    public async Task Cancelling_keeps_finished_results_and_stops()
    {
        var jobs = Enumerable.Range(0, 20).Select(i => new AnalysisJob($"{i}.jpg", $"{i}.jpg", new FileIdentity(1, DateTimeOffset.UnixEpoch))).ToList();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var analyzer = new SlowAnalyzer(onStart: n => { if (n == 3) { cancel.Cancel(); } });
        var results = new ConcurrentBag<AnalysisResult>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new AnalysisRunner(analyzer).RunAsync(jobs, results.Add, maxParallelism: 1, cancellationToken: cancel.Token));

        Assert.InRange(results.Count, 2, 3);
        Assert.InRange(analyzer.Started, 3, 4);
    }

    [Fact]
    public async Task A_failing_detector_marks_one_image_and_the_run_goes_on()
    {
        var jobs = new[] { "a", "boom", "c" }.Select(n => new AnalysisJob(n, n, new FileIdentity(1, DateTimeOffset.UnixEpoch))).ToList();
        var results = new ConcurrentBag<AnalysisResult>();

        await new AnalysisRunner(new SlowAnalyzer(throwFor: "boom")).RunAsync(jobs, results.Add, cancellationToken: Token);

        Assert.Equal(3, results.Count);
        var failed = Assert.Single(results, r => !r.Outcome.Succeeded);
        Assert.Equal(("boom", ImageReadError.Corrupt, "detector exploded"), (failed.Job.File, failed.Outcome.Error, failed.Outcome.Message));
    }

    [Fact]
    public void Analysis_of_a_file_that_changed_meanwhile_is_dropped()
    {
        var image = new ProjectImage { File = "a.jpg", Identity = new FileIdentity(10, DateTimeOffset.UnixEpoch) };
        var project = new Project { SourceFolder = _folder, Images = [image] };

        var stale = project.WithAnalysis("a.jpg", new FileIdentity(11, DateTimeOffset.UnixEpoch), new ImageAnalysis([], null));
        var gone = project.WithAnalysisError("a.jpg", ImageReadError.NotFound, null);

        Assert.True(stale.Images[0].NeedsAnalysis);
        Assert.Equal(ImageStatus.Removed, gone.Images[0].Status);
    }

    private sealed class SlowAnalyzer(Action<int>? onStart = null, string? throwFor = null) : IImageAnalyzer
    {
        private int _started;

        public int Started => _started;

        public AnalysisOutcome Analyze(string path, CancellationToken cancellationToken = default)
        {
            onStart?.Invoke(Interlocked.Increment(ref _started));
            Thread.Sleep(20);
            if (path == throwFor)
            {
                throw new InvalidOperationException("detector exploded");
            }
            return new AnalysisOutcome(new ImageAnalysis([], null));
        }
    }

    private sealed class SyncProgress(List<AnalysisProgress> reports) : IProgress<AnalysisProgress>
    {
        public void Report(AnalysisProgress value)
        {
            lock (reports)
            {
                reports.Add(value);
            }
        }
    }
}
